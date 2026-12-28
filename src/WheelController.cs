using System;
using System.Collections.Generic;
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
        private const int SubFolderDwellMs = 500;
        private const int BlankPopMs = 1000;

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
        private bool _hookRightDown;
        private bool _swallowQuickPin;
        private int _quickPinVk;
        private int _swallowQuickGrabKey;
        private bool _quickGrabBusy;
        private readonly bool[] _hookKeys = new bool[256];
        private int _swallowPinMouseButton;
        private bool _rightUpMustBeSwallowed;
        private int _pressDelayMs = LongPressMs;
        // Advanced wheel-space mode: left+right held together on a non-desktop window.
        private bool _advancedCandidate;
        // A press whose desktop/non-desktop classification is still pending. Resolving it via
        // DesktopListView/Explorer is deliberately deferred out of the low-level mouse hook so a
        // busy or restarting shell can never stall global mouse input (and the taskbar) for everyone.
        private bool _needsDesktopCheck;
        private bool _advancedArmed;
        private bool _advancedRightOwned;
        private int _advancedHoldTick;
        private int _advancedRightDownTick;
        private bool _pressOnDesktop;
        private bool _advancedActive;
        private const int VkRButton = 0x02;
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
        // Page that just left the wheel; the overlay still paints it while fading out,
        // so it is disposed only once the fade has finished.
        private LoadedPage _pendingDisposePage;
        private int _pageIndex;
        private int _loadRequest;
        private float _centerX;
        private float _centerY;
        private WheelGeometry _geometry;
        private string _sourcePath;

        // Wheel space (desktop blank long-press).
        private bool _spaceMode;
        private int _spacePinCount;
        private int _spaceWindowCount;
        private int _spaceResidentCount;
        private int _spacePageIndex;
        private string _openedFromPath;
        // Second-layer window expansion (built-in browser tabs or a plugin WheelExpansion).
        private bool _expansionMode;
        private WheelExpansionTarget _expansionTarget;
        private WheelExpansionTarget _pendingExpansionTarget;
        private WheelExpansionItem _pendingExpansionItem;
        private IntPtr _pendingCloseHwnd;
        private string _pendingRemoveQuickPin;
        private IntPtr _noExpansionHwnd;
        private volatile string _backdropEffectId;

        // Multi-level navigation. Each entry below the current level keeps its catalog,
        // loaded page and geometry so popping back is instant. Pages are owned by exactly
        // one level and disposed when that level leaves the stack.
        private readonly Stack<LevelState> _levels = new Stack<LevelState>();
        private readonly Dictionary<string, string> _folderResolveCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Dwell timers: kind 1 = hovering an expandable folder, kind 2 = hovering blank space.
        private int _dwellKind;
        private int _dwellIndex = -1;
        private int _dwellRequest;
        private int _dwellStartTick;

        private sealed class LevelState : IDisposable
        {
            public string FolderPath;
            public string SourcePath;
            public string FolderName;
            public FolderCatalog Catalog;
            public LoadedPage Page;
            public int PageIndex;
            public float CenterX;
            public float CenterY;
            public Rectangle MonitorRect;
            public float Dpi;
            public WheelGeometry Geometry;
            public bool IsSpace;
            public int SpacePinCount;
            public int SpaceWindowCount;
            public int SpaceResidentCount;
            public int SpacePageIndex;
            public string OpenedFromPath;
            public bool ExpansionMode;
            public WheelExpansionTarget ExpansionTarget;

            public void Dispose()
            {
                if (Page != null)
                {
                    try { Page.Dispose(); } catch { }
                    Page = null;
                }
            }
        }

