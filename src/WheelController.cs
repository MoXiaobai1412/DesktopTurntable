using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Owns the dedicated wheel thread: low-level hooks, long-press timer, async folder loading,
    /// pagination, gesture completion and launching. All form access happens on that thread.
    /// </summary>
    public sealed class WheelController : IDisposable
    {
        private const int LongPressMs = 500;
        private const int TimerIntervalMs = 15;
        private const uint TimerIdValue = 1;
        private const int PressDragThresholdDip = 4;
        private const int WheelDragThresholdDip = 6;

        private readonly Action<string> _onError;
        private readonly ManualResetEventSlim _ready = new ManualResetEventSlim(false);
        private volatile bool _enabled = true;
        private Thread _thread;
        private string _startupError;
        private bool _disposed;

        // ----- wheel-thread-only fields -----
        private WheelForm _form;
        private IntPtr _mouseHook;
        private IntPtr _keyboardHook;
        private Native.HookProc _mouseProc;
        private Native.HookProc _keyboardProc;
        private Native.TimerProc _timerProc;
        private readonly UIntPtr _timerId = new UIntPtr(TimerIdValue);
        private UIntPtr _timerIdInUse;
        private bool _timerRunning;
        private float _systemDpi = 1f;

        // Gesture state.
        private bool _pressed;
        private bool _active;
        private int _downX;
        private int _downY;
        private int _downTick;
        private int _enterX;
        private int _enterY;
        private float _dpi = 1f;
        private bool _dragArmed;
        private int _hoverIndex = -1;
        private IntPtr _pressLv = IntPtr.Zero;
        private bool _hookLeftDown;
        private Rectangle _monitorRect;
        private bool _swallowEsc;
        private bool _swallowPgUp;
        private bool _swallowPgDn;
        private bool _repeatPgUp;
        private bool _repeatPgDn;

        // Folder state.
        private string _folderPath;
        private string _folderName;
        private FolderCatalog _catalog;
        private LoadedPage _page;
        private int _pageIndex;
        private int _loadRequest;
        private float _centerX;
        private float _centerY;
        private WheelGeometry _geometry;

#if TESTHOOKS
        private readonly bool _testMode;
        private bool _testButtonDown;
        private int _testCursorX;
        private int _testCursorY;
        internal string TestFolderPath;
        internal string TestLaunchedPath;
        internal int TestLaunchCount;
        internal bool TestActive { get { return _active; } }
        internal int TestHover { get { return _hoverIndex; } }
        internal int TestPageIndex { get { return _pageIndex; } }
        internal int TestCenterX;
        internal int TestCenterY;
        internal WheelForm TestForm { get { return _form; } }
        internal int TestLaunchCountValue { get { return TestLaunchCount; } }
        internal bool TestHookLeftDown { get { return _hookLeftDown; } }

        internal WheelController(Action<string> onError, bool testMode)
            : this(onError)
        {
            _testMode = testMode;
        }

        internal void TestSetButton(bool down) { _testButtonDown = down; }
        internal void TestSetCursor(int x, int y) { _testCursorX = x; _testCursorY = y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct TestMStruct
        {
            public int x;
            public int y;
            public int mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        internal IntPtr TestMouse(int msg, int x, int y, int data)
        {
            TestMStruct s = new TestMStruct();
            s.x = x; s.y = y; s.mouseData = data;
            int size = Marshal.SizeOf(typeof(TestMStruct));
            IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(s, p, false);
                return MouseHookProc(0, new IntPtr(msg), p);
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        internal IntPtr TestKey(int msg, int vk)
        {
            IntPtr p = Marshal.AllocHGlobal(32);
            try
            {
                for (int i = 0; i < 32; i++) Marshal.WriteByte(p, i, 0);
                Marshal.WriteInt32(p, 0, vk);
                return KeyboardHookProc(0, new IntPtr(msg), p);
            }
            finally { Marshal.FreeHGlobal(p); }
        }
#endif

        private bool TestMode
        {
            get
            {
#if TESTHOOKS
                return _testMode;
#else
                return false;
#endif
            }
        }

        public WheelController(Action<string> onError)
        {
            _onError = onError;
        }

        private bool IsLeftButtonDown()
        {
#if TESTHOOKS
            if (_testMode) return _testButtonDown;
#endif
            // Track the physical button from the low-level hook: when the hook swallows a
            // button-up, GetAsyncKeyState can keep reporting "down" and would break later presses.
            return _hookLeftDown;
        }

        private bool TryGetCursorPoint(out Native.POINT pt)
        {
#if TESTHOOKS
            if (_testMode)
            {
                pt = new Native.POINT();
                pt.X = _testCursorX;
                pt.Y = _testCursorY;
                return true;
            }
#endif
            return Native.GetCursorPos(out pt);
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (!enabled)
            {
                WheelForm form = _form;
                if (form != null)
                {
                    try
                    {
                        if (form.IsHandleCreated)
                        {
                            form.BeginInvoke(new Action(delegate
                            {
                                if (_pressed) CancelPress();
                                if (_active) EndWheel(null);
                            }));
                        }
                    }
                    catch { }
                }
            }
        }

        public bool Start(out string error)
        {
            error = null;
            if (_thread != null) return true;
            _thread = new Thread(WheelThreadProc);
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.IsBackground = true;
            _thread.Name = "DesktopTurntable.Wheel";
            _thread.Start();
            if (!_ready.Wait(8000))
            {
                error = "转盘线程启动超时。";
                return false;
            }
            if (_startupError != null)
            {
                error = _startupError;
                return false;
            }
            return true;
        }

        public void Stop()
        {
            Thread t = _thread;
            if (t == null || !t.IsAlive) return;
            WheelForm form = _form;
            if (form != null)
            {
                try
                {
                    if (form.IsHandleCreated)
                        form.BeginInvoke(new Action(delegate { Application.ExitThread(); }));
                }
                catch { }
            }
            if (!t.Join(3000))
            {
                try { Native.PostThreadMessage(GetThreadId(t), Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero); }
                catch { }
                t.Join(1000);
            }
        }

        private static uint GetThreadId(Thread t)
        {
            // PostThreadMessage needs the native id; the form was created on this thread,
            // so use the window's owning thread in preference (stored by the wheel thread).
            return _lastWheelThreadId;
        }

        private static uint _lastWheelThreadId;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { Stop(); } catch { }
            try { _ready.Dispose(); } catch { }
        }

        private void WheelThreadProc()
        {
            try
            {
                try { _systemDpi = Native.GetDpiForSystem() / 96f; }
                catch { _systemDpi = 1f; }
                if (_systemDpi <= 0f) _systemDpi = 1f;
                _lastWheelThreadId = Native.GetCurrentThreadId();

                try { _hookLeftDown = (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0; }
                catch { _hookLeftDown = false; }
                _form = new WheelForm();
                _form.Prepare();

                _timerProc = new Native.TimerProc(TimerProc);
                if (!TestMode)
                {
                    _mouseProc = new Native.HookProc(MouseHookProc);
                    _keyboardProc = new Native.HookProc(KeyboardHookProc);
                    IntPtr module = Native.GetModuleHandle(null);
                    _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, module, 0);
                    if (_mouseHook == IntPtr.Zero)
                        throw new Exception("无法安装鼠标钩子（Win32 错误 " + Marshal.GetLastWin32Error() + "）。");
                    _keyboardHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyboardProc, module, 0);
                    if (_keyboardHook == IntPtr.Zero)
                        throw new Exception("无法安装键盘钩子（Win32 错误 " + Marshal.GetLastWin32Error() + "）。");
                }

                _ready.Set();
                Application.Run();
            }
            catch (Exception ex)
            {
                _startupError = ex.Message;
                AppLog.Error("Wheel thread startup failed", ex);
                _ready.Set();
            }
            finally
            {
                CleanupThread();
            }
        }

        private void CleanupThread()
        {
            try
            {
                if (_mouseHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
                if (_keyboardHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(_keyboardHook); _keyboardHook = IntPtr.Zero; }
                StopTimer();
                try { Native.ReleaseCapture(); } catch { }
                if (_form != null)
                {
                    try { _form.HideOverlay(); } catch { }
                    LoadedPage old = _page;
                    _page = null;
                    if (old != null) { try { old.Dispose(); } catch { } }
                    try { _form.Dispose(); } catch { }
                    _form = null;
                }
            }
            catch (Exception ex) { AppLog.Error("Cleanup failed", ex); }
        }

        // ------------------------------------------------------------------
        // Timer
        // ------------------------------------------------------------------

        private void EnsureTimer()
        {
            if (_timerRunning) return;
            UIntPtr id = Native.SetTimer(IntPtr.Zero, _timerId, TimerIntervalMs, _timerProc);
            if (id.ToUInt64() != 0)
            {
                // With hWnd == NULL Windows may ignore nIDEvent and generate its own id,
                // so TimerProc and KillTimer must use the id returned by SetTimer.
                _timerIdInUse = id;
                _timerRunning = true;
            }
        }

        private void StopTimer()
        {
            if (!_timerRunning) return;
            _timerRunning = false;
            try { Native.KillTimer(IntPtr.Zero, _timerIdInUse); } catch { }
        }

        private void TimerProc(IntPtr hwnd, uint uMsg, UIntPtr idEvent, uint dwTime)
        {
            if (idEvent.ToUInt64() != _timerIdInUse.ToUInt64()) return;
            try
            {
                int now = Environment.TickCount;
                if (_active)
                {
                    if (!IsLeftButtonDown())
                    {
                        Native.POINT pt;
                        if (TryGetCursorPoint(out pt)) FinishGestureAt(pt.X, pt.Y);
                        else EndWheel(null);
                    }
                    else
                    {
                        if (_form != null) _form.AdvanceAnimation(now);
                    }
                    return;
                }

                if (!_pressed) { StopTimer(); return; }
                if (!IsLeftButtonDown()) { CancelPress(); return; }

                Native.POINT cur;
                if (!TryGetCursorPoint(out cur)) { CancelPress(); return; }
                int threshold = (int)(PressDragThresholdDip * _systemDpi);
                int dx = cur.X - _downX;
                int dy = cur.Y - _downY;
                if (dx * dx + dy * dy > threshold * threshold) { CancelPress(); return; }

                if (unchecked(now - _downTick) >= LongPressMs)
                {
                    if (!_enabled) { CancelPress(); return; }
                    TryEnterWheel(cur);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Timer failed", ex);
                try { EndWheel(null); } catch { }
            }
        }

        // ------------------------------------------------------------------
        // Hooks
        // ------------------------------------------------------------------

        private IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    int x = Marshal.ReadInt32(lParam, 0);
                    int y = Marshal.ReadInt32(lParam, 4);
                    int mouseData = Marshal.ReadInt32(lParam, 8);

                    if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONDBLCLK) _hookLeftDown = true;
                    else if (msg == Native.WM_LBUTTONUP) _hookLeftDown = false;

                    if (_active)
                    {
                        HandleActiveMouse(msg, x, y, mouseData);
                        // Never swallow cursor movement or the button-up: blocking moves freezes
                        // the pointer, and blocking the up leaves Windows thinking the button is
                        // still held (which breaks later long presses). Input is redirected to
                        // the overlay window by SetCapture, so the desktop never sees these events.
                        if (msg == Native.WM_MOUSEMOVE || msg == Native.WM_LBUTTONUP)
                            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                        return new IntPtr(1);
                    }

                    if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONDBLCLK)
                    {
                        OnGlobalMouseDown(x, y);
                    }
                    else if (_pressed && msg == Native.WM_MOUSEMOVE)
                    {
                        int threshold = (int)(PressDragThresholdDip * _systemDpi);
                        int dx = x - _downX;
                        int dy = y - _downY;
                        if (dx * dx + dy * dy > threshold * threshold) CancelPress();
                    }
                    else if (_pressed && msg == Native.WM_LBUTTONUP)
                    {
                        CancelPress();
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Error("Mouse hook failed", ex);
                    try { EndWheel(null); } catch { }
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    int vk = Marshal.ReadInt32(lParam, 0);
                    bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;

                    if (down)
                    {
                        if (vk == Native.VK_ESCAPE)
                        {
                            if (_active)
                            {
                                _swallowEsc = true;
                                EndWheel(null);
                                return new IntPtr(1);
                            }
                        }
                        else if (vk == Native.VK_PRIOR)
                        {
                            if (_active)
                            {
                                _swallowPgUp = true;
                                if (!_repeatPgUp) { _repeatPgUp = true; ChangePage(-1); }
                                return new IntPtr(1);
                            }
                        }
                        else if (vk == Native.VK_NEXT)
                        {
                            if (_active)
                            {
                                _swallowPgDn = true;
                                if (!_repeatPgDn) { _repeatPgDn = true; ChangePage(1); }
                                return new IntPtr(1);
                            }
                        }
                    }
                    else if (up)
                    {
                        if (vk == Native.VK_ESCAPE && _swallowEsc)
                        {
                            _swallowEsc = false;
                            return new IntPtr(1);
                        }
                        if (vk == Native.VK_PRIOR && _swallowPgUp)
                        {
                            _swallowPgUp = false;
                            _repeatPgUp = false;
                            return new IntPtr(1);
                        }
                        if (vk == Native.VK_NEXT && _swallowPgDn)
                        {
                            _swallowPgDn = false;
                            _repeatPgDn = false;
                            return new IntPtr(1);
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Error("Keyboard hook failed", ex);
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private void HandleActiveMouse(int msg, int x, int y, int mouseData)
        {
            if (msg == Native.WM_MOUSEMOVE)
            {
                UpdatePointer(x, y, true);
            }
            else if (msg == Native.WM_LBUTTONUP)
            {
                FinishGestureAt(x, y);
            }
            else if (msg == Native.WM_RBUTTONDOWN)
            {
                EndWheel(null);
            }
            else if (msg == Native.WM_MOUSEWHEEL)
            {
                int delta = (short)((mouseData >> 16) & 0xFFFF);
                if (delta > 0) ChangePage(-1);
                else if (delta < 0) ChangePage(1);
            }
            else if (msg == Native.WM_MOUSEHWHEEL)
            {
                int delta = (short)((mouseData >> 16) & 0xFFFF);
                if (delta > 0) ChangePage(1);
                else if (delta < 0) ChangePage(-1);
            }
        }

        private void OnGlobalMouseDown(int x, int y)
        {
            if (!_enabled || _active || _pressed) return;
            IntPtr lv;
            if (TestMode)
            {
                lv = new IntPtr(1);
            }
            else
            {
                lv = DesktopListView.Find();
                if (lv == IntPtr.Zero) return;
                if (!DesktopListView.IsPointOnDesktop(lv, new Native.POINT(x, y))) return;
            }
            _pressed = true;
            _downX = x;
            _downY = y;
            _downTick = Environment.TickCount;
            _pressLv = lv;
            EnsureTimer();
        }

        private void CancelPress()
        {
            _pressed = false;
            if (!_active) StopTimer();
        }

        // ------------------------------------------------------------------
        // Gesture / wheel lifecycle
        // ------------------------------------------------------------------

        private void TryEnterWheel(Native.POINT pt)
        {
            if (!_enabled) { CancelPress(); return; }
            if (!IsLeftButtonDown()) { CancelPress(); return; }

            string folder = null;
            Native.POINT iconCenter = pt;
            bool found;
#if TESTHOOKS
            if (TestMode)
            {
                folder = TestFolderPath;
                found = !string.IsNullOrEmpty(folder);
                iconCenter.X = TestCenterX;
                iconCenter.Y = TestCenterY;
            }
            else
#endif
            {
                found = DesktopListView.TryGetFolderAtPoint(pt, out folder, out iconCenter);
            }
            if (!found)
            {
                CancelPress();
                return;
            }

            _pressed = false;
            _active = true;
            _folderPath = folder;
            _folderName = Path.GetFileName(folder.TrimEnd('\\'));
            if (string.IsNullOrEmpty(_folderName)) _folderName = folder;
            _enterX = pt.X;
            _enterY = pt.Y;
            _dragArmed = false;
            _hoverIndex = -1;
            _pageIndex = 0;
            _catalog = null;
            _page = null;

            try
            {
                IntPtr monitor = Native.MonitorFromPoint(pt, Native.MONITOR_DEFAULTTONEAREST);
                Native.MONITORINFO mi = new Native.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
                if (monitor == IntPtr.Zero || !Native.GetMonitorInfo(monitor, ref mi))
                {
                    EndWheel(null);
                    return;
                }
                _monitorRect = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
                _dpi = GetMonitorDpi(monitor);

                // The wheel is centred on the folder icon itself, not on the monitor.
                // Test mode supplies monitor-local coordinates directly.
                if (TestMode)
                {
                    _centerX = iconCenter.X;
                    _centerY = iconCenter.Y;
                }
                else
                {
                    _centerX = iconCenter.X - _monitorRect.Left;
                    _centerY = iconCenter.Y - _monitorRect.Top;
                }
                _geometry = new WheelGeometry(_monitorRect.Width, _monitorRect.Height, _dpi, _centerX, _centerY);

                if (_pressLv != IntPtr.Zero && Native.IsWindow(_pressLv))
                    Native.PostMessage(_pressLv, Native.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);

                _form.ShowOverlay(_monitorRect, _dpi, _folderName, _centerX, _centerY);
                // Redirect mouse input to the overlay while the wheel is open, so the desktop
                // list view never sees moves/releases from this gesture.
                try { Native.SetCapture(_form.Handle); } catch { }
                AppLog.Debug("Enter wheel: " + folder);
                BeginLoadCatalog();
            }
            catch (Exception ex)
            {
                AppLog.Error("Enter wheel failed", ex);
                EndWheel(null);
            }
        }

        private static float GetMonitorDpi(IntPtr monitor)
        {
            try
            {
                uint dx, dy;
                if (Native.GetDpiForMonitor(monitor, Native.MDT_EFFECTIVE_DPI, out dx, out dy) == 0 && dx > 0)
                    return dx / 96f;
            }
            catch { }
            try
            {
                uint d = Native.GetDpiForSystem();
                if (d > 0) return d / 96f;
            }
            catch { }
            return 1f;
        }

        private void BeginLoadCatalog()
        {
            int request = Interlocked.Increment(ref _loadRequest);
            string path = _folderPath;
            WheelGeometry geometry = _geometry;
            ThreadPool.QueueUserWorkItem(delegate
            {
                FolderCatalog catalog = null;
                LoadedPage page = null;
                string error = null;
                try
                {
                    if (request == Volatile.Read(ref _loadRequest))
                    {
                        catalog = FolderCatalog.Load(path);
                        if (geometry != null) catalog.PageCapacity = geometry.PageCapacity;
                        if (request == Volatile.Read(ref _loadRequest))
                            page = IconExtractor.LoadPage(catalog, 0, geometry, true);
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    AppLog.Error("Load folder failed: " + path, ex);
                }
                PostToWheel(delegate
                {
                    if (!_active || request != _loadRequest)
                    {
                        if (page != null) page.Dispose();
                        return;
                    }
                    LoadedPage old = _page;
                    _page = null;
                    if (error != null || catalog == null || page == null)
                    {
                        _catalog = null;
                        _form.SetError(_folderName);
                        if (old != null) old.Dispose();
                        AppLog.Debug("Load folder error: " + (error ?? "unknown"));
                        return;
                    }
                    _catalog = catalog;
                    _page = page;
                    _pageIndex = 0;
                    _form.SetPageData(catalog, page, 0);
                    if (old != null && old != page) old.Dispose();
                    AppLog.Debug("Catalog loaded: " + catalog.TotalCount + " items, " + catalog.PageCount + " page(s)");
                    UpdateHoverToCursor();
                });
            });
        }

        private void ChangePage(int delta)
        {
            if (!_active || _catalog == null) return;
            if (_catalog.PageCount <= 1) return;
            int target = _pageIndex + delta;
            if (target < 0 || target >= _catalog.PageCount) return;

            int request = Interlocked.Increment(ref _loadRequest);
            _pageIndex = target;
            _hoverIndex = -1;
            _form.SetPageLoading(_catalog, target);
            LoadedPage old = _page;
            _page = null;
            if (old != null) old.Dispose();

            FolderCatalog catalog = _catalog;
            WheelGeometry geometry = _geometry;
            ThreadPool.QueueUserWorkItem(delegate
            {
                LoadedPage page = null;
                string error = null;
                try
                {
                    if (request == Volatile.Read(ref _loadRequest))
                        page = IconExtractor.LoadPage(catalog, target, geometry, true);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    AppLog.Error("Load page failed: " + target, ex);
                }
                PostToWheel(delegate
                {
                    if (!_active || request != _loadRequest)
                    {
                        if (page != null) page.Dispose();
                        return;
                    }
                    LoadedPage oldPage = _page;
                    _page = null;
                    if (error != null || page == null)
                    {
                        _form.SetError(_folderName);
                        if (oldPage != null) oldPage.Dispose();
                        return;
                    }
                    _page = page;
                    _form.SetPageData(catalog, page, target);
                    if (oldPage != null && oldPage != page) oldPage.Dispose();
                    AppLog.Debug("Page loaded: " + (target + 1) + "/" + catalog.PageCount + ", " + page.Items.Count + " items");
                    UpdateHoverToCursor();
                });
            });
        }

        private void UpdateHoverToCursor()
        {
            Native.POINT pt;
            if (!TryGetCursorPoint(out pt)) return;
            UpdatePointer(pt.X, pt.Y, false);
        }

        private void UpdatePointer(int x, int y, bool updateDragArm)
        {
            if (!_active || _form == null) return;

            if (updateDragArm && !_dragArmed)
            {
                int dx = x - _enterX;
                int dy = y - _enterY;
                int threshold = (int)(WheelDragThresholdDip * _dpi);
                if (dx * dx + dy * dy > threshold * threshold) _dragArmed = true;
            }

            int hover = -1;
            WheelLayout layout = _form.CurrentLayout;
            LoadedPage page = _form.Page;
            if (layout != null && page != null && page.Items.Count > 0 && _form.Visible)
            {
                float cx = x - _monitorRect.Left;
                float cy = y - _monitorRect.Top;
                hover = layout.HitTest(cx, cy);
            }
            if (hover != _hoverIndex)
            {
                _hoverIndex = hover;
                _form.SetHover(hover);
            }
        }

        private void FinishGestureAt(int x, int y)
        {
            if (!_active) return;
            UpdatePointer(x, y, true);
            string launchPath = null;
            WheelLayout layout = _form.CurrentLayout;
            LoadedPage page = _form.Page;
            if (_dragArmed && _hoverIndex >= 0 && layout != null && page != null && _hoverIndex < layout.Items.Count)
            {
                int idx = layout.Items[_hoverIndex].ItemIndex;
                if (idx >= 0 && idx < page.Items.Count) launchPath = page.Items[idx].FullPath;
            }
            EndWheel(launchPath);
        }

        private void EndWheel(string launchPath)
        {
            bool wasActive = _active;
            _active = false;
            _pressed = false;
            _dragArmed = false;
            _hoverIndex = -1;
            _repeatPgUp = false;
            _repeatPgDn = false;
            Interlocked.Increment(ref _loadRequest);

            if (wasActive)
            {
                try { Native.ReleaseCapture(); } catch { }
                try { if (_form != null) _form.HideOverlay(); }
                catch (Exception ex) { AppLog.Error("Hide overlay failed", ex); }
                LoadedPage old = _page;
                _page = null;
                _catalog = null;
                _folderPath = null;
                _folderName = null;
                _pageIndex = 0;
                if (old != null)
                {
                    try { old.Dispose(); } catch { }
                }
                if (_pressLv != IntPtr.Zero && Native.IsWindow(_pressLv))
                    Native.PostMessage(_pressLv, Native.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);
                AppLog.Debug(string.IsNullOrEmpty(launchPath) ? "Wheel cancelled" : "Wheel launch: " + launchPath);
            }
            StopTimer();
            if (!string.IsNullOrEmpty(launchPath)) Launch(launchPath);
        }

        private void Launch(string path)
        {
#if TESTHOOKS
            if (_testMode)
            {
                TestLaunchedPath = path;
                TestLaunchCount++;
                return;
            }
#endif
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    AppLog.Error("Launch failed: " + path, ex);
                    string name = path;
                    try { name = Path.GetFileName(path); } catch { }
                    ReportError("无法启动「" + name + "」：" + ex.Message);
                }
            });
        }

        private void PostToWheel(Action action)
        {
            WheelForm form = _form;
            if (form == null) return;
            try
            {
                if (form.IsHandleCreated && !form.IsDisposed) form.BeginInvoke(action);
            }
            catch (Exception ex)
            {
                AppLog.Debug("PostToWheel failed: " + ex.Message);
            }
        }

        private void ReportError(string message)
        {
            if (_onError == null) return;
            try { _onError(message); } catch { }
        }
    }
}