#if TESTHOOKS
        private readonly bool _testMode;
        private bool _testButtonDown;
        private int _testCursorX;
        private int _testCursorY;
        internal string TestFolderPath;
        internal string TestLaunchedPath;
        internal int TestLaunchCount;
        internal string[] TestGrabbedPaths;
        internal int TestGrabCount;
        internal bool TestActive { get { return _active; } }
        internal int TestHover { get { return _hoverIndex; } }
        internal int TestPageIndex { get { return _pageIndex; } }
        internal int TestCenterX;
        internal int TestCenterY;
        internal Rectangle TestMonitorRect { get { return _monitorRect; } }
        internal string TestSourcePath;
        internal bool TestBlank;
        internal IntPtr TestSwitchedHwnd;
        internal int TestSwitchCount;
        internal bool TestSpaceMode { get { return _spaceMode; } }
        internal int TestSpacePinCount { get { return _spacePinCount; } }
        internal int TestSpaceWindowCount { get { return _spaceWindowCount; } }
        internal int TestSpaceResidentCount { get { return _spaceResidentCount; } }
        internal bool TestAdvancedMode { get { return _advancedActive; } }
        internal bool TestAdvancedCandidate { get { return _advancedCandidate; } }
        internal bool TestNonDesktopPress;
        internal bool TestExpansionMode { get { return _expansionMode; } }
        internal WheelExpansionTarget TestExpansionTarget { get { return _expansionTarget; } }
        internal IntPtr TestClosedHwnd;
        internal int TestCloseCount;
        internal string TestRemovedQuickPath;
        internal int TestQuickRemoveCount;
        internal int TestDepth { get { return _levels.Count; } }
        internal string TestCurrentFolderPath { get { return _folderPath; } }
        internal string TestCurrentSourcePath { get { return _sourcePath; } }
        internal WheelForm TestForm { get { return _form; } }
        internal int TestLaunchCountValue { get { return TestLaunchCount; } }
        internal bool TestHookLeftDown { get { return _hookLeftDown; } }
        internal bool TestHookRightDown { get { return _hookRightDown; } }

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

        /// <summary>Applies a backdrop effect id (see BackdropEffectRegistry) to the overlay.</summary>
        public void SetBackdropEffect(string effectId)
        {
            _backdropEffectId = effectId;
            WheelForm form = _form;
            if (form == null) return;
            try
            {
                if (form.IsHandleCreated && !form.IsDisposed)
                {
                    form.BeginInvoke(new Action(delegate
                    {
                        try { if (_form != null) _form.SetBackdropEffect(_backdropEffectId); }
                        catch { }
                    }));
                }
            }
            catch { }
        }

        /// <summary>Re-reads veil opacity, brightness and fade timings after the user moves a slider.</summary>
        public void ReloadBackdropSettings()
        {
            WheelForm form = _form;
            if (form == null) return;
            try
            {
                if (form.IsHandleCreated && !form.IsDisposed)
                {
                    form.BeginInvoke(new Action(delegate
                    {
                        try { if (_form != null) _form.ReloadBackdropSettings(); }
                        catch { }
                    }));
                }
            }
            catch { }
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
                try
                {
                    string effectId = _backdropEffectId;
                    if (string.IsNullOrEmpty(effectId)) effectId = AppSettings.GetBackdropEffect();
                    _form.SetBackdropEffect(effectId);
                }
                catch { }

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
                    DisposeLevels();
                    try { _form.Dispose(); } catch { }
                    _form = null;
                }
                CompleteFadeOut();
            }
            catch (Exception ex) { AppLog.Error("Cleanup failed", ex); }
        }

        /// <summary>Disposes the page that was kept alive for the closing fade.</summary>
        private void CompleteFadeOut()
        {
            LoadedPage old = _pendingDisposePage;
            _pendingDisposePage = null;
            if (old != null)
            {
                try { old.Dispose(); } catch { }
            }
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
                        if (_form != null)
                        {
                            _form.AdvanceAnimation(now);
                            UpdateDwell(now);
                        }
                    }
                    return;
                }

                if (_form != null && _form.IsFadingOut)
                {
                    _form.AdvanceAnimation(now);
                    if (_form.IsFadingOut) return;
                    CompleteFadeOut();
                }

                if (!_pressed) { StopTimer(); return; }
                if (!IsLeftButtonDown()) { CancelPress(); return; }

                Native.POINT cur;
                if (!TryGetCursorPoint(out cur)) { CancelPress(); return; }
                int threshold = (int)(PressDragThresholdDip * _systemDpi);
                int dx = cur.X - _downX;
                int dy = cur.Y - _downY;
                if (dx * dx + dy * dy > threshold * threshold) { CancelPress(); return; }

                if (_needsDesktopCheck)
                {
                    _needsDesktopCheck = false;
                    bool onDesktop = true;
                    IntPtr lv = IntPtr.Zero;
                    try
                    {
                        lv = DesktopListView.Find();
                        if (lv == IntPtr.Zero || !DesktopListView.IsPointOnDesktop(lv, new Native.POINT { X = _downX, Y = _downY })) onDesktop = false;
                    }
                    catch (Exception ex)
                    {
                        AppLog.Debug("Deferred desktop lookup failed: " + ex.Message);
                        onDesktop = false;
                    }
                    // The left+right chord belongs to the wheel on every surface, including the
                    // desktop itself. Previously desktop presses took the ordinary long-press
                    // path while the right button was already claimed, leaving Explorer with a
                    // context menu that could not be dismissed with the next click.
                    bool chordCapable = AppSettings.IsSpaceEnabled() && AppSettings.IsAdvancedSpaceEnabled() && !AppSettings.IsGameModeOn();
                    bool advancedCandidate = chordCapable;
                    if (!onDesktop && !chordCapable) { CancelPress(); return; }
                    _pressLv = lv;
                    _pressOnDesktop = onDesktop;
                    _advancedCandidate = advancedCandidate;
                    _advancedArmed = advancedCandidate && _hookRightDown;
                    _advancedRightOwned = _advancedArmed;
                    // If the right button was already held when the left press began, the sensitivity
                    // delay counts from the original press; otherwise from the right-button press.
                    _advancedHoldTick = _advancedArmed
                        ? (_advancedRightDownTick != 0 ? _advancedRightDownTick : _downTick) : 0;
                    _advancedActive = false;
                }

                if (_advancedCandidate)
                {
                    // Advanced mode waits until both buttons have been held for the sensitivity delay.
                    if (_advancedArmed && _hookRightDown)
                    {
                        if (unchecked(now - _advancedHoldTick) < _pressDelayMs) return;
                        if (!_enabled) { CancelPress(); return; }
                        if (!AppSettings.IsAdvancedSpaceEnabled() || AppSettings.IsGameModeOn()) { CancelPress(); return; }
                        TryEnterWheel(cur, true);
                        return;
                    }
                    // A plain left long-press on the desktop still opens the desktop folder.
                    // Only the chord goes to advanced space; non-desktop presses wait for right.
                    if (!_pressOnDesktop) return;
                }
                if (unchecked(now - _downTick) >= _pressDelayMs)
                {
                    if (!_enabled) { CancelPress(); return; }
                    TryEnterWheel(cur, false);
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

                    // The game-style binding recorder owns input until it captures a chord.
                    // Never let a click in the recorder arm a wheel press or a shortcut side
                    // effect. Keep the button ledger honest for releases arriving meanwhile.
                    if (QuickBindingCaptureState.IsCapturing)
                    {
                        if (msg == Native.WM_LBUTTONUP) _hookLeftDown = false;
                        else if (msg == Native.WM_RBUTTONUP) _hookRightDown = false;
                        return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                    }

                    bool rightWasDown = _hookRightDown;
                    if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONDBLCLK) _hookLeftDown = true;
                    else if (msg == Native.WM_LBUTTONUP) _hookLeftDown = false;
                    if (msg == Native.WM_RBUTTONDOWN) _hookRightDown = true;
                    else if (msg == Native.WM_RBUTTONUP) _hookRightDown = false;

                    // Claim the release of a right press that belonged to an activation chord or
                    // a pending long-press. Clear ownership here too: leaving it set made the
                    // first right press after opening advanced space look like the chord release,
                    // so quick grab/pin never fired and the next right click leaked through.
                    if (msg == Native.WM_RBUTTONUP && (_rightUpMustBeSwallowed || (_active && _advancedRightOwned)))
                    {
                        _rightUpMustBeSwallowed = false;
                        _advancedRightOwned = false;
                        return new IntPtr(1);
                    }

                    if (_active)
                    {
                        HandleActiveMouse(msg, x, y, mouseData);
                        // Never swallow cursor movement or the button-up: blocking moves freezes
                        // the pointer, and blocking the up leaves Windows thinking the button is
                        // still held (which breaks later long presses). Input is redirected to
                        // the overlay window by SetCapture, so the desktop never sees these events.
                        if (msg == Native.WM_MOUSEMOVE || msg == Native.WM_LBUTTONUP ||
                            (msg == Native.WM_RBUTTONUP && _advancedActive && !_advancedRightOwned))
                            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                        return new IntPtr(1);
                    }

                    // Quick-pin by mouse while Explorer or any other app is in front.
                    int pinDownButton = DownButton(msg, mouseData);
                    QuickBinding pinBinding = AppSettings.GetQuickPinBinding();
                    if (!_pressed && pinDownButton != 0 && AppSettings.IsQuickPinEnabled()
                        && pinBinding.IsMouse && pinBinding.Code == pinDownButton)
                    {
                        _swallowPinMouseButton = pinDownButton;
                        ThreadPool.QueueUserWorkItem(delegate { PinExplorerSelection(); });
                        return new IntPtr(1);
                    }
                    int pinUpButton = UpButton(msg, mouseData);
                    if (pinUpButton != 0 && pinUpButton == _swallowPinMouseButton)
                    {
                        _swallowPinMouseButton = 0;
                        return new IntPtr(1);
                    }

                    if (_pressed && _advancedCandidate)
                    {
                        if (msg == Native.WM_RBUTTONDOWN || msg == Native.WM_RBUTTONDBLCLK)
                        {
                            if (!_advancedArmed || _advancedRightOwned)
                            {
                                _advancedArmed = true;
                                _advancedRightOwned = true;
                                _rightUpMustBeSwallowed = true;
                                _advancedHoldTick = Environment.TickCount;
                            }
                            return new IntPtr(1);
                        }
                        if (msg == Native.WM_RBUTTONUP)
                        {
                            // Right released before the wheel opened: cancel the gesture and keep
                            // the app from seeing a dangling right-button release.
                            if (!_advancedRightOwned) return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                            CancelPress();
                            return new IntPtr(1);
                        }
                    }
                    // Holding right while a desktop/ordinary long press is in progress belongs
                    // to that gesture. Swallow both edges instead of leaking a context menu.
                    if (_pressed && msg == Native.WM_RBUTTONDOWN)
                    {
                        _rightUpMustBeSwallowed = true;
                        _advancedRightOwned = true;
                        _advancedRightDownTick = Environment.TickCount;
                        return new IntPtr(1);
                    }
                    if (msg == Native.WM_RBUTTONUP && _rightUpMustBeSwallowed)
                    {
                        _rightUpMustBeSwallowed = false;
                        _advancedRightOwned = false;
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

        private int DownButton(int msg, int mouseData)
        {
            if (msg == Native.WM_RBUTTONDOWN) return 1;
            if (msg == 0x0207) return 2;
            if (msg == Native.WM_XBUTTONDOWN) return ((mouseData >> 16) & 0xFFFF) == 2 ? 4 : 3;
            return 0;
        }

        private static int UpButton(int msg, int mouseData)
        {
            if (msg == Native.WM_RBUTTONUP) return 1;
            if (msg == 0x0208) return 2;
            if (msg == Native.WM_XBUTTONUP) return ((mouseData >> 16) & 0xFFFF) == 2 ? 4 : 3;
            return 0;
        }

        private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    int vk = Marshal.ReadInt32(lParam, 0);
                    if (QuickBindingCaptureState.IsCapturing)
                    {
                        // The recorder swallows the chord itself. Do not retain a modifier
                        // as held in the wheel's separate ledger.
                        if ((msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP) && vk >= 0 && vk < 256)
                            _hookKeys[vk] = false;
                        return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                    }
                    bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
                    int keyIndex = vk & 0xFF;
                    if (down) _hookKeys[keyIndex] = true;
                    else if (up) _hookKeys[keyIndex] = false;

                    if (down)
                    {
                        if (_swallowQuickGrabKey != 0 && vk == _swallowQuickGrabKey)
                            return new IntPtr(1);
                        QuickBinding pinBinding = AppSettings.GetQuickPinBinding();
                        if (AppSettings.IsQuickPinEnabled() && (_swallowQuickPin || (_active ? !_expansionMode : !_pressed))
                            && !pinBinding.IsMouse && IsChordDown(pinBinding))
                        {
                            if (_swallowQuickPin && vk == _quickPinVk) return new IntPtr(1);
                            _swallowQuickPin = true;
                            _quickPinVk = vk;
                            if (_active) ToggleQuickPinHovered();
                            else ThreadPool.QueueUserWorkItem(delegate { PinExplorerSelection(); });
                            return new IntPtr(1);
                        }
                        if (_active && !_swallowQuickPin && TryBeginQuickGrabKey(vk)) return new IntPtr(1);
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
                        if (_swallowQuickPin && vk == _quickPinVk)
                        {
                            _swallowQuickPin = false;
                            _quickPinVk = 0;
                            return new IntPtr(1);
                        }
                        if (_swallowQuickGrabKey != 0 && vk == _swallowQuickGrabKey)
                        {
                            _swallowQuickGrabKey = 0;
                            return new IntPtr(1);
                        }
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

        /// <summary>Uses the hook's own key-down ledger. GetAsyncKeyState is updated after the
        /// low-level callback and therefore misses freshly pressed modifiers (Ctrl+B, Shift+F8).</summary>
        private bool IsChordDown(QuickBinding binding)
        {
            if (binding.IsMouse || binding.Code <= 0 || binding.Code > 255) return false;
            if (!_hookKeys[binding.Code]) return false;
            if (binding.Ctrl && !(_hookKeys[17] || _hookKeys[162] || _hookKeys[163])) return false;
            if (binding.Alt && !(_hookKeys[18] || _hookKeys[164] || _hookKeys[165])) return false;
            if (binding.Shift && !(_hookKeys[16] || _hookKeys[160] || _hookKeys[161])) return false;
            if (binding.Win && !(_hookKeys[91] || _hookKeys[92])) return false;
            return true;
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
                // A fresh down is a new user action even if the synthetic/held chord state was
                // not followed by its release in a test or input was lost. Its release is no
                // longer the chord's release and must not be swallowed by the old ownership.
                _advancedRightOwned = false;
                // This down is swallowed below while the wheel is active. Its matching up must
                // be swallowed too unless a real OLE drag takes over the physical button.
                _rightUpMustBeSwallowed = true;
                QuickBinding pin = AppSettings.GetQuickPinBinding();
                if (pin.IsMouse && pin.Code == 1) ToggleQuickPinHovered();
                else if (TryBeginQuickGrab(1)) _rightUpMustBeSwallowed = false;
                else if (!_advancedActive) EndWheel(null);
            }
            else if (msg == 0x0207) // WM_MBUTTONDOWN
            {
                QuickBinding pin = AppSettings.GetQuickPinBinding();
                if (!_advancedActive && pin.IsMouse && pin.Code == 2) ToggleQuickPinHovered();
                else TryBeginQuickGrab(2);
            }
            else if (msg == 0x020B) // WM_XBUTTONDOWN
            {
                int xButton = (mouseData >> 16) & 0xFFFF;
                int button = xButton == 2 ? 4 : 3;
                QuickBinding pin = AppSettings.GetQuickPinBinding();
                if (!_advancedActive && pin.IsMouse && pin.Code == button) ToggleQuickPinHovered();
                else TryBeginQuickGrab(button);
            }
            else if (msg == Native.WM_MOUSEWHEEL)
            {
                int delta = (short)((mouseData >> 16) & 0xFFFF);
                if (_expansionMode && TryAdjustHovered(delta > 0 ? 1 : -1)) return;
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

        /// <summary>Ctrl+B while the space is open pins/unpins the hovered local file or folder.</summary>
        private void ToggleQuickPinHovered()
        {
            if (!_spaceMode || _expansionMode) return;
            WheelItem item = GetHoveredItem();
            if (item == null || string.IsNullOrEmpty(item.FullPath)) return;
            if (item.SpaceKind == WheelItem.KindSpaceWindow || item.SpaceKind == WheelItem.KindSpaceResident
                || item.SpaceKind == WheelItem.KindSpaceComm) return;
            string path = item.FullPath;
            if (SpacePins.IsWebUrl(path)) return;
            try { if (!File.Exists(path) && !Directory.Exists(path)) return; } catch { return; }
            bool pinned = QuickPinStore.Toggle(path);
            AppLog.Debug((pinned ? "Quick pinned: " : "Quick unpinned: ") + path);
            BeginLoadSpace();
        }

        /// <summary>Global Ctrl+B (or the configured shortcut): pin selected files/folders in Explorer.</summary>
        private void PinExplorerSelection()
        {
            try
            {
                List<string> selected = ExplorerSelection.ReadForeground();
                int changed = 0;
                foreach (string path in selected)
                    if (QuickPinStore.Pin(path)) changed++;
                AppLog.Debug("Quick pin from Explorer selection: " + changed + "/" + selected.Count);
            }
            catch (Exception ex) { AppLog.Error("Quick pin selection failed", ex); }
        }

        private bool TryBeginQuickGrabKey(int vk)
        {
            if (!_active || !AppSettings.IsQuickGrabEnabled()) return false;
            QuickBinding binding = AppSettings.GetQuickGrabBinding();
            if (binding.IsMouse || binding.Code != vk || !IsChordDown(binding)) return false;
            if (!TryBeginQuickGrab(0, true)) return false;
            _swallowQuickGrabKey = vk;
            return true;
        }

        /// <summary>
        /// Starts an out-of-window drag from the open wheel. The wheel is dismissed before OLE
        /// drag-drop begins so the target (Explorer, an editor, etc.) is no longer covered by the overlay.
        /// </summary>
        private bool TryBeginQuickGrab(int button)
        {
            return TryBeginQuickGrab(button, false);
        }

        private bool TryBeginQuickGrab(int button, bool keyboardInvocation)
        {
            if (!_active || (!_spaceMode && !_expansionMode) || _quickGrabBusy || !AppSettings.IsQuickGrabEnabled()) return false;
            QuickBinding binding = AppSettings.GetQuickGrabBinding();
            if (keyboardInvocation ? binding.IsMouse : (!binding.IsMouse || binding.Code != button)) return false;
            WheelItem item = GetHoveredItem();
            string[] paths;
            if (item == null) return false;
            if (_expansionMode)
            {
                // Only the built-in clipboard history exposes real files as regular expansion items.
                if (_expansionTarget == null || _expansionTarget.Expansion == null || _expansionTarget.Expansion.Id != "clipboard-history") return false;
                WheelExpansionItem expItem = item.Entry == null ? null : item.Entry.ExpansionItem;
                if (expItem == null) return false;
                List<string> files = new List<string>();
                if (expItem.FilePaths != null)
                    foreach (string candidate in expItem.FilePaths)
                        if (IsExistingFile(candidate) && !files.Contains(candidate)) files.Add(candidate);
                if (files.Count == 0 && IsExistingFile(expItem.IconPath)) files.Add(expItem.IconPath);
                paths = files.ToArray();
            }
            else
            {
                if (item.SpaceKind == WheelItem.KindSpaceWindow || item.SpaceKind == WheelItem.KindSpaceResident
                    || item.SpaceKind == WheelItem.KindSpaceComm || item.SpaceKind == WheelItem.KindSpaceUrl) return false;
                paths = IsExistingFile(item.FullPath) ? new string[] { item.FullPath } : new string[0];
            }
            if (paths.Length == 0) return false;
            _quickGrabBusy = true;
            try
            {
                AppLog.Debug("Quick grab: " + string.Join(" | ", paths));
                EndWheel(null);
#if TESTHOOKS
                if (_testMode)
                {
                    TestGrabbedPaths = paths;
                    TestGrabCount++;
                    _quickGrabBusy = false;
                    return true;
                }
#endif
                // A low-level hook must return promptly; otherwise Windows can remove it for
                // exceeding LowLevelHooksTimeout. Run the modal OLE drag loop afterwards.
                // DoDragDrop needs a visible, normal top-level window as its source. The wheel
                // overlay is a hidden layered window here and cannot act as an OLE drag source.
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        if (_form != null && _form.IsHandleCreated && !_form.IsDisposed)
                            _form.BeginInvoke((MethodInvoker)delegate { RunQuickGrab(paths); });
                        else _quickGrabBusy = false;
                    }
                    catch { _quickGrabBusy = false; }
                });
                return true;
            }
            catch (Exception ex)
            {
                _quickGrabBusy = false;
                AppLog.Error("Quick grab could not start", ex);
                return false;
            }
        }

        private bool IsExistingFile(string path)
        {
            if (string.IsNullOrEmpty(path) || SpacePins.IsWebUrl(path)) return false;
            try { return File.Exists(path) && !Directory.Exists(path); }
            catch { return false; }
        }

        private sealed class QuickDragSourceForm : Form
        {
            public QuickDragSourceForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                // Keep the near-invisible OLE source clear of the hot spot. A window directly
                // under the cursor can become the drop target itself and swallow the drop.
                Size = new Size(24, 24);
                Opacity = 0.01;
                TopMost = true;
                Cursor = Cursors.Default;
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; }
            }
        }

        private void RunQuickGrab(string[] paths)
        {
            QuickDragSourceForm source = null;
            try
            {
                // Obtain a fresh message loop before building the real visible drag source.
                Native.POINT pt;
                if (!Native.GetCursorPos(out pt)) pt = new Native.POINT();
                source = new QuickDragSourceForm();
                source.Location = new Point(pt.X + 18, pt.Y + 18);
                source.Show();
                source.Update();
                DataObject data = new DataObject();
                data.SetData(DataFormats.FileDrop, paths);
                // Copy is the only effect valid in every drop target (chat boxes commonly reject Move).
                // The Explorer context menu, not this drag, remains responsible for moving files.
                DragDropEffects effect = source.DoDragDrop(data, DragDropEffects.Copy);
                AppLog.Debug("Quick grab drag finished: " + effect + " (" + paths.Length + " file(s))");
            }
            catch (Exception ex) { AppLog.Error("Quick grab drag-drop failed", ex); }
            finally
            {
                if (source != null) { try { source.Close(); source.Dispose(); } catch { } }
                _quickGrabBusy = false;
            }
        }

        /// <summary>Mouse wheel on a percentage control (volume / brightness) adjusts it instead of flipping the wheel page.</summary>
        private bool TryAdjustHovered(int steps)
        {
            try
            {
                WheelLayout layout = _form == null ? null : _form.CurrentLayout;
                if (_form == null || layout == null || _page == null || _hoverIndex < 0 || _hoverIndex >= layout.Items.Count) return false;
                int idx = layout.Items[_hoverIndex].ItemIndex;
                if (idx < 0 || idx >= _page.Items.Count) return false;
                WheelItem item = _page.Items[idx];
                WheelExpansionItem expansionItem = item == null || item.Entry == null ? null : item.Entry.ExpansionItem;
                if (expansionItem == null || !expansionItem.WheelAdjustable || _expansionTarget == null || _expansionTarget.Expansion == null) return false;
                bool changed = _expansionTarget.Expansion.Adjust(_expansionTarget.Context, expansionItem, steps);
                if (changed)
                {
                    // UpdateLayeredWindow ignores WM_PAINT, so invalidating a
                    // layered wheel leaves the old percentage on screen.
                    _form.RequestRender();
                    AppLog.Debug("Adjusted expansion control: " + (expansionItem.Data as string ?? "") );
                }
                return true;
            }
            catch (Exception ex) { AppLog.Error("Adjust expansion control failed", ex); return false; }
        }

        private void OnGlobalMouseDown(int x, int y)
        {
            if (!_enabled || _active || _pressed) return;
            IntPtr lv = IntPtr.Zero;
            bool onDesktop = true;
            bool deferred = false;
#if TESTHOOKS
            if (TestMode && TestNonDesktopPress) onDesktop = false;
#endif
            if (TestMode)
            {
                if (onDesktop) lv = new IntPtr(1);
            }
            else
            {
                // Never call into Explorer from this low-level hook: DesktopListView.Find and the
                // synchronous ListView messages can block while Explorer is restarting (for example
                // right after an update), which used to make the taskbar and pointer feel frozen.
                // Record the press now and classify it asynchronously in TimerProc.
                deferred = true;
            }
            bool advanced = false;
            if (!deferred)
            {
                advanced = AppSettings.IsSpaceEnabled() && AppSettings.IsAdvancedSpaceEnabled() && !AppSettings.IsGameModeOn();
                if (!onDesktop && !advanced) return;
            }
            _pressed = true;
            _downX = x;
            _downY = y;
            _downTick = Environment.TickCount;
            _pressLv = lv;
            _pressDelayMs = AppSettings.GetPressDelayMs();
            _pressOnDesktop = onDesktop;
            _advancedRightDownTick = 0;
            _advancedCandidate = advanced;
            _advancedArmed = advanced && _hookRightDown;
            if (_hookRightDown) _rightUpMustBeSwallowed = true;
            // If the right button was already down before our left press, the target window saw that
            // initial button-down. Claim its matching button-up so releasing right cannot pop up a
            // context menu over the advanced wheel space.
            _advancedRightOwned = _advancedArmed;
            _advancedHoldTick = _advancedArmed ? _downTick : 0;
            _advancedActive = false;
            _needsDesktopCheck = deferred;
            EnsureTimer();
        }

        private void CancelPress()
        {
            _pressed = false;
            _advancedCandidate = false;
            _needsDesktopCheck = false;
            _advancedArmed = false;
            _advancedRightOwned = false;
            _advancedHoldTick = 0;
            _advancedRightDownTick = 0;
            _pressOnDesktop = false;
            // Keep the timer alive while the closing fade still needs animation ticks.
            if (!_active && (_form == null || !_form.IsFadingOut)) StopTimer();
        }

        // ------------------------------------------------------------------
        // Gesture / wheel lifecycle
        // ------------------------------------------------------------------

        private void TryEnterWheel(Native.POINT pt)
        {
            TryEnterWheel(pt, false);
        }

        private void TryEnterWheel(Native.POINT pt, bool advancedSpace)
        {
            if (!_enabled) { CancelPress(); return; }
            if (!IsLeftButtonDown()) { CancelPress(); return; }

            string folder = null;
            string sourcePath = null;
            Native.POINT iconCenter = pt;
            bool found;
            bool blank = false;
            if (advancedSpace)
            {
                // Advanced mode opens the wheel space above the active app, ignoring what is under the cursor.
                folder = null;
                sourcePath = null;
                found = false;
                blank = true;
            }
            else
#if TESTHOOKS
            if (TestMode)
            {
                if (TestBlank)
                {
                    found = false;
                    blank = true;
                }
                else
                {
                    folder = TestFolderPath;
                    found = !string.IsNullOrEmpty(folder);
                    iconCenter.X = TestCenterX;
                    iconCenter.Y = TestCenterY;
                    sourcePath = string.IsNullOrEmpty(TestSourcePath) ? folder : TestSourcePath;
                }
            }
            else
#endif
            {
                found = DesktopListView.TryGetFolderAtPoint(pt, out folder, out iconCenter, out sourcePath);
                if (!found) blank = DesktopListView.IsBlankDesktopPoint(pt);
            }
            if (!found && !blank)
            {
                CancelPress();
                return;
            }
            // Blank desktop long-press opens the wheel space; let users switch that gesture off.
            if (blank && !AppSettings.IsSpaceEnabled())
            {
                CancelPress();
                return;
            }

            bool ownedRightRelease = _advancedRightOwned;
            _pressed = false;
            _advancedCandidate = false;
            _needsDesktopCheck = false;
            _advancedArmed = false;
            _advancedRightDownTick = 0;
            _pressOnDesktop = false;
            // Keep ownership across the hand-off from "candidate" to "active": when the right
            // button went down after our left press (or before it), the matching button-up
            // must still be swallowed so the app below never opens a context menu.
            _advancedRightOwned = advancedSpace && ownedRightRelease;
            _advancedActive = advancedSpace;
            _active = true;
            _levels.Clear();
            ResetDwell();
            _enterX = pt.X;
            _enterY = pt.Y;
            _dragArmed = false;
            _hoverIndex = -1;
            _pageIndex = 0;
            _catalog = null;
            _page = null;
            _spaceMode = blank;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _openedFromPath = null;
            _expansionMode = false;
            _expansionTarget = null;
            _pendingExpansionTarget = null;
            _pendingExpansionItem = null;
            _pendingCloseHwnd = IntPtr.Zero;
            _pendingRemoveQuickPin = null;
            _noExpansionHwnd = IntPtr.Zero;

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

                if (blank)
                {
                    // Long press on blank desktop: the wheel space is centred on the mouse press point.
                    _folderPath = null;
                    _sourcePath = null;
                    _folderName = "转盘空间";
                    _spacePageIndex = 0;
                    if (TestMode)
                    {
                        _centerX = pt.X;
                        _centerY = pt.Y;
                    }
                    else
                    {
                        _centerX = pt.X - _monitorRect.Left;
                        _centerY = pt.Y - _monitorRect.Top;
                    }
                    _geometry = new WheelGeometry(_monitorRect.Width, _monitorRect.Height, _dpi, _centerX, _centerY);
                    if (_pressLv != IntPtr.Zero && Native.IsWindow(_pressLv))
                        Native.PostMessage(_pressLv, Native.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);
                    _form.ShowSpaceOverlay(_monitorRect, _dpi, _centerX, _centerY);
                    if (!TestMode) _form.SetEffectOrigin(_downX - _monitorRect.Left, _downY - _monitorRect.Top);
                    try { Native.SetCapture(_form.Handle); } catch { }
                    AppLog.Debug("Enter wheel space");
                    BeginLoadSpace();
                    return;
                }

                _folderPath = folder;
                _sourcePath = string.IsNullOrEmpty(sourcePath) ? folder : sourcePath;
                _folderName = Path.GetFileName(folder.TrimEnd('\\'));
                if (string.IsNullOrEmpty(_folderName)) _folderName = folder;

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
                if (!TestMode) _form.SetEffectOrigin(_downX - _monitorRect.Left, _downY - _monitorRect.Top);
                // Redirect mouse input to the overlay while the wheel is open, so the desktop
                // list view never sees moves/releases from this gesture.
                try { Native.SetCapture(_form.Handle); } catch { }
                AppLog.Debug("Enter wheel: " + folder);
                BeginLoadCatalog(_folderPath, _sourcePath);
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

        private void BeginLoadCatalog(string path, string hubPath)
        {
            int request = Interlocked.Increment(ref _loadRequest);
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
                            page = IconExtractor.LoadPage(catalog, 0, geometry, true, hubPath);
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

        private void BeginLoadSpace()
        {
            int request = Interlocked.Increment(ref _loadRequest);
            WheelGeometry geometry = _geometry;
            ThreadPool.QueueUserWorkItem(delegate
            {
                LoadedPage page = null;
                int pins = 0;
                int windows = 0;
                int residents = 0;
                string error = null;
                try
                {
                    if (request == Volatile.Read(ref _loadRequest))
                        page = WheelSpaceBuilder.Build(geometry, out pins, out windows, out residents);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    AppLog.Error("Load space failed", ex);
                }
                PostToWheel(delegate
                {
                    if (!_active || !_spaceMode || request != _loadRequest)
                    {
                        if (page != null) page.Dispose();
                        return;
                    }
                    LoadedPage old = _page;
                    _page = null;
                    if (error != null || page == null)
                    {
                        _form.SetError("转盘空间");
                        if (old != null) old.Dispose();
                        AppLog.Debug("Load space error: " + (error ?? "unknown"));
                        return;
                    }
                    _spacePinCount = pins;
                    _spaceWindowCount = windows;
                    _spaceResidentCount = residents;
                    _page = page;
                    _spacePageIndex = 0;
                    _form.SetSpacePage(page, pins, windows, residents, 0, true);
                    if (old != null && old != page) old.Dispose();
                    AppLog.Debug("Space loaded: pins=" + pins + ", windows=" + windows + ", residents=" + residents);
                    UpdateHoverToCursor();
                });
            });
        }

        private void ExpandWindowExpansion(WheelExpansionTarget target)
        {
            if (!_active || _form == null || _form.State != OverlayState.Ready) return;
            if (target == null || target.Expansion == null || target.Context == null) return;
            Native.POINT cur;
            if (!TryGetCursorPoint(out cur)) return;
            Rectangle rect;
            float dpi;
            if (!TryGetMonitorAt(cur, out rect, out dpi)) return;

            LevelState parent = new LevelState();
            parent.FolderPath = _folderPath;
            parent.SourcePath = _sourcePath;
            parent.FolderName = _folderName;
            parent.Catalog = _catalog;
            parent.Page = _page;
            parent.PageIndex = _pageIndex;
            parent.CenterX = _centerX;
            parent.CenterY = _centerY;
            parent.MonitorRect = _monitorRect;
            parent.Dpi = _dpi;
            parent.Geometry = _geometry;
            parent.IsSpace = _spaceMode;
            parent.SpacePinCount = _spacePinCount;
            parent.SpaceWindowCount = _spaceWindowCount;
            parent.SpaceResidentCount = _spaceResidentCount;
            parent.SpacePageIndex = _spacePageIndex;
            parent.OpenedFromPath = _openedFromPath;
            parent.ExpansionMode = _expansionMode;
            parent.ExpansionTarget = _expansionTarget;
            _levels.Push(parent);

            int request = Interlocked.Increment(ref _loadRequest);
            string exePath = target.Context.ProcessPath ?? "";
            _folderPath = exePath;
            _sourcePath = exePath;
            _folderName = string.IsNullOrEmpty(target.Context.WindowTitle) ? target.Expansion.DisplayName : target.Context.WindowTitle;
            _catalog = null;
            _page = null;
            _pageIndex = 0;
            _hoverIndex = -1;
            _spaceMode = false;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _spacePageIndex = 0;
            _openedFromPath = null;
            _expansionMode = true;
            _expansionTarget = target;
            _monitorRect = rect;
            _dpi = dpi;
            _centerX = cur.X - rect.Left;
            _centerY = cur.Y - rect.Top;
            _geometry = new WheelGeometry(rect.Width, rect.Height, _dpi, _centerX, _centerY);
            ResetDwell();

            _form.ShowChildLevel(_monitorRect, _dpi, _folderName, _centerX, _centerY);
            AppLog.Debug("Expand window: " + target.Expansion.Id + " (" + _folderName + ")");
            BeginLoadExpansion(target, exePath, _folderName, _geometry, request);
        }

        private void BeginLoadExpansion(WheelExpansionTarget target, string exePath, string folderName, WheelGeometry geometry, int request)
        {
            BeginLoadExpansionItems(target, null, exePath, folderName, geometry, request);
        }

        private void BeginLoadExpansionItems(WheelExpansionTarget target, WheelExpansionItem parentItem, string exePath, string folderName, WheelGeometry geometry, int request)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                FolderCatalog catalog = null;
                LoadedPage page = null;
                string error = null;
                try
                {
                    if (request == Volatile.Read(ref _loadRequest))
                    {
                        // Plugins run on this worker thread; exceptions are contained here so a
                        // broken expansion never takes the wheel down.
                        IList<WheelExpansionItem> expansionItems = parentItem == null
                            ? target.Expansion.Expand(target.Context)
                            : target.Expansion.ExpandItem(target.Context, parentItem);
                        if (expansionItems != null && expansionItems.Count > 0)
                        {
                            FolderCatalog cat = new FolderCatalog();
                            cat.FolderPath = exePath;
                            cat.FolderName = folderName;
                            cat.PageCapacity = geometry.PageCapacity;
                            for (int i = 0; i < expansionItems.Count && cat.Entries.Count < WheelExpansionRegistry.MaxExpansionItems; i++)
                            {
                                WheelExpansionItem expansionItem = expansionItems[i];
                                if (expansionItem == null || string.IsNullOrEmpty(expansionItem.Title)) continue;
                                FolderEntry e = new FolderEntry();
                                e.Name = expansionItem.Title;
                                e.DisplayName = expansionItem.Title;
                                e.FullPath = exePath;
                                e.IsDirectory = false;
                                e.ExpansionItem = expansionItem;
                                e.IconPath = expansionItem.IconPath;
                                cat.Entries.Add(e);
                            }
                            if (cat.Entries.Count > 0)
                            {
                                catalog = cat;
                                page = IconExtractor.LoadPage(cat, 0, geometry, true, exePath);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    AppLog.Error("Expand window failed: " + target.Expansion.Id, ex);
                }
                PostToWheel(delegate
                {
                    if (!_active || request != _loadRequest || !_expansionMode)
                    {
                        if (page != null) page.Dispose();
                        return;
                    }
                    LoadedPage old = _page;
                    _page = null;
                    if (catalog == null || page == null)
                    {
                        if (old != null) old.Dispose();
                        AppLog.Debug("No expansion items: " + (error ?? "empty"));
                        if (parentItem == null) _noExpansionHwnd = target.Context.WindowHandle;
                        PopLevel();
                        ResetDwell();
                        return;
                    }
                    _catalog = catalog;
                    _page = page;
                    _pageIndex = 0;
                    _form.SetPageData(catalog, page, 0);
                    if (old != null && old != page) old.Dispose();
                    AppLog.Debug((parentItem == null ? "Expansion loaded: " : "Expansion item loaded: ") + target.Expansion.Id + ", " + catalog.TotalCount + " item(s)");
                    UpdateHoverToCursor();
                });
            });
        }

        private void ChangePage(int delta)
        {
            if (!_active) return;
            if (_spaceMode)
            {
                // The wheel space pages only the second ring (open windows); the pinned ring stays.
                WheelLayout spaceLayout = _form.CurrentLayout;
                if (spaceLayout == null || spaceLayout.PageCount <= 1) return;
                int spaceTarget = spaceLayout.PageIndex + delta;
                if (spaceTarget < 0 || spaceTarget >= spaceLayout.PageCount) return;
                _spacePageIndex = spaceTarget;
                _hoverIndex = -1;
                ResetDwell();
                _form.SetSpacePageIndex(spaceTarget);
                UpdateHoverToCursor();
                AppLog.Debug("Space page: " + (spaceTarget + 1) + "/" + spaceLayout.PageCount);
                return;
            }
            if (_catalog == null) return;
            if (_catalog.PageCount <= 1) return;
            int target = _pageIndex + delta;
            if (target < 0 || target >= _catalog.PageCount) return;

            int request = Interlocked.Increment(ref _loadRequest);
            _pageIndex = target;
            _hoverIndex = -1;
            ResetDwell();
            _form.SetPageLoading(_catalog, target);
            LoadedPage old = _page;
            _page = null;
            if (old != null) old.Dispose();

            FolderCatalog catalog = _catalog;
            WheelGeometry geometry = _geometry;
            string hubPath = _sourcePath;
            ThreadPool.QueueUserWorkItem(delegate
            {
                LoadedPage page = null;
                string error = null;
                try
                {
                    if (request == Volatile.Read(ref _loadRequest))
                        page = IconExtractor.LoadPage(catalog, target, geometry, true, hubPath);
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

        // ------------------------------------------------------------------
        // Multi-level navigation
        // ------------------------------------------------------------------

        private void ResetDwell()
        {
            _dwellKind = 0;
            _dwellIndex = -1;
            _dwellStartTick = 0;
        }

        private void DisposeLevels()
        {
            while (_levels.Count > 0)
            {
                LevelState old = _levels.Pop();
                try { old.Dispose(); } catch { }
            }
        }

        private FolderEntry GetHoveredEntry()
        {
            if (_hoverIndex < 0 || _form == null) return null;
            WheelLayout layout = _form.CurrentLayout;
            LoadedPage page = _form.Page;
            if (layout == null || page == null || _hoverIndex >= layout.Items.Count) return null;
            int idx = layout.Items[_hoverIndex].ItemIndex;
            if (idx < 0 || idx >= page.Items.Count) return null;
            return page.Items[idx].Entry;
        }

        private WheelItem GetHoveredItem()
        {
            if (_hoverIndex < 0 || _form == null) return null;
            WheelLayout layout = _form.CurrentLayout;
            LoadedPage page = _form.Page;
            if (layout == null || page == null || _hoverIndex >= layout.Items.Count) return null;
            int idx = layout.Items[_hoverIndex].ItemIndex;
            if (idx < 0 || idx >= page.Items.Count) return null;
            return page.Items[idx];
        }

        private bool TryResolveChildFolder(FolderEntry entry, out string folder)
        {
            folder = null;
            if (entry == null) return false;
            if (entry.IsDirectory)
            {
                if (Directory.Exists(entry.FullPath))
                {
                    folder = entry.FullPath;
                    return true;
                }
                return false;
            }
            if (!string.Equals(Path.GetExtension(entry.FullPath), ".lnk", StringComparison.OrdinalIgnoreCase))
                return false;
            string key = entry.FullPath;
            string cached;
            if (_folderResolveCache.TryGetValue(key, out cached))
            {
                folder = cached;
                return !string.IsNullOrEmpty(folder);
            }
            string resolved = null;
            try { resolved = ShortcutResolver.ResolveFolder(entry.FullPath); }
            catch (Exception ex) { AppLog.Error("Resolve shortcut failed: " + key, ex); }
            if (_folderResolveCache.Count > 512) _folderResolveCache.Clear();
            _folderResolveCache[key] = resolved;
            folder = resolved;
            return !string.IsNullOrEmpty(folder);
        }

        private static bool IsInHub(WheelLayout layout, float x, float y)
        {
            if (layout == null) return false;
            float dx = x - layout.CenterX;
            float dy = y - layout.CenterY;
            float radius = layout.HubRadius + 4f * layout.DpiScale;
            return dx * dx + dy * dy <= radius * radius;
        }

        private static bool TryGetMonitorAt(Native.POINT pt, out Rectangle rect, out float dpi)
        {
            rect = Rectangle.Empty;
            dpi = 1f;
            IntPtr monitor = Native.MonitorFromPoint(pt, Native.MONITOR_DEFAULTTONEAREST);
            Native.MONITORINFO mi = new Native.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
            if (monitor == IntPtr.Zero || !Native.GetMonitorInfo(monitor, ref mi)) return false;
            rect = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            dpi = GetMonitorDpi(monitor);
            return true;
        }

        private void UpdateDwell(int now)
        {
            if (!_active || _form == null) return;
            OverlayState state = _form.State;
            if (state == OverlayState.Loading || state == OverlayState.PageLoading)
            {
                ResetDwell();
                return;
            }
            Native.POINT cur;
            if (!TryGetCursorPoint(out cur)) { ResetDwell(); return; }
            WheelLayout layout = _form.CurrentLayout;
            float lx = cur.X - _monitorRect.Left;
            float ly = cur.Y - _monitorRect.Top;
            bool inHub = IsInHub(layout, lx, ly);

            if (state == OverlayState.Empty || state == OverlayState.Error)
            {
                BlankDwell(now);
                return;
            }
            if (state != OverlayState.Ready) { ResetDwell(); return; }

            if (_hoverIndex >= 0 && !inHub)
            {
                string childFolder;
                FolderEntry entry = GetHoveredEntry();
                if (entry != null && TryResolveChildFolder(entry, out childFolder))
                {
                    if (_dwellKind != 1 || _dwellIndex != _hoverIndex || _dwellRequest != _loadRequest)
                    {
                        _dwellKind = 1;
                        _dwellIndex = _hoverIndex;
                        _dwellRequest = _loadRequest;
                        _dwellStartTick = now;
                        return;
                    }
                    if (unchecked(now - _dwellStartTick) >= SubFolderDwellMs)
                    {
                        ResetDwell();
                        ExpandIntoHoveredFolder();
                    }
                    return;
                }
                // Hovering a window in the wheel space that has an expansion (built-in browser
                // tabs or a plugin-provided WheelExpansion) opens it after 0.5s.
                WheelItem hoveredItem = GetHoveredItem();
                if (_spaceMode && hoveredItem != null &&
                    (hoveredItem.SpaceKind == WheelItem.KindSpaceWindow || hoveredItem.SpaceKind == WheelItem.KindSpaceResident)
                    && hoveredItem.Expansion != null && hoveredItem.WindowHandle != _noExpansionHwnd)
                {
                    if (_dwellKind != 3 || _dwellIndex != _hoverIndex || _dwellRequest != _loadRequest)
                    {
                        _dwellKind = 3;
                        _dwellIndex = _hoverIndex;
                        _dwellRequest = _loadRequest;
                        _dwellStartTick = now;
                        return;
                    }
                    if (unchecked(now - _dwellStartTick) >= SubFolderDwellMs)
                    {
                        ResetDwell();
                        ExpandWindowExpansion(hoveredItem.Expansion);
                    }
                    return;
                }
                // An item of the expanded window level may ask to be activated on hover alone
                // (for example "open the conversation with this person" after resting on it).
                if (_expansionMode)
                {
                    FolderEntry expansionEntry = GetHoveredEntry();
                    WheelExpansionItem expansionItem = expansionEntry == null ? null : expansionEntry.ExpansionItem;
                    if (expansionItem != null && expansionItem.Expandable)
                    {
                        if (_dwellKind != 5 || _dwellIndex != _hoverIndex || _dwellRequest != _loadRequest)
                        {
                            _dwellKind = 5;
                            _dwellIndex = _hoverIndex;
                            _dwellRequest = _loadRequest;
                            _dwellStartTick = now;
                            return;
                        }
                        if (unchecked(now - _dwellStartTick) >= SubFolderDwellMs)
                        {
                            ResetDwell();
                            ExpandIntoHoveredExpansionItem();
                        }
                        return;
                    }
                    if (expansionItem != null && expansionItem.HoverActivate)
                    {
                        if (_dwellKind != 4 || _dwellIndex != _hoverIndex || _dwellRequest != _loadRequest)
                        {
                            _dwellKind = 4;
                            _dwellIndex = _hoverIndex;
                            _dwellRequest = _loadRequest;
                            _dwellStartTick = now;
                            return;
                        }
                        if (unchecked(now - _dwellStartTick) >= SubFolderDwellMs)
                        {
                            ResetDwell();
                            _pendingExpansionTarget = _expansionTarget;
                            _pendingExpansionItem = expansionItem;
                            EndWheel(null);
                        }
                        return;
                    }
                }
                ResetDwell();
                return;
            }
            if (_hoverIndex < 0 && !inHub)
            {
                BlankDwell(now);
                return;
            }
            ResetDwell();
        }

        private void BlankDwell(int now)
        {
            if (_levels.Count == 0) { ResetDwell(); return; }
            if (_dwellKind != 2)
            {
                _dwellKind = 2;
                _dwellIndex = -1;
                _dwellStartTick = now;
                return;
            }
            if (unchecked(now - _dwellStartTick) >= BlankPopMs)
            {
                ResetDwell();
                PopLevel();
            }
        }

        private void ExpandIntoHoveredFolder()
        {
            if (!_active || _form == null || _form.State != OverlayState.Ready) return;
            FolderEntry entry = GetHoveredEntry();
            if (entry == null) return;
            string childFolder;
            if (!TryResolveChildFolder(entry, out childFolder)) return;
            Native.POINT cur;
            if (!TryGetCursorPoint(out cur)) return;
            Rectangle rect;
            float dpi;
            if (!TryGetMonitorAt(cur, out rect, out dpi)) return;

            // Keep the current level (including its loaded page) underneath the gray veil.
            LevelState parent = new LevelState();
            parent.FolderPath = _folderPath;
            parent.SourcePath = _sourcePath;
            parent.FolderName = _folderName;
            parent.Catalog = _catalog;
            parent.Page = _page;
            parent.PageIndex = _pageIndex;
            parent.CenterX = _centerX;
            parent.CenterY = _centerY;
            parent.MonitorRect = _monitorRect;
            parent.Dpi = _dpi;
            parent.Geometry = _geometry;
            parent.IsSpace = _spaceMode;
            parent.SpacePinCount = _spacePinCount;
            parent.SpaceWindowCount = _spaceWindowCount;
            parent.SpaceResidentCount = _spaceResidentCount;
            parent.SpacePageIndex = _spacePageIndex;
            parent.OpenedFromPath = _openedFromPath;
            parent.ExpansionMode = _expansionMode;
            parent.ExpansionTarget = _expansionTarget;
            _levels.Push(parent);

            Interlocked.Increment(ref _loadRequest);
            // Remember the folder (or folder shortcut) this level was expanded from, so releasing
            // right here (the hub of the new level) opens that folder instead of just exiting.
            _openedFromPath = entry.FullPath;
            _folderPath = childFolder;
            _sourcePath = entry.FullPath;
            _folderName = Path.GetFileName(childFolder.TrimEnd('\\'));
            if (string.IsNullOrEmpty(_folderName)) _folderName = childFolder;
            _catalog = null;
            _page = null;
            _pageIndex = 0;
            _hoverIndex = -1;
            _spaceMode = false;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _spacePageIndex = 0;
            _expansionMode = false;
            _expansionTarget = null;
            _monitorRect = rect;
            _dpi = dpi;
            // The new level opens where the cursor currently is, not at the parent's center.
            _centerX = cur.X - rect.Left;
            _centerY = cur.Y - rect.Top;
            _geometry = new WheelGeometry(rect.Width, rect.Height, _dpi, _centerX, _centerY);
            ResetDwell();

            _form.ShowChildLevel(_monitorRect, _dpi, _folderName, _centerX, _centerY);
            AppLog.Debug("Expand level " + _levels.Count + ": " + childFolder + " (from " + entry.FullPath + ")");
            BeginLoadCatalog(_folderPath, _sourcePath);
        }

        /// <summary>
        /// Opens the child level of an expansion item whose Expandable flag is set (for example
        /// a bookmark folder or a file-system folder). The expansion state stays active so
        /// releasing on the child entries hands them back to the same expansion's Activate,
        /// and popping returns to the expansion level.
        /// </summary>
        private void ExpandIntoHoveredExpansionItem()
        {
            if (!_active || _form == null || _form.State != OverlayState.Ready) return;
            if (!_expansionMode || _expansionTarget == null || _expansionTarget.Expansion == null || _expansionTarget.Context == null) return;
            FolderEntry entry = GetHoveredEntry();
            WheelExpansionItem item = entry == null ? null : entry.ExpansionItem;
            if (item == null || !item.Expandable) return;
            Native.POINT cur;
            if (!TryGetCursorPoint(out cur)) return;
            Rectangle rect;
            float dpi;
            if (!TryGetMonitorAt(cur, out rect, out dpi)) return;

            LevelState parent = new LevelState();
            parent.FolderPath = _folderPath;
            parent.SourcePath = _sourcePath;
            parent.FolderName = _folderName;
            parent.Catalog = _catalog;
            parent.Page = _page;
            parent.PageIndex = _pageIndex;
            parent.CenterX = _centerX;
            parent.CenterY = _centerY;
            parent.MonitorRect = _monitorRect;
            parent.Dpi = _dpi;
            parent.Geometry = _geometry;
            parent.IsSpace = _spaceMode;
            parent.SpacePinCount = _spacePinCount;
            parent.SpaceWindowCount = _spaceWindowCount;
            parent.SpaceResidentCount = _spaceResidentCount;
            parent.SpacePageIndex = _spacePageIndex;
            parent.OpenedFromPath = _openedFromPath;
            parent.ExpansionMode = _expansionMode;
            parent.ExpansionTarget = _expansionTarget;
            _levels.Push(parent);

            int request = Interlocked.Increment(ref _loadRequest);
            string exePath = _expansionTarget.Context.ProcessPath ?? "";
            _folderPath = exePath;
            _sourcePath = exePath;
            _folderName = item.Title;
            _catalog = null;
            _page = null;
            _pageIndex = 0;
            _hoverIndex = -1;
            _spaceMode = false;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _spacePageIndex = 0;
            _openedFromPath = null;
            _monitorRect = rect;
            _dpi = dpi;
            _centerX = cur.X - rect.Left;
            _centerY = cur.Y - rect.Top;
            _geometry = new WheelGeometry(rect.Width, rect.Height, _dpi, _centerX, _centerY);
            ResetDwell();

            _form.ShowChildLevel(_monitorRect, _dpi, _folderName, _centerX, _centerY);
            AppLog.Debug("Expand item: " + _expansionTarget.Expansion.Id + " (" + _folderName + ")");
            BeginLoadExpansionItems(_expansionTarget, item, exePath, _folderName, _geometry, request);
        }

        private void PopLevel()
        {
            if (_levels.Count == 0 || !_active) return;
            Interlocked.Increment(ref _loadRequest);
            _hoverIndex = -1;
            LoadedPage old = _page;
            _page = null;
            _catalog = null;
            if (old != null)
            {
                try { old.Dispose(); } catch { }
            }

            LevelState level = _levels.Pop();
            _folderPath = level.FolderPath;
            _sourcePath = level.SourcePath;
            _folderName = level.FolderName;
            _catalog = level.Catalog;
            _page = level.Page;
            _pageIndex = level.PageIndex;
            _centerX = level.CenterX;
            _centerY = level.CenterY;
            _monitorRect = level.MonitorRect;
            _dpi = level.Dpi;
            _geometry = level.Geometry;
            _spaceMode = level.IsSpace;
            _spacePinCount = level.SpacePinCount;
            _spaceWindowCount = level.SpaceWindowCount;
            _spaceResidentCount = level.SpaceResidentCount;
            _spacePageIndex = level.SpacePageIndex;
            _openedFromPath = level.OpenedFromPath;
            _expansionMode = level.ExpansionMode;
            _expansionTarget = level.ExpansionTarget;
            ResetDwell();

            if (_spaceMode)
            {
                if (string.IsNullOrEmpty(_folderName)) _folderName = "转盘空间";
                _form.RestoreSpaceLevel(_monitorRect, _dpi, _centerX, _centerY, _page, _spacePinCount, _spaceWindowCount, _spaceResidentCount, _spacePageIndex);
            }
            else
            {
                _form.RestoreLevel(_monitorRect, _dpi, _folderName, _centerX, _centerY, _catalog, _page, _pageIndex);
            }
            UpdateHoverToCursor();
            AppLog.Debug("Return to parent level: " + (_spaceMode ? "转盘空间" : _folderPath));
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
            if (layout != null && page != null && page.Items.Count > 0 && (_form.Visible || WheelForm.SuppressWindow))
            {
                float cx = x - _monitorRect.Left;
                float cy = y - _monitorRect.Top;
                hover = layout.HitTest(cx, cy);
            }
            if (hover != _hoverIndex)
            {
                _hoverIndex = hover;
                ResetDwell();
                _form.SetHover(hover);
            }
            bool closeHot = false;
            if (hover >= 0 && !_expansionMode)
                closeHot = _form.IsCloseButtonAt(x - _monitorRect.Left, y - _monitorRect.Top);
            _form.SetCloseHot(closeHot);
        }

        private void FinishGestureAt(int x, int y)
        {
            if (!_active) return;
            UpdatePointer(x, y, true);
            string launchPath = null;
            IntPtr switchHwnd = IntPtr.Zero;
            WheelLayout layout = _form.CurrentLayout;
            LoadedPage page = _form.Page;
            if (_dragArmed && _hoverIndex >= 0 && layout != null && page != null && _hoverIndex < layout.Items.Count)
            {
                int idx = layout.Items[_hoverIndex].ItemIndex;
                if (idx >= 0 && idx < page.Items.Count)
                {
                    WheelItem item = page.Items[idx];
                    if (_expansionMode)
                    {
                        // An item of the expanded window level: hand it back to its expansion
                        // after the wheel has closed.
                        if (item.Entry != null && item.Entry.ExpansionItem != null)
                        {
                            _pendingExpansionTarget = _expansionTarget;
                            _pendingExpansionItem = item.Entry.ExpansionItem;
                        }
                    }
                    else if (item.SpaceKind == WheelItem.KindSpaceWindow)
                    {
                        if (_form.IsCloseButtonAt(x - _monitorRect.Left, y - _monitorRect.Top))
                            _pendingCloseHwnd = item.WindowHandle;
                        else
                        {
                            switchHwnd = item.WindowHandle;
                            try { QuickPinStore.RecordOpened(item.FullPath); } catch { }
                        }
                    }
                    else if (item.QuickPinned && _form.IsCloseButtonAt(x - _monitorRect.Left, y - _monitorRect.Top))
                    {
                        // The badge on a quick pin only detaches it from the wheel; never close
                        // the app or remove/launch the real file or folder.
                        _pendingRemoveQuickPin = item.FullPath;
                    }
                    else if (item.SpaceKind == WheelItem.KindSpaceComm)
                    {
                        // Switch to the app's real main window (it may be hidden in the tray), or
                        // launch it again when the window disappeared after the wheel was built.
                        if (item.WindowHandle != IntPtr.Zero)
                        {
                            switchHwnd = item.WindowHandle;
                            try { QuickPinStore.RecordOpened(item.FullPath); } catch { }
                        }
                        else launchPath = item.FullPath;
                    }
                    else launchPath = item.FullPath;
                }
            }
            else if (_hoverIndex < 0 && layout != null
                && IsInHub(layout, x - _monitorRect.Left, y - _monitorRect.Top))
            {
                if (_expansionMode)
                {
                    // Releasing on the centre of an expanded level switches to the window it belongs to.
                    if (_expansionTarget != null && _expansionTarget.Context != null)
                        switchHwnd = _expansionTarget.Context.WindowHandle;
                }
                else if (!string.IsNullOrEmpty(_openedFromPath))
                {
                    // The cursor is still on the hub of a level that was entered by dwelling on a
                    // folder: releasing here opens that folder (it used to just cancel the wheel).
                    launchPath = _openedFromPath;
                }
            }
            EndWheel(launchPath, switchHwnd);
        }

        private void SwitchToWindow(IntPtr hwnd)
        {
#if TESTHOOKS
            if (_testMode)
            {
                TestSwitchedHwnd = hwnd;
                TestSwitchCount++;
                return;
            }
#endif
            WindowSwitcher.SwitchTo(hwnd);
        }

        private void EndWheel(string launchPath)
        {
            EndWheel(launchPath, IntPtr.Zero);
        }

        private void EndWheel(string launchPath, IntPtr switchHwnd)
        {
            bool wasActive = _active;
            // The chord swallows the right-button down. If left is released first, keep
            // ownership of the still-held right button until its up arrives; passing that
            // orphan up to Explorer opens a context menu that cannot be dismissed.
            bool keepRightUp = _hookRightDown && _advancedRightOwned;
            _active = false;
            _pressed = false;
            _advancedCandidate = false;
            _needsDesktopCheck = false;
            _advancedArmed = false;
            _advancedRightOwned = false;
            if (keepRightUp) _rightUpMustBeSwallowed = true;
            _advancedActive = false;
            _advancedHoldTick = 0;
            _dragArmed = false;
            _hoverIndex = -1;
            _repeatPgUp = false;
            _repeatPgDn = false;
            ResetDwell();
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
                _sourcePath = null;
                _pageIndex = 0;
                _spaceMode = false;
                _spacePinCount = 0;
                _spaceWindowCount = 0;
                _spaceResidentCount = 0;
                _spacePageIndex = 0;
                _openedFromPath = null;
                _expansionMode = false;
                _expansionTarget = null;
                _noExpansionHwnd = IntPtr.Zero;
                if (old != null)
                {
                    if (_form != null && _form.IsFadingOut)
                    {
                        CompleteFadeOut();
                        _pendingDisposePage = old;
                    }
                    else
                    {
                        try { old.Dispose(); } catch { }
                    }
                }
                DisposeLevels();
                if (_pressLv != IntPtr.Zero && Native.IsWindow(_pressLv))
                    Native.PostMessage(_pressLv, Native.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);
                if (switchHwnd != IntPtr.Zero)
                    AppLog.Debug("Wheel switch window: " + switchHwnd);
                else
                    AppLog.Debug(string.IsNullOrEmpty(launchPath) ? "Wheel cancelled" : "Wheel launch: " + launchPath);
            }
            // While the closing fade is running the timer keeps driving AdvanceAnimation
            // (and disposes the pending page when it finishes); otherwise stop it right away.
            if (_form == null || !_form.IsFadingOut) StopTimer();
            IntPtr closeHwnd = _pendingCloseHwnd;
            string removeQuickPin = _pendingRemoveQuickPin;
            WheelExpansionTarget expansionTarget = _pendingExpansionTarget;
            WheelExpansionItem expansionItem = _pendingExpansionItem;
            _pendingCloseHwnd = IntPtr.Zero;
            _pendingRemoveQuickPin = null;
            _pendingExpansionTarget = null;
            _pendingExpansionItem = null;
            if (closeHwnd != IntPtr.Zero) CloseWindowForGesture(closeHwnd);
            if (!string.IsNullOrEmpty(removeQuickPin)) RemoveQuickPinForGesture(removeQuickPin);
            if (expansionItem != null) ActivateExpansionItem(expansionTarget, expansionItem);
            if (switchHwnd != IntPtr.Zero) SwitchToWindow(switchHwnd);
            if (!string.IsNullOrEmpty(launchPath)) Launch(launchPath);
        }

        private void CloseWindowForGesture(IntPtr hwnd)
        {
            AppLog.Debug("Wheel close window: " + hwnd);
#if TESTHOOKS
            if (_testMode)
            {
                TestClosedHwnd = hwnd;
                TestCloseCount++;
                return;
            }
#endif
            WindowSwitcher.Close(hwnd);
        }

        private void RemoveQuickPinForGesture(string path)
        {
            AppLog.Debug("Wheel remove quick pin: " + path);
            bool wasPinned = QuickPinStore.IsPinned(path);
            try { QuickPinStore.Remove(path); }
            catch (Exception ex) { AppLog.Error("Wheel remove quick pin failed", ex); return; }
            if (!wasPinned) return;
#if TESTHOOKS
            if (_testMode)
            {
                TestRemovedQuickPath = path;
                TestQuickRemoveCount++;
                return;
            }
#endif
        }

        private void ActivateExpansionItem(WheelExpansionTarget target, WheelExpansionItem item)
        {
            if (target == null || target.Expansion == null || item == null) return;
            AppLog.Debug("Wheel expansion activate: " + target.Expansion.Id);
#if TESTHOOKS
            if (_testMode)
            {
                try { target.Expansion.Activate(target.Context, item); }
                catch (Exception ex) { AppLog.Error("Wheel expansion activate failed: " + target.Expansion.Id, ex); }
                return;
            }
#endif
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { target.Expansion.Activate(target.Context, item); }
                catch (Exception ex) { AppLog.Error("Wheel expansion activate failed: " + target.Expansion.Id, ex); }
            });
        }

        private void Launch(string path)
        {
            try { QuickPinStore.RecordOpened(path); } catch { }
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
                    ProcessStartInfo startInfo;
                    if (SpacePins.IsWebUrl(path))
                        startInfo = WebLinkLauncher.CreateStartInfo(path, AppSettings.GetPreferredBrowser());
                    else
                        startInfo = new ProcessStartInfo { FileName = path, UseShellExecute = true };
                    Process.Start(startInfo);
                }
                catch (Exception ex)
                {
                    AppLog.Error("Launch failed: " + path, ex);
                    string name = path;
                    if (SpacePins.IsWebUrl(path))
                    {
                        name = SpacePinStore.EffectiveName(path);
                        ReportError("无法用浏览器打开「" + name + "」：" + ex.Message);
                    }
                    else
                    {
                        try { name = SpacePinStore.EffectiveName(path); } catch { name = Path.GetFileName(path); }
                        ReportError("无法启动「" + name + "」：" + ex.Message);
                    }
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
