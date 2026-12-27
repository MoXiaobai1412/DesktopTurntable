using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    public enum OverlayState
    {
        Hidden,
        Loading,
        PageLoading,
        Ready,
        Empty,
        Error
    }

    /// <summary>
    /// Full-screen dimmed overlay with the wheel. Created and painted on the wheel thread only.
    /// It never occupies the mouse (WS_EX_TRANSPARENT); the low-level hook in WheelController drives it.
    /// </summary>
    public sealed class WheelForm : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const float DefaultTargetOpacity = 0.88f;
        private const int RevealDurationMs = 320;
        private float _targetOpacity = DefaultTargetOpacity;
        private float _windowAlpha = 1f;
        private int _veilFadeMs = 260;
        private int _veilFadeOutMs = 260;
        private float _backdropBrightness = 1f;
        private int _backdropBlur;
        private float _effectOriginX;
        private float _effectOriginY;
        private float _backdropOriginX;
        private float _backdropOriginY;
        private Bitmap _backdropScratch;
        // Per-pixel layered surface: only the veil is translucent, the wheel, icons and
        // labels above it are composited with their own (normally fully opaque) alpha.
        private Bitmap _layerBitmap;
        private IntPtr _layerDib;
        private IntPtr _layerMemDc;
        private IntPtr _layerOldBitmap;
        private IntPtr _layerBits;
        private int _layerW;
        private int _layerH;
        // Small, reusable scratch used by the in-place blur. The old full-frame managed
        // copies were several tens of MB; these rows only occupy a few KB plus the ring.
        private byte[] _rowInput;
        private byte[] _rowPixels;
        private byte[] _blurRing;
        private int[] _blurSumB;
        private int[] _blurSumG;
        private int[] _blurSumR;
        private ushort[] _blurDiv;
        private int _blurDivWindow;
        private byte[] _brightnessLut;
        private float _brightnessLutValue;
        private const float RingDelayStep = 0.10f;
        private const float RevealStartScale = 0.40f;

        private readonly string _fontName = "Microsoft YaHei UI";
        private Rectangle _monitorBounds;
        private float _dpi = 1f;
        private OverlayState _state = OverlayState.Hidden;
        private string _folderName = "";
        private FolderCatalog _catalog;
        private LoadedPage _page;
        private WheelLayout _layout;
        private int _pageIndex;
        private int _hoverIndex = -1;
        private float _hoverProgress;
        private int _hoverOutIndex = -1;
        private float _hoverOutProgress;
        private float _hoverOutStart;
        private int _hoverAnimStartTick;
        private bool _closeHot;
        private float _centerX;
        private float _centerY;
        private Font _labelFont;
        private Font _labelHoverFont;
        private float _labelFontPx;
        private float _labelHoverFontPx;
        private bool _animating;
        private int _animStartTick;
        private float _animT = 1f;
        private int _veilStartTick;
        private bool _fadeOut;
        private int _fadeOutStartTick;
        private float _fadeOutFrom;

        // Backdrop ("灰幕") effect.
        private BackdropEffect _effect;
        private string _effectId = "";
        private Bitmap _backdropStatic;
        private int _backdropWidth;
        private int _backdropHeight;
        private float _backdropDpi;
        private BackdropEffect _backdropOwner;
        private double _effectSeconds;
        private int _lastEffectTick;
        private int _lastEffectInvalidate;
        private int _lastTopMostTick;
        private const int TopMostRefreshMs = 30;
        private const int TopMostEventDedupMs = 12;
        private IntPtr _topMostReorderHook;
        private IntPtr _topMostForegroundHook;
        private Native.WinEventDelegate _topMostWinEventProc;
        private bool _topMostGuardRunning;
        private bool _raisingTopMost;
        private int _lastTopMostEventTick;
        private int _topMostWakePending;
        private int _spacePageIndex;

        // Wheel space (desktop blank long-press).
        private bool _spaceMode;
        private int _spacePinCount;
        private int _spaceWindowCount;
        private int _spaceResidentCount;

        public WheelForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(28, 30, 34);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "DesktopTurntable Overlay";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            UpdateStyles();
            SetBackdropEffect(BackdropEffectRegistry.DefaultId);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopTopMostGuard();
                _topMostWinEventProc = null;
                if (_labelFont != null)
                {
                    _labelFont.Dispose();
                    _labelFont = null;
                }
                if (_labelHoverFont != null)
                {
                    _labelHoverFont.Dispose();
                    _labelHoverFont = null;
                }
                DisposeBackdropStatic();
                DisposeLayerSurface();
            }
            base.Dispose(disposing);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if ((uint)m.Msg == Native.WM_APP_TOPMOST_GUARD)
            {
                System.Threading.Interlocked.Exchange(ref _topMostWakePending, 0);
                if (_topMostGuardRunning && Visible && !IsDisposed && IsHandleCreated)
                {
                    int nowTick = Environment.TickCount;
                    if (unchecked(nowTick - _lastTopMostEventTick) >= TopMostEventDedupMs)
                    {
                        _lastTopMostEventTick = nowTick;
                        RaiseTopMost(nowTick);
                    }
                }
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Forces handle creation at idle time so first activation has no handle-creation delay.</summary>
        public void Prepare()
        {
            if (!IsHandleCreated)
            {
                IntPtr unused = Handle;
            }
        }

        public WheelLayout CurrentLayout { get { return _layout; } }
        public LoadedPage Page { get { return _page; } }
        public OverlayState State { get { return _state; } }
        public string EffectId { get { return _effectId; } }
        /// <summary>True while the overlay is playing its closing fade (dimmed veil turning transparent).</summary>
        public bool IsFadingOut { get { return _fadeOut; } }

        /// <summary>Switches the backdrop effect id (built-in or plugin). Unknown ids fall back to the default.</summary>
        public void SetBackdropEffect(string effectId)
        {
            BackdropEffectEntry entry = BackdropEffectRegistry.Find(effectId);
            BackdropEffect fx = entry != null ? entry.Effect : null;
            string id = entry != null ? entry.Id : "";
            if (_effect == fx && string.Equals(_effectId, id, StringComparison.OrdinalIgnoreCase)) return;
            _effect = fx;
            _effectId = id;
            if (fx != null) fx.SetOrigin(_effectOriginX, _effectOriginY);
            DisposeBackdropStatic();
            RequestRender();
        }

        /// <summary>Reloads veil opacity, brightness and fade timing from the control-panel settings.</summary>
        public void ReloadBackdropSettings()
        {
            WheelLayout.ReloadVisualSettings();
            _targetOpacity = AppSettings.GetBackdropOpacity();
            _veilFadeMs = AppSettings.GetBackdropFadeInMs();
            _veilFadeOutMs = AppSettings.GetBackdropFadeOutMs();
            _backdropBrightness = AppSettings.GetBackdropBrightness();
            _backdropBlur = AppSettings.IsBackdropBlurEnabled() ? AppSettings.GetBackdropBlur() : 0;
            DisposeBackdropStatic();
            if (_effect != null) _effect.SetOrigin(_effectOriginX, _effectOriginY);
            // Apply View-settings edits to the page already on screen as well as to the next open.
            if (_page != null)
            {
                try
                {
                    IconExtractor.RebuildPageSprites(_page, _dpi);
                    Rectangle bounds = new Rectangle(0, 0, Math.Max(1, _monitorBounds.Width), Math.Max(1, _monitorBounds.Height));
                    if (_spaceMode)
                    {
                        ApplySpaceLayout(_page, _spacePinCount, _spaceWindowCount, _spaceResidentCount, _spacePageIndex);
                    }
                    else if (_catalog != null)
                    {
                        _layout = WheelLayout.Build(bounds, _dpi, _centerX, _centerY, _page.Items.Count,
                            _pageIndex, _catalog.PageCount, _catalog.TotalCount);
                    }
                    if (_layout != null && _hoverIndex >= _layout.Items.Count) { _hoverIndex = -1; ResetHoverFields(); }
                }
                catch (Exception ex) { AppLog.Error("Apply live view settings failed", ex); }
            }
            if (IsHandleCreated && Visible) RequestRender();
        }

        /// <summary>Centres position-aware effects (solar system, ripples) on the long-press point in monitor coordinates.</summary>
        public void SetEffectOrigin(float x, float y)
        {
            if (Math.Abs(_effectOriginX - x) < 0.01f && Math.Abs(_effectOriginY - y) < 0.01f) return;
            _effectOriginX = x;
            _effectOriginY = y;
            if (_effect != null) _effect.SetOrigin(x, y);
            DisposeBackdropStatic();
            RequestRender();
        }

        public void ResetEffectClock()
        {
            _effectSeconds = 0.0;
            _lastEffectTick = Environment.TickCount;
            _lastEffectInvalidate = 0;
        }

        private void DisposeBackdropStatic()
        {
            if (_backdropStatic != null)
            {
                try { _backdropStatic.Dispose(); } catch { }
                _backdropStatic = null;
            }
            if (_backdropScratch != null)
            {
                try { _backdropScratch.Dispose(); } catch { }
                _backdropScratch = null;
            }
            _backdropOwner = null;
            _backdropWidth = 0;
            _backdropHeight = 0;
            _backdropDpi = 0f;
        }

        public void ShowOverlay(Rectangle monitorBounds, float dpiScale, string folderName, float centerX, float centerY)
        {
            _monitorBounds = monitorBounds;
            _dpi = dpiScale <= 0f ? 1f : dpiScale;
            _folderName = folderName ?? "";
            _centerX = centerX;
            _centerY = centerY;
            _state = OverlayState.Loading;
            _catalog = null;
            _page = null;
            _layout = null;
            _pageIndex = 0;
            _hoverIndex = -1; ResetHoverFields();
            _animating = false;
            _animT = 1f;
            _spaceMode = false;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _effectOriginX = centerX;
            _effectOriginY = centerY;
            ReloadBackdropSettings();
            _fadeOut = false;
            _fadeOutFrom = 0f;
            _fadeOutStartTick = 0;
            _veilStartTick = Environment.TickCount;
            ResetEffectClock();
            _windowAlpha = 0f;

            ApplyMonitor(monitorBounds);
            RequestRender();
        }

        /// <summary>Shows the wheel space opened by a long press on blank desktop.</summary>
        public void ShowSpaceOverlay(Rectangle monitorBounds, float dpiScale, float centerX, float centerY)
        {
            _monitorBounds = monitorBounds;
            _dpi = dpiScale <= 0f ? 1f : dpiScale;
            _folderName = "转盘空间";
            _centerX = centerX;
            _centerY = centerY;
            _state = OverlayState.Loading;
            _catalog = null;
            _page = null;
            _layout = null;
            _pageIndex = 0;
            _hoverIndex = -1; ResetHoverFields();
            _spaceMode = true;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _effectOriginX = centerX;
            _effectOriginY = centerY;
            ReloadBackdropSettings();
            _animating = false;
            _animT = 1f;
            _fadeOut = false;
            _fadeOutFrom = 0f;
            _fadeOutStartTick = 0;
            _veilStartTick = Environment.TickCount;
            ResetEffectClock();
            _windowAlpha = 0f;

            ApplyMonitor(monitorBounds);
            RequestRender();
        }

        /// <summary>Sets the loaded content of the wheel space (pins + open windows).</summary>
        public void SetSpacePage(LoadedPage page, int pinCount, int windowCount, int pageIndex, bool animate)
        {
            SetSpacePage(page, pinCount, windowCount, 0, pageIndex, animate);
        }

        /// <summary>Sets the loaded content of the wheel space including resident plugin slots.</summary>
        public void SetSpacePage(LoadedPage page, int pinCount, int windowCount, int residentCount, int pageIndex, bool animate)
        {
            _catalog = null;
            _page = page;
            _spaceMode = true;
            _spacePinCount = pinCount;
            _spaceWindowCount = windowCount;
            _spaceResidentCount = residentCount;
            _pageIndex = 0;
            _hoverIndex = -1; ResetHoverFields();
            ApplySpaceLayout(page, pinCount, windowCount, residentCount, pageIndex);
            _animStartTick = Environment.TickCount;
            _animating = animate && _state == OverlayState.Ready && _layout != null && _layout.Items.Count > 0;
            _animT = _animating ? 0f : 1f;
            RequestRender();
        }

        /// <summary>Switches the wheel space page (only the second ring, the open windows, changes).</summary>
        public void SetSpacePageIndex(int pageIndex)
        {
            if (!_spaceMode || _page == null) return;
            _hoverIndex = -1; ResetHoverFields();
            ApplySpaceLayout(_page, _spacePinCount, _spaceWindowCount, _spaceResidentCount, pageIndex);
            _animating = false;
            _animT = 1f;
            RequestRender();
        }

        private void ApplySpaceLayout(LoadedPage page, int pinCount, int windowCount, int residentCount, int pageIndex)
        {
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, _monitorBounds.Width), Math.Max(1, _monitorBounds.Height));
            _layout = WheelLayout.BuildSpace(bounds, _dpi, _centerX, _centerY, pinCount, windowCount, pageIndex, residentCount);
            _spacePageIndex = _layout.PageIndex;
            _state = (pinCount + windowCount + residentCount) == 0 ? OverlayState.Empty : OverlayState.Ready;
        }

        /// <summary>Restores the wheel space after a child folder level was popped.</summary>
        public void RestoreSpaceLevel(Rectangle monitorBounds, float dpiScale, float centerX, float centerY, LoadedPage page, int pinCount, int windowCount, int pageIndex)
        {
            RestoreSpaceLevel(monitorBounds, dpiScale, centerX, centerY, page, pinCount, windowCount, 0, pageIndex);
        }

        public void RestoreSpaceLevel(Rectangle monitorBounds, float dpiScale, float centerX, float centerY, LoadedPage page, int pinCount, int windowCount, int residentCount, int pageIndex)
        {
            _monitorBounds = monitorBounds;
            _dpi = dpiScale <= 0f ? 1f : dpiScale;
            _folderName = "转盘空间";
            _centerX = centerX;
            _centerY = centerY;
            _catalog = null;
            _page = page;
            _layout = null;
            _pageIndex = 0;
            _hoverIndex = -1; ResetHoverFields();
            _spaceMode = true;
            _spacePinCount = pinCount;
            _spaceWindowCount = windowCount;
            _spaceResidentCount = residentCount;
            ApplySpaceLayout(page, pinCount, windowCount, residentCount, pageIndex);
            // Returning from an expansion (or a child folder) folds the parent level back
            // in with the same radial reveal as the forward gesture instead of popping it in.
            _animStartTick = Environment.TickCount;
            _animating = _layout != null && _layout.Items.Count > 0;
            _animT = _animating ? 0f : 1f;
            _veilStartTick = 0;
            _windowAlpha = 1f;
            ApplyMonitor(monitorBounds);
            RequestRender();
        }

        /// <summary>
        /// Switches the visible wheel to a child folder that was opened at the cursor position.
        /// The overlay stays visible; the parent level is simply no longer painted (the gray veil
        /// covers it). The new level starts in the loading state and reveals its items on load.
        /// </summary>
        public void ShowChildLevel(Rectangle monitorBounds, float dpiScale, string folderName, float centerX, float centerY)
        {
            _monitorBounds = monitorBounds;
            _dpi = dpiScale <= 0f ? 1f : dpiScale;
            _folderName = folderName ?? "";
            _centerX = centerX;
            _centerY = centerY;
            _state = OverlayState.Loading;
            _catalog = null;
            _page = null;
            _layout = null;
            _pageIndex = 0;
            _hoverIndex = -1; ResetHoverFields();
            _animating = false;
            _animT = 1f;
            _veilStartTick = 0;
            _spaceMode = false;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _windowAlpha = 1f;

            ApplyMonitor(monitorBounds);
            RequestRender();
        }

        /// <summary>
        /// Restores a parent level after the blank-area dwell popped a child. No reveal animation:
        /// the parent page appears immediately at its original center.
        /// </summary>
        public void RestoreLevel(Rectangle monitorBounds, float dpiScale, string folderName, float centerX, float centerY, FolderCatalog catalog, LoadedPage page, int pageIndex)
        {
            _monitorBounds = monitorBounds;
            _dpi = dpiScale <= 0f ? 1f : dpiScale;
            _folderName = folderName ?? "";
            _centerX = centerX;
            _centerY = centerY;
            _catalog = catalog;
            _page = page;
            _pageIndex = pageIndex;
            _hoverIndex = -1; ResetHoverFields();
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, monitorBounds.Width), Math.Max(1, monitorBounds.Height));
            int itemCount = page == null ? 0 : page.Items.Count;
            _layout = WheelLayout.Build(bounds, _dpi, _centerX, _centerY, itemCount, pageIndex, catalog == null ? 0 : catalog.PageCount, catalog == null ? 0 : catalog.TotalCount);
            if (catalog != null && catalog.TotalCount == 0) _state = OverlayState.Empty;
            else _state = OverlayState.Ready;
            // Smooth reverse transition: the restored parent level plays the reveal too.
            _animStartTick = Environment.TickCount;
            _animating = page != null && _layout != null && _layout.Items.Count > 0;
            _animT = _animating ? 0f : 1f;
            _veilStartTick = 0;
            _spaceMode = false;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _windowAlpha = 1f;

            ApplyMonitor(monitorBounds);
            RequestRender();
        }

        private void ApplyMonitor(Rectangle monitorBounds)
        {
            Prepare();
            Bounds = monitorBounds;
            if (SuppressWindow)
            {
                _lastTopMostTick = Environment.TickCount;
                return;
            }
            // Prime the layered surface before the window becomes visible: showing a
            // WS_EX_LAYERED window without UpdateLayeredWindow can flash an opaque frame.
            try { RenderLayered(ClientSize.Width, ClientSize.Height); }
            catch (Exception ex) { AppLog.Error("Prime layered surface failed", ex); }
            if (!Visible) Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, monitorBounds.Left, monitorBounds.Top, monitorBounds.Width, monitorBounds.Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            _lastTopMostTick = Environment.TickCount;
            StartTopMostGuard();
        }

        /// <summary>
        /// The wheel is a non-activating layered window. Some always-on-top applications re-assert
        /// their z-order more often than our regular refresh, so also listen for desktop z-order
        /// changes while the wheel is visible and immediately restore our topmost position.
        /// </summary>
        private void StartTopMostGuard()
        {
            if (_topMostGuardRunning || SuppressWindow) return;
            _topMostGuardRunning = true;
            if (_topMostWinEventProc == null)
                _topMostWinEventProc = new Native.WinEventDelegate(OnTopMostWindowChanged);
            const uint flags = Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS;
            _topMostForegroundHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _topMostWinEventProc, 0, 0, flags);
            _topMostReorderHook = Native.SetWinEventHook(Native.EVENT_OBJECT_REORDER, Native.EVENT_OBJECT_REORDER,
                IntPtr.Zero, _topMostWinEventProc, 0, 0, flags);
        }

        private void StopTopMostGuard()
        {
            _topMostGuardRunning = false;
            if (_topMostForegroundHook != IntPtr.Zero)
            {
                try { Native.UnhookWinEvent(_topMostForegroundHook); } catch { }
                _topMostForegroundHook = IntPtr.Zero;
            }
            if (_topMostReorderHook != IntPtr.Zero)
            {
                try { Native.UnhookWinEvent(_topMostReorderHook); } catch { }
                _topMostReorderHook = IntPtr.Zero;
            }
        }

        private void OnTopMostWindowChanged(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint eventTime)
        {
            // WinEvent hooks are delivered on the thread that registered them (the wheel UI thread).
            // Do not call SetWindowPos from inside the native WinEvent callback: queue a private
            // window message instead so the raise runs from our normal message dispatch.
            if (!_topMostGuardRunning || _raisingTopMost || IsDisposed || !IsHandleCreated || !Visible) return;
            if (System.Threading.Interlocked.Exchange(ref _topMostWakePending, 1) == 0)
            {
                try { Native.PostMessage(Handle, Native.WM_APP_TOPMOST_GUARD, IntPtr.Zero, IntPtr.Zero); }
                catch { System.Threading.Interlocked.Exchange(ref _topMostWakePending, 0); }
            }
        }

        private void RaiseTopMost(int nowTick)
        {
            if (!Visible || IsDisposed || !IsHandleCreated || _raisingTopMost) return;
            _raisingTopMost = true;
            try
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
                _lastTopMostTick = nowTick;
            }
            catch { }
            finally { _raisingTopMost = false; }
        }

        public void HideOverlay()
        {
            if (_fadeOut) return;
            if (Visible && _windowAlpha > 0.01f)
            {
                // Fade out: keep the current picture on screen and let AdvanceAnimation
                // gradually lower the window opacity, so the veil brightens into the desktop.
                _fadeOut = true;
                _fadeOutFrom = _windowAlpha;
                _fadeOutStartTick = Environment.TickCount;
                _hoverAnimStartTick = 0;
                return;
            }
            HideOverlayNow();
        }

        private void HideOverlayNow()
        {
            StopTopMostGuard();
            _fadeOut = false;
            _fadeOutFrom = 0f;
            _fadeOutStartTick = 0;
            if (Visible) Hide();
            _state = OverlayState.Hidden;
            _catalog = null;
            _page = null;
            _layout = null;
            _folderName = "";
            _hoverIndex = -1; ResetHoverFields();
            _animating = false;
            _animT = 1f;
            _veilStartTick = 0;
            _spaceMode = false;
            _spacePinCount = 0;
            _spaceWindowCount = 0;
            _spaceResidentCount = 0;
            _effectSeconds = 0.0;
            DisposeBackdropStatic();
            bool releasedSurface = _layerBitmap != null || _layerDib != IntPtr.Zero || _layerBits != IntPtr.Zero || _blurRing != null;
            DisposeLayerSurface();
            // The cached surface used to survive until the next open (or process exit).
            // Once the overlay is hidden, return those large managed buffers immediately.
            if (releasedSurface)
            {
                GC.Collect(2, GCCollectionMode.Forced, true);
            }
        }

        public void SetPageData(FolderCatalog catalog, LoadedPage page, int pageIndex)
        {
            SetPageData(catalog, page, pageIndex, true);
        }

        public void SetPageData(FolderCatalog catalog, LoadedPage page, int pageIndex, bool animate)
        {
            _catalog = catalog;
            _page = page;
            _pageIndex = pageIndex;
            _hoverIndex = -1; ResetHoverFields();
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, _monitorBounds.Width), Math.Max(1, _monitorBounds.Height));
            int itemCount = page == null ? 0 : page.Items.Count;
            _layout = WheelLayout.Build(bounds, _dpi, _centerX, _centerY, itemCount, pageIndex, catalog == null ? 0 : catalog.PageCount, catalog == null ? 0 : catalog.TotalCount);
            if (catalog != null && catalog.TotalCount == 0) _state = OverlayState.Empty;
            else _state = OverlayState.Ready;
            _animStartTick = Environment.TickCount;
            _animating = animate && _state == OverlayState.Ready && _layout != null && _layout.Items.Count > 0;
            _animT = _animating ? 0f : 1f;
            RequestRender();
        }

        public void SetPageLoading(FolderCatalog catalog, int pageIndex)
        {
            _catalog = catalog;
            _page = null;
            _layout = null;
            _pageIndex = pageIndex;
            _hoverIndex = -1; ResetHoverFields();
            _animating = false;
            _animT = 1f;
            _state = OverlayState.PageLoading;
            RequestRender();
        }

        public void SetError(string folderName)
        {
            if (!string.IsNullOrEmpty(folderName)) _folderName = folderName;
            _catalog = null;
            _page = null;
            _layout = null;
            _hoverIndex = -1; ResetHoverFields();
            _animating = false;
            _animT = 1f;
            _state = OverlayState.Error;
            RequestRender();
        }

        private const int HoverFadeMs = 170;

        /// <summary>When true the overlay never actually shows a window (used by automated tests).</summary>
        public static bool SuppressWindow;

        /// <summary>Clears the animated hover state (current + fading-out item).</summary>
        private void ResetHoverFields()
        {
            _hoverProgress = 0f;
            _hoverOutIndex = -1;
            _hoverOutProgress = 0f;
            _hoverOutStart = 0f;
            _hoverAnimStartTick = 0;
            _closeHot = false;
        }

        /// <summary>Highlights the small "x" badge of the hovered window or quick-pinned icon.</summary>
        public void SetCloseHot(bool hot)
        {
            if (hot == _closeHot) return;
            _closeHot = hot;
            RequestRender();
        }

        /// <summary>True when the monitor-local point is inside the top-left badge of the hovered
        /// window (close) or quick-pinned item (remove from the outer ring).</summary>
        public bool IsCloseButtonAt(float monitorX, float monitorY)
        {
            if (_layout == null || _page == null) return false;
            if (_hoverIndex < 0 || _hoverIndex >= _layout.Items.Count) return false;
            PlacedItem p = _layout.Items[_hoverIndex];
            if (p.ItemIndex < 0 || p.ItemIndex >= _page.Items.Count) return false;
            WheelItem item = _page.Items[p.ItemIndex];
            if (item.SpaceKind != WheelItem.KindSpaceWindow && !item.QuickPinned) return false;
            RectangleF br = WheelLayout.GetCloseBadgeRect(p.X, p.Y, _layout.IconPx, _layout.DpiScale);
            float cx = br.X + br.Width * 0.5f;
            float cy = br.Y + br.Height * 0.5f;
            float dx = monitorX - cx;
            float dy = monitorY - cy;
            float rr = br.Width * 0.5f + 4f * _layout.DpiScale;
            return dx * dx + dy * dy <= rr * rr;
        }

        public void SetHover(int index)
        {
            if (index == _hoverIndex) return;
            if (_hoverIndex >= 0 && _hoverProgress > 0.001f)
            {
                // Keep the previous item briefly while it fades out.
                _hoverOutIndex = _hoverIndex;
                _hoverOutProgress = _hoverProgress;
                _hoverOutStart = _hoverProgress;
            }
            else if (index >= 0)
            {
                _hoverOutIndex = -1;
                _hoverOutProgress = 0f;
                _hoverOutStart = 0f;
            }
            _hoverIndex = index;
            _hoverProgress = 0f;
            _hoverAnimStartTick = Environment.TickCount;
            RequestRender();
        }

        private static float EaseOutCubic(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = 1f - t;
            return 1f - u * u * u;
        }

        /// <summary>
        /// Drives the two short opening animations: the veil fades in, then the items burst out of
        /// the folder icon at the wheel centre and settle on their ring slots (ease-out), and the
        /// closing fade that turns the veil transparent again when the wheel ends.
        /// </summary>
        public void AdvanceAnimation(int nowTick)
        {
            if (Visible && unchecked(nowTick - _lastTopMostTick) >= TopMostRefreshMs)
                RaiseTopMost(nowTick);
            if (_fadeOut)
            {
                float ft = (float)unchecked(nowTick - _fadeOutStartTick) / Math.Max(1, _veilFadeOutMs);
                if (ft < 0f) ft = 0f;
                if (ft >= 1f)
                {
                    HideOverlayNow();
                    return;
                }
                float fo = _fadeOutFrom * (1f - EaseOutCubic(ft));
                if (fo < 0.01f) fo = 0.01f;
                _windowAlpha = fo;
                PresentLayer();
                return;
            }
            if (_veilStartTick != 0)
            {
                float vt = (float)unchecked(nowTick - _veilStartTick) / Math.Max(1, _veilFadeMs);
                if (vt >= 1f)
                {
                    _windowAlpha = 1f;
                    _veilStartTick = 0;
                }
                else
                {
                    if (vt < 0f) vt = 0f;
                    float o = _targetOpacity * EaseOutCubic(vt);
                    if (o < 0.01f) o = 0.01f;
                    _windowAlpha = o;
                    PresentLayer();
                }
            }
            if (_animating)
            {
                float t = (float)unchecked(nowTick - _animStartTick) / RevealDurationMs;
                if (t < 0f) t = 0f;
                _animT = t >= 1f ? 1f : t;
                if (_animT >= 1f) _animating = false;
                RequestRender();
            }
            if (_effect != null && _effect.Animated && Visible)
            {
                int dt = _lastEffectTick == 0 ? 0 : unchecked(nowTick - _lastEffectTick);
                if (dt < 0) dt = 0;
                if (dt > 120) dt = 120;
                _lastEffectTick = nowTick;
                _effectSeconds += dt / 1000.0;
                if (unchecked(nowTick - _lastEffectInvalidate) >= 33)
                {
                    _lastEffectInvalidate = nowTick;
                    RequestRender();
                }
            }
            else
            {
                _lastEffectTick = nowTick;
            }
            bool hoverAnimating = false;
            if (_hoverAnimStartTick != 0)
            {
                float ht = (float)unchecked(nowTick - _hoverAnimStartTick) / HoverFadeMs;
                if (ht < 0f) ht = 0f;
                if (ht > 1f) ht = 1f;
                float eased = EaseOutCubic(ht);
                if (_hoverIndex >= 0)
                {
                    _hoverProgress = eased;
                    if (ht < 1f) hoverAnimating = true;
                }
                if (_hoverOutIndex >= 0)
                {
                    _hoverOutProgress = _hoverOutStart * (1f - eased);
                    if (ht >= 1f)
                    {
                        _hoverOutIndex = -1;
                        _hoverOutProgress = 0f;
                        _hoverOutStart = 0f;
                    }
                    else
                    {
                        hoverAnimating = true;
                    }
                }
                if (ht >= 1f)
                {
                    _hoverAnimStartTick = 0;
                }
            }
            if (hoverAnimating) RequestRender();
        }

        private float RingProgress(int ring, float t)
        {
            if (t >= 1f) return 1f;
            float delay = ring * RingDelayStep;
            return EaseOutCubic((t - delay) / (1f - delay));
        }

        /// <summary>
        /// Requests an overlay repaint. The real window is a per-pixel layered window driven by
        /// UpdateLayeredWindow; Windows doesn't turn its Invalidate() calls into WM_PAINT, so
        /// render the layered frame directly. Hidden harnesses keep using normal painting.
        /// </summary>
        internal void RequestRender()
        {
            if (Visible && IsHandleCreated && !SuppressWindow)
            {
                RenderLayered(ClientSize.Width, ClientSize.Height);
                return;
            }
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Painted entirely in OnPaint.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            // The real overlay is composed on a per-pixel layered DIB. The test and
            // documentation harnesses call OnPaint on a hidden form with their own
            // Graphics, so that path keeps rendering straight into the supplied surface.
            if (Visible && IsHandleCreated && !SuppressWindow)
            {
                RenderLayered(w, h);
                return;
            }
            RenderSurface(g, w, h, true);
        }

        private static void PrepareSurface(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        private void RenderSurface(Graphics g, int w, int h, bool allowFastBackdrop)
        {
            PrepareSurface(g);
            // Backdrop ("灰幕") effect: cached static layer plus an optional animated layer.
            DrawBackdrop(g, w, h, allowFastBackdrop, false);
            DrawForeground(g, w, h);
        }

        private void DrawForeground(Graphics g, int w, int h)
        {
            float cx = _layout != null ? _layout.CenterX : _centerX;
            float cy = _layout != null ? _layout.CenterY : _centerY;

            if (_state == OverlayState.Ready && _layout != null && _page != null)
            {
                DrawWheel(g, cx, cy);
            }
            else
            {
                DrawCenterState(g, cx, cy);
            }
            DrawTitle(g, w);
            DrawHint(g, w, h);
        }

        private void DisposeLayerSurface()
        {
            if (_layerBitmap != null)
            {
                try { _layerBitmap.Dispose(); } catch { }
                _layerBitmap = null;
            }
            if (_layerMemDc != IntPtr.Zero)
            {
                try
                {
                    if (_layerOldBitmap != IntPtr.Zero) Native.SelectObject(_layerMemDc, _layerOldBitmap);
                    if (_layerDib != IntPtr.Zero) Native.DeleteObject(_layerDib);
                    Native.DeleteDC(_layerMemDc);
                }
                catch { }
            }
            _layerDib = IntPtr.Zero;
            _layerMemDc = IntPtr.Zero;
            _layerOldBitmap = IntPtr.Zero;
            _layerBits = IntPtr.Zero;
            _layerW = 0;
            _layerH = 0;
            _rowInput = null;
            _rowPixels = null;
            _blurRing = null;
            _blurSumB = null;
            _blurSumG = null;
            _blurSumR = null;
            _blurDiv = null;
            _blurDivWindow = 0;
            _brightnessLut = null;
            _brightnessLutValue = 0f;
        }

        private void EnsureLayerSurface(int w, int h)
        {
            if (w <= 0 || h <= 0) return;
            if (_layerBitmap != null && _layerW == w && _layerH == h) return;
            DisposeLayerSurface();
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            try
            {
                _layerMemDc = Native.CreateCompatibleDC(screen);
                Native.BITMAPINFOHEADER bmi = new Native.BITMAPINFOHEADER();
                bmi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                bmi.biWidth = w;
                bmi.biHeight = -h; // top-down DIB, so the managed wrapper can share the bits
                bmi.biPlanes = 1;
                bmi.biBitCount = 32;
                bmi.biCompression = 0;
                IntPtr bits;
                _layerDib = Native.CreateDIBSection(screen, ref bmi, 0, out bits, IntPtr.Zero, 0);
                if (_layerDib == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed");
                _layerBits = bits;
                _layerOldBitmap = Native.SelectObject(_layerMemDc, _layerDib);
                _layerBitmap = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
                _layerW = w;
                _layerH = h;
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        }

        private int VeilAlphaByte()
        {
            return (int)Math.Round(Math.Max(0f, Math.Min(1f, _targetOpacity)) * 255f);
        }

        private void EnsureBlurWorkspace(int w, int radius)
        {
            int stride = w * 4;
            if (_rowInput == null || _rowInput.Length != stride || _rowPixels == null || _rowPixels.Length != stride)
            {
                _rowInput = new byte[stride];
                _rowPixels = new byte[stride];
            }
            if (_blurSumB == null || _blurSumB.Length != w)
            {
                _blurSumB = new int[w];
                _blurSumG = new int[w];
                _blurSumR = new int[w];
            }
            int ringLength = (radius + 1) * stride;
            if (_blurRing == null || _blurRing.Length < ringLength) _blurRing = new byte[ringLength];
        }

        private void CopyLayerRowTo(int rowOffset, byte[] destination, int destinationOffset)
        {
            Marshal.Copy(new IntPtr(_layerBits.ToInt64() + rowOffset), destination, destinationOffset, _rowPixels.Length);
        }

        private void CopyRowToLayer(byte[] source, int rowOffset)
        {
            Marshal.Copy(source, 0, new IntPtr(_layerBits.ToInt64() + rowOffset), source.Length);
        }

        /// <summary>Makes the veil translucent at the pixel level before the opaque controls are drawn.</summary>
        private void ApplyVeilAlpha()
        {
            if (_layerBitmap == null || _layerBits == IntPtr.Zero) return;
            int a = VeilAlphaByte();
            if (a >= 255) return;
            int w = _layerW;
            int h = _layerH;
            EnsureBlurWorkspace(w, 1);
            int stride = w * 4;
            byte[] input = _rowInput;
            byte[] output = _rowPixels;
            byte alpha = (byte)a;
            for (int y = 0; y < h; y++)
            {
                int rowOffset = y * stride;
                CopyLayerRowTo(rowOffset, input, 0);
                for (int i = 0; i < stride; i += 4)
                {
                    output[i] = (byte)((input[i] * a + 127) / 255);
                    output[i + 1] = (byte)((input[i + 1] * a + 127) / 255);
                    output[i + 2] = (byte)((input[i + 2] * a + 127) / 255);
                    output[i + 3] = alpha;
                }
                CopyRowToLayer(output, rowOffset);
            }
        }

        /// <summary>Kept for the existing opacity/blur tests: boxes the image and leaves the alpha opaque.</summary>
        private void ApplyBackdropBlur(int w, int h)
        {
            ApplyBackdropBlurCore(w, h, false);
        }

        /// <summary>
        /// Applies backdrop brightness directly to the layered DIB. This replaces the extra
        /// full-screen bitmap and two colour-matrix blits the animated backdrop used to need.
        /// </summary>
        private void ApplyBackdropBrightness(int w, int h)
        {
            if (_layerBitmap == null || _layerBits == IntPtr.Zero || w <= 0 || h <= 0) return;
            float factor = Math.Max(0f, Math.Min(2f, _backdropBrightness));
            if (Math.Abs(factor - 1f) < 0.005f) return;
            if (_brightnessLut == null || Math.Abs(_brightnessLutValue - factor) > 0.0001f)
            {
                byte[] table = new byte[256];
                for (int v = 0; v < 256; v++)
                {
                    int scaled = (int)Math.Round(v * factor);
                    if (scaled < 0) scaled = 0;
                    if (scaled > 255) scaled = 255;
                    table[v] = (byte)scaled;
                }
                _brightnessLut = table;
                _brightnessLutValue = factor;
            }
            EnsureBlurWorkspace(w, 1);
            int stride = w * 4;
            byte[] input = _rowInput;
            byte[] output = _rowPixels;
            byte[] lut = _brightnessLut;
            for (int y = 0; y < h; y++)
            {
                int rowOffset = y * stride;
                CopyLayerRowTo(rowOffset, input, 0);
                for (int i = 0; i < stride; i += 4)
                {
                    output[i] = lut[input[i]];
                    output[i + 1] = lut[input[i + 1]];
                    output[i + 2] = lut[input[i + 2]];
                    output[i + 3] = 255;
                }
                CopyRowToLayer(output, rowOffset);
            }
        }

        private void ApplyBackdropFinish(int w, int h)
        {
            if (!ApplyBackdropBlurCore(w, h, true)) ApplyVeilAlpha();
        }

        /// <summary>
        /// Row-major separable box blur directly over the layered DIB. Every row is scanned in
        /// memory order (the old vertical pass walked columns and thrashed the cache), while
        /// only a few rows of scratch are retained instead of multiple full-frame copies.
        /// When applyVeil is true the opacity multiply is folded into the same pass.
        /// </summary>
        private bool ApplyBackdropBlurCore(int w, int h, bool applyVeil)
        {
            if (_backdropBlur <= 0 || _layerBitmap == null || _layerBits == IntPtr.Zero || w <= 0 || h <= 0) return false;
            int radius = (int)Math.Round(_backdropBlur * _dpi);
            if (radius <= 0) return false;
            if (radius > 64) radius = 64;
            EnsureBlurWorkspace(w, radius);
            int stride = w * 4;
            int window = radius * 2 + 1;
            int half = radius;
            byte[] input = _rowInput;
            byte[] output = _rowPixels;
            if (_blurDiv == null || _blurDivWindow != window)
            {
                // Sizes are at most 129 * 255. A tiny lookup removes six integer divisions
                // per pixel from the two passes and gives exactly the same rounded averages.
                ushort[] table = new ushort[window * 255 + 1];
                for (int n = 0; n < table.Length; n++) table[n] = (ushort)((n + half) / window);
                _blurDiv = table;
                _blurDivWindow = window;
            }
            ushort[] div = _blurDiv;

            // Horizontal pass, in place row by row (input and output are separate tiny rows).
            for (int y = 0; y < h; y++)
            {
                int rowOffset = y * stride;
                CopyLayerRowTo(rowOffset, input, 0);
                int b = 0, g = 0, r = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int xx = k < 0 ? 0 : (k >= w ? w - 1 : k);
                    int o = xx * 4;
                    b += input[o]; g += input[o + 1]; r += input[o + 2];
                }
                for (int x = 0; x < w; x++)
                {
                    int o = x * 4;
                    output[o] = (byte)div[b];
                    output[o + 1] = (byte)div[g];
                    output[o + 2] = (byte)div[r];
                    output[o + 3] = 255;
                    int xout = x - radius;
                    if (xout < 0) xout = 0;
                    int xin = x + radius + 1;
                    if (xin >= w) xin = w - 1;
                    int oo = xout * 4;
                    int oi = xin * 4;
                    b += input[oi] - input[oo];
                    g += input[oi + 1] - input[oo + 1];
                    r += input[oi + 2] - input[oo + 2];
                }
                CopyRowToLayer(output, rowOffset);
            }

            // Vertical pass over the horizontally blurred DIB. The ring stores original rows
            // so a sliding sum can subtract the row that just left without another full frame.
            int[] sumB = _blurSumB;
            int[] sumG = _blurSumG;
            int[] sumR = _blurSumR;
            Array.Clear(sumB, 0, w);
            Array.Clear(sumG, 0, w);
            Array.Clear(sumR, 0, w);
            for (int k = -radius; k <= radius; k++)
            {
                int yy = k < 0 ? 0 : (k >= h ? h - 1 : k);
                CopyLayerRowTo(yy * stride, input, 0);
                for (int x = 0, o = 0; x < w; x++, o += 4)
                {
                    sumB[x] += input[o];
                    sumG[x] += input[o + 1];
                    sumR[x] += input[o + 2];
                }
            }
            int alpha = applyVeil ? VeilAlphaByte() : 255;
            bool fade = alpha < 255;
            byte alphaByte = (byte)alpha;
            byte[] ring = _blurRing;
            int slots = radius + 1;
            for (int y = 0; y < h; y++)
            {
                int rowOffset = y * stride;
                int slotOffset = (y % slots) * stride;
                CopyLayerRowTo(rowOffset, ring, slotOffset);
                for (int x = 0, o = 0; x < w; x++, o += 4)
                {
                    int bb = div[sumB[x]];
                    int gg = div[sumG[x]];
                    int rr = div[sumR[x]];
                    if (fade)
                    {
                        bb = (bb * alpha + 127) / 255;
                        gg = (gg * alpha + 127) / 255;
                        rr = (rr * alpha + 127) / 255;
                    }
                    output[o] = (byte)bb;
                    output[o + 1] = (byte)gg;
                    output[o + 2] = (byte)rr;
                    output[o + 3] = alphaByte;
                }
                CopyRowToLayer(output, rowOffset);
                if (y == h - 1) break;
                int outY = y - radius;
                if (outY < 0) outY = 0;
                int inY = y + radius + 1;
                if (inY >= h) inY = h - 1;
                CopyLayerRowTo(inY * stride, input, 0);
                int outOffset = (outY % slots) * stride;
                for (int x = 0, o = 0; x < w; x++, o += 4)
                {
                    sumB[x] += input[o] - ring[outOffset + o];
                    sumG[x] += input[o + 1] - ring[outOffset + o + 1];
                    sumR[x] += input[o + 2] - ring[outOffset + o + 2];
                }
            }
            return true;
        }

        private void RenderLayered(int w, int h)
        {
            if (w <= 0 || h <= 0 || !IsHandleCreated || SuppressWindow) return;
            try
            {
                EnsureLayerSurface(w, h);
                // Pass 1: the whole backdrop (static or animated) is composed opaque.
                using (Graphics g = Graphics.FromImage(_layerBitmap))
                {
                    PrepareSurface(g);
                    DrawBackdrop(g, w, h, false, true);
                }
                // Pass 2: soften the backdrop and make only it translucent in one row-major pass.
                ApplyBackdropBrightness(w, h);
                ApplyBackdropFinish(w, h);
                // Pass 3: wheel, icons, titles and hints keep their own full opacity.
                using (Graphics g = Graphics.FromImage(_layerBitmap))
                {
                    PrepareSurface(g);
                    DrawForeground(g, w, h);
                }
                PresentLayer();
            }
            catch (Exception ex)
            {
                AppLog.Error("Render layered overlay failed", ex);
            }
        }

        private void PresentLayer()
        {
            if (!IsHandleCreated || SuppressWindow || _layerBitmap == null) return;
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            try
            {
                Native.POINT dst = new Native.POINT(Bounds.Left, Bounds.Top);
                Native.POINT src = new Native.POINT(0, 0);
                Native.SIZE size = new Native.SIZE();
                size.cx = _layerW;
                size.cy = _layerH;
                float wa = Math.Max(0f, Math.Min(1f, _windowAlpha));
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0; // AC_SRC_OVER
                blend.BlendFlags = 0;
                // SourceConstantAlpha fades the composed frame without touching the
                // per-pixel veil alpha (0 means "use the mask unchanged" to the API).
                blend.SourceConstantAlpha = (byte)Math.Max(1, (int)Math.Round(wa * 255f));
                blend.AlphaFormat = 1; // AC_SRC_ALPHA
                bool ok = Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, _layerMemDc, ref src, 0, ref blend, 2);
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    AppLog.Error("UpdateLayeredWindow failed (" + err + ")", null);
                }
            }
            catch (Exception ex) { AppLog.Error("Present layered overlay failed", ex); }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        }

        private void DrawWheel(Graphics g, float cx, float cy)
        {
            WheelLayout L = _layout;
            if (L == null || L.RingCount <= 0) return;
            float dpi = _dpi;
            bool animating = _animating && _animT < 1f;
            float t = animating ? _animT : 1f;

            // Thin guide circles ripple out from the folder icon together with their ring.
            using (Pen guide = new Pen(Color.FromArgb(30, 255, 255, 255), Math.Max(1f, dpi)))
            {
                for (int r = 0; r < L.RingCount; r++)
                {
                    float ringRadius = L.RingRadius(r);
                    if (ringRadius <= 0f) continue;
                    bool ringUsed = false;
                    for (int i = 0; i < L.Items.Count; i++)
                    {
                        if (L.Items[i].Ring == r) { ringUsed = true; break; }
                    }
                    if (!ringUsed) continue;
                    float s = animating ? RingProgress(r, t) : 1f;
                    if (s <= 0.001f) continue;
                    float radius = ringRadius * s;
                    g.DrawEllipse(guide, cx - radius, cy - radius, radius * 2f, radius * 2f);
                }
            }

            using (SolidBrush normalFill = new SolidBrush(Color.FromArgb(25, 255, 255, 255)))
            using (Pen normalPen = new Pen(Color.FromArgb(40, 255, 255, 255), 1.0f * dpi))
            {
                for (int i = 0; i < L.Items.Count; i++)
                {
                    PlacedItem p = L.Items[i];
                    WheelItem item = (p.ItemIndex >= 0 && p.ItemIndex < _page.Items.Count) ? _page.Items[p.ItemIndex] : null;
                    // Opening reveal: each ring slides radially out of the centre, inner ring first.
                    float s = animating ? RingProgress(p.Ring, t) : 1f;
                    float x = cx + (p.X - cx) * s;
                    float y = cy + (p.Y - cy) * s;
                    float shrink = animating ? (RevealStartScale + (1f - RevealStartScale) * s) : 1f;
                    float hp = 0f;
                    if (!animating)
                    {
                        if (i == _hoverIndex) hp = _hoverProgress;
                        else if (i == _hoverOutIndex) hp = _hoverOutProgress;
                        if (hp < 0f) hp = 0f;
                        if (hp > 1f) hp = 1f;
                    }
                    bool hover = hp > 0.001f;

                    if (hover)
                    {
                        // Smooth hover: tile radius, colours, icon scale and label colour all
                        // interpolate with hp (0 = idle item, 1 = fully highlighted).
                        float tileR = L.IconPx * (WheelLayout.TileRadiusFactor + (WheelLayout.HoverTileRadiusFactor - WheelLayout.TileRadiusFactor) * hp);
                        int fillA = (int)Math.Round(25 + (58 - 25) * hp);
                        int penA = (int)Math.Round(40 + (255 - 40) * hp);
                        int penR = (int)Math.Round(255 + (250 - 255) * hp);
                        int penG = (int)Math.Round(255 + (206 - 255) * hp);
                        int penB = (int)Math.Round(255 + (110 - 255) * hp);
                        float penW = (1.0f + 1.0f * hp) * dpi;
                        using (GraphicsPath hoverPath = WheelLayout.CreateTilePath(new RectangleF(x - tileR, y - tileR, tileR * 2f, tileR * 2f)))
                        {
                            using (SolidBrush hf = new SolidBrush(Color.FromArgb(fillA, 245, 196, 92)))
                                g.FillPath(hf, hoverPath);
                            using (Pen hpen = new Pen(Color.FromArgb(penA, penR, penG, penB), penW))
                                g.DrawPath(hpen, hoverPath);
                        }
                        float iconSize = L.IconPx * WheelLayout.IconTileScale * (1f + (WheelLayout.HoverIconScale - 1f) * hp);
                        if (item != null && item.Icon != null)
                        {
                            if (item != null && item.QuickUnopened)
                            {
                                using (ImageAttributes dim = new ImageAttributes())
                                {
                                    ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = 0.64f; dim.SetColorMatrix(cm);
                                    g.DrawImage(item.Icon, new Rectangle((int)Math.Round(x - iconSize * 0.5f), (int)Math.Round(y - iconSize * 0.5f), (int)Math.Round(iconSize), (int)Math.Round(iconSize)),
                                        0, 0, item.Icon.Width, item.Icon.Height, GraphicsUnit.Pixel, dim);
                                }
                            }
                            else g.DrawImage(item.Icon, new RectangleF(x - iconSize * 0.5f, y - iconSize * 0.5f, iconSize, iconSize));
                        }
                        else
                        {
                            DrawFallbackGlyph(g, item == null ? "?" : item.Name, new RectangleF(x - iconSize * 0.5f, y - iconSize * 0.5f, iconSize, iconSize));
                        }
                        WheelExpansionItem expItem = item != null && item.Entry != null ? item.Entry.ExpansionItem : null;
                        if (expItem != null && expItem.WheelAdjustable && expItem.ArcProgress >= 0f)
                        {
                            float pct = Math.Max(0f, Math.Min(1f, expItem.ArcProgress));
                            float arcR = tileR + 4.5f * dpi;
                            RectangleF arcRect = new RectangleF(x - arcR, y - arcR, arcR * 2f, arcR * 2f);
                            using (Pen track = new Pen(Color.FromArgb((int)(70 * hp), 255, 255, 255), 3.5f * dpi))
                                g.DrawEllipse(track, arcRect);
                            if (pct > 0.005f)
                            {
                                using (Pen arc = new Pen(Color.FromArgb((int)(255 * hp), 125, 211, 252), 4f * dpi))
                                {
                                    arc.StartCap = LineCap.Round;
                                    arc.EndCap = LineCap.Round;
                                    g.DrawArc(arc, arcRect, -90f, 360f * pct);
                                }
                            }
                        }
                        if (item != null && item.SpaceKind == WheelItem.KindSpaceComm)
                            DrawCommBadge(g, x, y, L, item, tileR, Math.Min(1f, hp * 1.25f));
                        Color lc = Color.FromArgb(
                            (int)Math.Round(238 + (255 - 238) * hp),
                            (int)Math.Round(246 + (255 - 246) * hp),
                            (int)Math.Round(248 + (216 - 248) * hp),
                            (int)Math.Round(253 + (128 - 253) * hp));
                        string hoverLabel = item == null ? "" : item.Name;
                        if (expItem != null && expItem.WheelAdjustable && expItem.ArcProgress >= 0f)
                            hoverLabel += " " + (!string.IsNullOrEmpty(expItem.ArcText)
                                ? expItem.ArcText
                                : (int)Math.Round(Math.Max(0f, Math.Min(1f, expItem.ArcProgress)) * 100f) + "%");
                        DrawItemLabelColored(g, hoverLabel, x, y, L.IconPx, lc, hp > 0.6f, expItem != null && expItem.AlwaysShowTitle);
                        if (i == _hoverIndex && item != null
                            && (item.SpaceKind == WheelItem.KindSpaceWindow || item.QuickPinned))
                        {
                            DrawCloseBadge(g, x, y, L, hp, _closeHot);
                        }
                        continue;
                    }

                    int spriteIdx = p.ItemIndex;
                    Bitmap sprite = (_page.Sprites != null && spriteIdx >= 0 && spriteIdx < _page.Sprites.Length) ? _page.Sprites[spriteIdx] : null;
                    if (sprite != null)
                    {
                        if (!animating)
                        {
                            int sx = (int)Math.Round(x - sprite.Width * 0.5f);
                            int sy = (int)Math.Round(y - WheelLayout.SpriteTileOffsetY(L.IconPx, dpi));
                            if (item != null && item.QuickUnopened)
                            {
                                using (ImageAttributes dim = new ImageAttributes())
                                {
                                    ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = 0.60f; dim.SetColorMatrix(cm);
                                    g.DrawImage(sprite, new Rectangle(sx, sy, sprite.Width, sprite.Height), 0, 0, sprite.Width, sprite.Height, GraphicsUnit.Pixel, dim);
                                }
                            }
                            else g.DrawImage(sprite, new Rectangle(sx, sy, sprite.Width, sprite.Height), 0, 0, sprite.Width, sprite.Height, GraphicsUnit.Pixel);
                            DrawCommBadge(g, x, y, L, item, WheelLayout.TileRadius(L.IconPx), 1f);
                        }
                        else
                        {
                            // Scale the finished sprite up from RevealStartScale while it flies out of the hub.
                            float sw = sprite.Width * shrink;
                            float sh = sprite.Height * shrink;
                            float sx = x - sw * 0.5f;
                            float sy = y - WheelLayout.SpriteTileOffsetY(L.IconPx, dpi) * shrink;
                            g.DrawImage(sprite, new RectangleF(sx, sy, sw, sh));
                        }
                        continue;
                    }

                    float tr = WheelLayout.TileRadius(L.IconPx) * shrink;
                    using (GraphicsPath normalPath = WheelLayout.CreateTilePath(new RectangleF(x - tr, y - tr, tr * 2f, tr * 2f)))
                    {
                        g.FillPath(normalFill, normalPath);
                        g.DrawPath(normalPen, normalPath);
                    }
                    if (item != null && item.Icon != null)
                    {
                        float iconSize = item.Icon.Width * shrink;
                        if (!animating)
                        {
                            int ix = (int)Math.Round(x - iconSize * 0.5f);
                            int iy = (int)Math.Round(y - iconSize * 0.5f);
                            g.DrawImage(item.Icon, new Rectangle(ix, iy, item.Icon.Width, item.Icon.Height), 0, 0, item.Icon.Width, item.Icon.Height, GraphicsUnit.Pixel);
                        }
                        else
                        {
                            g.DrawImage(item.Icon, new RectangleF(x - iconSize * 0.5f, y - iconSize * 0.5f, iconSize, iconSize));
                        }
                    }
                    else
                    {
                        float iconSize = L.IconPx * WheelLayout.IconTileScale * shrink;
                        DrawFallbackGlyph(g, item == null ? "?" : item.Name, new RectangleF(x - iconSize * 0.5f, y - iconSize * 0.5f, iconSize, iconSize));
                    }
                    if (!animating) DrawCommBadge(g, x, y, L, item, WheelLayout.TileRadius(L.IconPx), 1f);
                    if (!animating) DrawItemLabel(g, item == null ? "" : item.Name, x, y, L.IconPx, false, item != null && item.Entry.ExpansionItem != null && item.Entry.ExpansionItem.AlwaysShowTitle);
                }
            }

            // Hub: flat dark disc with the folder icon. Drawn last so items appear to emerge from it.
            // The wheel space deliberately has no hub icon.
            if (_spaceMode) return;
            float hub = L.HubRadius;
            if (hub > 4f)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(214, 22, 24, 29)))
                {
                    g.FillEllipse(hb, cx - hub, cy - hub, hub * 2f, hub * 2f);
                }
                using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1.2f * dpi))
                {
                    g.DrawEllipse(pen, cx - hub, cy - hub, hub * 2f, hub * 2f);
                }
                float folderSize = hub * 0.95f;
                if (_page != null && _page.FolderIcon != null)
                {
                    InterpolationMode savedMode = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_page.FolderIcon, new RectangleF(cx - folderSize * 0.5f, cy - folderSize * 0.5f, folderSize, folderSize));
                    g.InterpolationMode = savedMode;
                }
                else if (_spaceMode)
                {
                    DrawSpaceGlyph(g, cx, cy, hub * 0.90f, Color.FromArgb(225, 170, 215, 255));
                }
                else
                {
                    DrawFolderGlyph(g, cx, cy, hub * 0.85f, Color.FromArgb(220, 245, 190, 80));
                }
            }
        }

        private void DrawBackdrop(Graphics g, int w, int h, bool allowFastBackdrop, bool deferBrightness)
        {
            BackdropEffect fx = _effect;
            if (fx == null)
            {
                g.Clear(BackColor);
                return;
            }
            fx.SetOrigin(_effectOriginX, _effectOriginY);
            if (_backdropStatic == null || _backdropOwner != fx || _backdropWidth != w || _backdropHeight != h ||
                Math.Abs(_backdropDpi - _dpi) > 0.001f || _backdropOriginX != _effectOriginX || _backdropOriginY != _effectOriginY)
            {
                DisposeBackdropStatic();
                try
                {
                    Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    bmp.SetResolution(96f, 96f);
                    using (Graphics bg = Graphics.FromImage(bmp))
                    {
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.PixelOffsetMode = PixelOffsetMode.Half;
                        bg.CompositingQuality = CompositingQuality.HighSpeed;
                        bg.Clear(BackColor);
                        fx.PaintStatic(bg, new Rectangle(0, 0, w, h), _dpi);
                    }
                    _backdropStatic = bmp;
                    _backdropOwner = fx;
                    _backdropWidth = w;
                    _backdropHeight = h;
                    _backdropDpi = _dpi;
                    _backdropOriginX = _effectOriginX;
                    _backdropOriginY = _effectOriginY;
                }
                catch (Exception ex)
                {
                    AppLog.Error("Paint backdrop failed", ex);
                    _backdropStatic = null;
                }
            }
            if (deferBrightness)
            {
                // Production layered path: compose the untouched backdrop and animated
                // effect straight into the DIB. Brightness is applied afterwards in one
                // small row pass, avoiding a third full-screen bitmap and extra blits.
                try
                {
                    if (_backdropStatic != null)
                        g.DrawImage(_backdropStatic, new Rectangle(0, 0, w, h), 0, 0, _backdropStatic.Width, _backdropStatic.Height, GraphicsUnit.Pixel);
                    else g.Clear(BackColor);
                    if (fx.Animated && _effectSeconds > 0.0001)
                    {
                        GraphicsState saved = g.Save();
                        try
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            fx.PaintFrame(g, new Rectangle(0, 0, w, h), _dpi, _effectSeconds);
                        }
                        finally { g.Restore(saved); }
                    }
                }
                catch (Exception ex) { AppLog.Error("Paint backdrop frame failed", ex); }
                return;
            }
            bool naturalBrightness = Math.Abs(_backdropBrightness - 1f) < 0.005f;
            ColorMatrix brightnessMatrix = new ColorMatrix();
            brightnessMatrix.Matrix00 = _backdropBrightness;
            brightnessMatrix.Matrix11 = _backdropBrightness;
            brightnessMatrix.Matrix22 = _backdropBrightness;
            brightnessMatrix.Matrix33 = 1f;
            brightnessMatrix.Matrix44 = 1f;
            ImageAttributes brightnessAttributes = null;
            if (!naturalBrightness)
            {
                brightnessAttributes = new ImageAttributes();
                brightnessAttributes.SetColorMatrix(brightnessMatrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            }
            try
            {
                if (_backdropStatic != null)
                {
                    if (brightnessAttributes == null)
                        g.DrawImage(_backdropStatic, new Rectangle(0, 0, w, h), 0, 0, _backdropStatic.Width, _backdropStatic.Height, GraphicsUnit.Pixel);
                    else
                        g.DrawImage(_backdropStatic, new Rectangle(0, 0, w, h), 0, 0, _backdropStatic.Width, _backdropStatic.Height, GraphicsUnit.Pixel, brightnessAttributes);
                }
                else g.Clear(BackColor);
                if (fx.Animated && _effectSeconds > 0.0001)
                {
                    if (brightnessAttributes == null)
                    {
                        GraphicsState saved = g.Save();
                        try
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            fx.PaintFrame(g, new Rectangle(0, 0, w, h), _dpi, _effectSeconds);
                        }
                        finally { g.Restore(saved); }
                    }
                    else
                    {
                        if (_backdropScratch == null || _backdropScratch.Width != w || _backdropScratch.Height != h)
                        {
                            if (_backdropScratch != null) { try { _backdropScratch.Dispose(); } catch { } }
                            _backdropScratch = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                            _backdropScratch.SetResolution(96f, 96f);
                        }
                        using (Graphics sg = Graphics.FromImage(_backdropScratch))
                        {
                            sg.Clear(Color.Transparent);
                            sg.SmoothingMode = SmoothingMode.AntiAlias;
                            sg.PixelOffsetMode = PixelOffsetMode.Half;
                            sg.CompositingQuality = CompositingQuality.HighSpeed;
                            fx.PaintFrame(sg, new Rectangle(0, 0, w, h), _dpi, _effectSeconds);
                        }
                        g.DrawImage(_backdropScratch, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel, brightnessAttributes);
                    }
                }
            }
            catch (Exception ex) { AppLog.Error("Paint backdrop frame failed", ex); }
            finally { if (brightnessAttributes != null) brightnessAttributes.Dispose(); }
        }

        private void EnsureLabelFonts()
        {
            float fontPx = WheelLayout.LabelFontPx(_dpi);
            if (_labelFont == null || Math.Abs(_labelFontPx - fontPx) > 0.01f)
            {
                if (_labelFont != null) _labelFont.Dispose();
                _labelFont = new Font(_fontName, fontPx, FontStyle.Regular, GraphicsUnit.Pixel);
                _labelFontPx = fontPx;
            }
            float hoverPx = fontPx + 0.5f * _dpi;
            if (_labelHoverFont == null || Math.Abs(_labelHoverFontPx - hoverPx) > 0.01f)
            {
                if (_labelHoverFont != null) _labelHoverFont.Dispose();
                _labelHoverFont = new Font(_fontName, hoverPx, FontStyle.Bold, GraphicsUnit.Pixel);
                _labelHoverFontPx = hoverPx;
            }
        }

        /// <summary>Draws an item's name under its tile (used for the hovered item and as sprite fallback).</summary>
        private void DrawItemLabel(Graphics g, string name, float itemX, float itemY, int iconPx, bool hover, bool required)
        {
            if (!required && WheelLayout.LabelMode != 0 || string.IsNullOrEmpty(name)) return;
            EnsureLabelFonts();
            float dpi = _dpi;
            float tileR = WheelLayout.TileRadius(iconPx);
            float maxW = WheelLayout.LabelMaxWidth(iconPx, dpi);
            float labelH = WheelLayout.LabelHeight(dpi);
            float top = itemY + tileR + WheelLayout.LabelGap(dpi);
            Font font = hover ? _labelHoverFont : _labelFont;
            using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(255, 255, 216, 128) : Color.FromArgb(238, 246, 248, 253)))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                g.DrawString(name, font, b, new RectangleF(itemX - maxW * 0.5f, top, maxW, labelH), sf);
            }
        }

        private void DrawCloseBadge(Graphics g, float itemX, float itemY, WheelLayout L, float hp, bool hot)
        {
            if (hp <= 0.001f) return;
            RectangleF br = WheelLayout.GetCloseBadgeRect(itemX, itemY, L.IconPx, L.DpiScale);
            float scale = 0.72f + 0.28f * hp;
            float r = br.Width * 0.5f * scale;
            float cx = br.X + br.Width * 0.5f;
            float cy = br.Y + br.Height * 0.5f;
            int a = (int)Math.Round((hot ? 255 : 238) * Math.Min(1f, hp * 1.25f));
            if (a < 8) return;
            using (SolidBrush fill = new SolidBrush(hot ? Color.FromArgb(a, 226, 62, 62) : Color.FromArgb(a, 26, 28, 34)))
            using (Pen ring = new Pen(Color.FromArgb(a, 246, 247, 251), Math.Max(1.2f, 1.5f * L.DpiScale)))
            {
                g.FillEllipse(fill, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(ring, cx - r, cy - r, r * 2f, r * 2f);
            }
            using (Pen xp = new Pen(Color.FromArgb(a, 252, 252, 255), Math.Max(1.4f, 2.0f * L.DpiScale)))
            {
                xp.StartCap = LineCap.Round;
                xp.EndCap = LineCap.Round;
                float d = r * 0.42f;
                g.DrawLine(xp, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(xp, cx + d, cy - d, cx - d, cy + d);
            }
        }

        /// <summary>Unread pill at the tile's top-right. Only an explicitly exposed count is shown;
        /// "?" means the app does not expose its unread count to the wheel.</summary>
        private void DrawCommBadge(Graphics g, float itemX, float itemY, WheelLayout L, WheelItem item, float tileRadius, float alpha)
        {
            if (item == null || item.SpaceKind != WheelItem.KindSpaceComm || alpha <= 0.001f) return;
            int count = item.CommUnreadCount;
            // Some clients (notably WeChat 4.x) don't publish an unread count at all.
            // Don't invent a grey "?" badge for them; only a verified count gets a badge.
            if (!item.CommUnreadKnown || count <= 0) return;
            string text = count > 99 ? "99+" : count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            float dpi = L.DpiScale;
            float h = Math.Max(17f * dpi, L.IconPx * 0.27f);
            float fontPx = Math.Max(10f * dpi, h * 0.60f);
            int a = (int)Math.Round(255 * alpha);
            if (a < 8) return;
            using (Font font = new Font(_fontName, fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                SizeF ts = g.MeasureString(text, font, 1000, sf);
                float padX = h * 0.30f;
                float w = Math.Max(h, ts.Width + padX * 2f);
                float cx = itemX + tileRadius * 0.78f;
                float cy = itemY - tileRadius * 0.78f;
                RectangleF br = new RectangleF(cx - w * 0.5f, cy - h * 0.5f, w, h);
                using (GraphicsPath path = RoundRect(br, h * 0.5f))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(a, 241, 72, 82)))
                using (Pen outline = new Pen(Color.FromArgb((int)(a * 0.88f), 255, 255, 255), Math.Max(1f, 1.15f * dpi)))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(outline, path);
                }
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                {
                    g.DrawString(text, font, tb, br, sf);
                }
            }
        }

        private void DrawItemLabelColored(Graphics g, string name, float itemX, float itemY, int iconPx, Color color, bool bold, bool required)
        {
            if (!required && WheelLayout.LabelMode == 2 || string.IsNullOrEmpty(name)) return;
            EnsureLabelFonts();
            float dpi = _dpi;
            float tileR = WheelLayout.TileRadius(iconPx);
            float maxW = WheelLayout.LabelMaxWidth(iconPx, dpi);
            float labelH = WheelLayout.LabelHeight(dpi);
            float top = itemY + tileR + WheelLayout.LabelGap(dpi);
            Font font = bold ? _labelHoverFont : _labelFont;
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                g.DrawString(name, font, b, new RectangleF(itemX - maxW * 0.5f, top, maxW, labelH), sf);
            }
        }

        private void DrawCenterState(Graphics g, float cx, float cy)
        {
            float dpi = _dpi;
            if (_state == OverlayState.Loading || _state == OverlayState.PageLoading)
            {
                // Static glyph; no spinner.
                if (_spaceMode) DrawSpaceGlyph(g, cx, cy, 62f * dpi, Color.FromArgb(180, 175, 215, 255));
                else DrawFolderGlyph(g, cx, cy, 40f * dpi, Color.FromArgb(170, 255, 255, 255));
            }
            else if (_state == OverlayState.Empty)
            {
                float r = 68f * dpi;
                using (Pen p = new Pen(Color.FromArgb(34, 255, 255, 255), 1.4f * dpi))
                {
                    p.DashStyle = DashStyle.Dash;
                    g.DrawEllipse(p, cx - r, cy - r, r * 2f, r * 2f);
                }
                float folderSize = 84f * dpi;
                if (_page != null && _page.FolderIcon != null)
                {
                    g.DrawImage(_page.FolderIcon, new RectangleF(cx - folderSize * 0.5f, cy - folderSize * 0.5f, folderSize, folderSize));
                }
                else if (_spaceMode)
                {
                    DrawSpaceGlyph(g, cx, cy, 76f * dpi, Color.FromArgb(180, 175, 215, 255));
                }
                else
                {
                    DrawFolderGlyph(g, cx, cy, 56f * dpi, Color.FromArgb(180, 245, 190, 80));
                }
            }
            else if (_state == OverlayState.Error)
            {
                float r = 44f * dpi;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 60, 34, 34)))
                {
                    g.FillEllipse(b, cx - r, cy - r, r * 2f, r * 2f);
                }
                using (Pen p = new Pen(Color.FromArgb(220, 255, 150, 130), 2f * dpi))
                {
                    g.DrawEllipse(p, cx - r, cy - r, r * 2f, r * 2f);
                }
                using (Font f = new Font(_fontName, 38f * dpi, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, 255, 200, 190)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("!", f, tb, new RectangleF(cx - r, cy - r, r * 2f, r * 2f), sf);
                }
            }
        }

        private static string FirstGlyph(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            int i = 0;
            while (i < name.Length && (name[i] == '.' || char.IsWhiteSpace(name[i]))) i++;
            if (i >= name.Length) return "?";
            string s = name.Substring(i, 1);
            return s.ToUpperInvariant();
        }

        private void DrawFallbackGlyph(Graphics g, string name, RectangleF target)
        {
            using (Font f = new Font(_fontName, Math.Max(10f, target.Height * 0.40f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(FirstGlyph(name), f, b, target, sf);
            }
        }

        private void DrawFolderGlyph(Graphics g, float cx, float cy, float size, Color color)
        {
            float w = Math.Max(12f, size);
            float h = Math.Max(10f, size * 0.78f);
            float left = cx - w * 0.5f;
            float top = cy - h * 0.5f + h * 0.08f;
            float r = Math.Max(3f, w * 0.10f);
            using (GraphicsPath body = new GraphicsPath())
            {
                float tabW = w * 0.42f;
                float tabH = h * 0.22f;
                body.StartFigure();
                body.AddArc(left, top, r * 2f, r * 2f, 180f, 90f);
                body.AddLine(left + r, top, left + tabW, top);
                body.AddLine(left + tabW, top, left + tabW + h * 0.10f, top + tabH);
                body.AddLine(left + tabW + h * 0.10f, top + tabH, left + w - r, top + tabH);
                body.AddArc(left + w - r * 2f, top + tabH, r * 2f, r * 2f, 270f, 90f);
                body.AddLine(left + w, top + tabH + r, left + w, top + h - r);
                body.AddArc(left + w - r * 2f, top + h - r * 2f, r * 2f, r * 2f, 0f, 90f);
                body.AddLine(left + w - r, top + h, left + r, top + h);
                body.AddArc(left, top + h - r * 2f, r * 2f, r * 2f, 90f, 90f);
                body.CloseFigure();
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(color.A / 3, color.R, color.G, color.B)))
                {
                    g.FillPath(fill, body);
                }
                using (Pen pen = new Pen(color, Math.Max(1.5f, size * 0.045f)))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, body);
                }
            }
        }

        private void DrawSpaceGlyph(Graphics g, float cx, float cy, float size, Color color)
        {
            float w = Math.Max(12f, size);
            float r = w * 0.42f;
            float penW = Math.Max(1.5f, size * 0.045f);
            try
            {
                using (Pen pen = new Pen(color, penW))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                }
                using (SolidBrush b = new SolidBrush(color))
                {
                    float dot = w * 0.085f;
                    g.FillEllipse(b, cx - dot, cy - dot, dot * 2f, dot * 2f);
                    for (int i = 0; i < 6; i++)
                    {
                        double a = (-90.0 + 60.0 * i) * Math.PI / 180.0;
                        float x = cx + (float)(Math.Cos(a) * r * 1.55f);
                        float y = cy + (float)(Math.Sin(a) * r * 1.55f);
                        g.FillEllipse(b, x - dot, y - dot, dot * 2f, dot * 2f);
                    }
                }
            }
            catch { }
        }

        private string BuildTitleSuffix()
        {
            if (_state == OverlayState.Loading) return "正在读取…";
            if (_state == OverlayState.Error) return "读取失败";
            if (_spaceMode)
            {
                StringBuilder space = new StringBuilder();
                if (_layout != null && _layout.PageCount > 1)
                    space.Append("第 ").Append(_layout.PageIndex + 1).Append("/").Append(_layout.PageCount).Append(" 页  ·  ");
                space.Append("常用 ").Append(_spacePinCount).Append(" 个");
                if (_spaceResidentCount > 0) space.Append("  ·  常驻 ").Append(_spaceResidentCount).Append(" 个");
                space.Append("  ·  运行中 ").Append(_spaceWindowCount).Append(" 个");
                return space.ToString();
            }
            if (_catalog == null) return "";
            StringBuilder sb = new StringBuilder();
            if (_catalog.PageCount > 1)
            {
                int p = Math.Max(0, Math.Min(_pageIndex, _catalog.PageCount - 1)) + 1;
                sb.Append("第 ").Append(p).Append("/").Append(_catalog.PageCount).Append(" 页");
                sb.Append("  ·  ");
            }
            sb.Append(_catalog.TotalCount).Append(" 项");
            if (_layout != null && _layout.RingCount > 0)
            {
                sb.Append("  ·  ").Append(_layout.RingCount).Append(" 层");
            }
            if (_state == OverlayState.PageLoading) sb.Append("  ·  加载中");
            return sb.ToString();
        }

        private void DrawTitle(Graphics g, int w)
        {
            float dpi = _dpi;
            string name = string.IsNullOrEmpty(_folderName) ? "桌面转盘" : _folderName;
            string suffix = BuildTitleSuffix();
            string text = string.IsNullOrEmpty(suffix) ? name : name + "   " + suffix;
            float maxTextW = Math.Max(40f, w - 100f * dpi);
            float padX = 22f * dpi;
            float pillH = 42f * dpi;

            using (Font font = new Font(_fontName, 15f * dpi, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat measureFmt = new StringFormat(StringFormat.GenericTypographic))
            using (StringFormat drawFmt = new StringFormat(StringFormat.GenericTypographic))
            {
                measureFmt.FormatFlags |= StringFormatFlags.NoWrap;
                SizeF measured = g.MeasureString(text, font, 100000, measureFmt);
                float tw = Math.Min(measured.Width + 8f * dpi, maxTextW);
                bool trimmed = measured.Width + 8f * dpi > maxTextW;
                float pillW = tw + padX * 2f;
                float x = (w - pillW) * 0.5f;
                float y = 12f * dpi;
                RectangleF pill = new RectangleF(x, y, pillW, pillH);

                using (GraphicsPath path = RoundRect(pill, pillH * 0.5f))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 14, 16, 21)))
                    {
                        g.FillPath(b, path);
                    }
                    using (Pen p = new Pen(Color.FromArgb(38, 255, 255, 255), 1f * dpi))
                    {
                        g.DrawPath(p, path);
                    }
                }

                drawFmt.LineAlignment = StringAlignment.Center;
                drawFmt.FormatFlags = StringFormatFlags.NoWrap;
                drawFmt.Trimming = StringTrimming.EllipsisCharacter;
                drawFmt.Alignment = trimmed ? StringAlignment.Near : StringAlignment.Center;
                RectangleF textRect = new RectangleF(x + padX, y, tw, pillH);
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(246, 246, 248, 252)))
                {
                    g.DrawString(text, font, tb, textRect, drawFmt);
                }
            }
        }

        private string DefaultHint()
        {
            if (_spaceMode)
            {
                switch (_state)
                {
                    case OverlayState.Loading: return "正在展开转盘空间…";
                    case OverlayState.PageLoading: return "正在翻页…";
                    case OverlayState.Error: return "无法读取转盘空间，松开退出";
                    case OverlayState.Empty: return "转盘空间还没有内容  ·  在托盘「打开控制面板…」的「转盘空间」页添加";
                    case OverlayState.Ready:
                        if (_spacePinCount + _spaceWindowCount + _spaceResidentCount == 0) return "转盘空间还没有内容  ·  在托盘「打开控制面板…」的「转盘空间」页添加";
                        if (_layout != null && _layout.PageCount > 1)
                            return "拖到文件夹可展开  ·  拖到应用或窗口松开启动/切换  ·  其他位置松开退出  ·  滚轮翻页";
                        return "拖到文件夹可展开  ·  拖到应用或窗口松开启动/切换  ·  其他位置松开退出";
                }
                return "";
            }
            switch (_state)
            {
                case OverlayState.Loading: return "正在展开文件夹…";
                case OverlayState.PageLoading: return "正在翻页…";
                case OverlayState.Error: return "无法读取此文件夹，松开退出";
                case OverlayState.Empty: return "空文件夹，松开退出";
                case OverlayState.Ready:
                    if (_catalog != null && _catalog.PageCount > 1)
                        return "拖动到图标上，松开启动  ·  其他位置松开退出  ·  滚轮翻页";
                    return "拖动到图标上，松开启动  ·  其他位置松开退出";
            }
            return "";
        }

        private bool TryGetHoveredItem(out WheelItem item)
        {
            item = null;
            if (_state != OverlayState.Ready || _layout == null || _page == null) return false;
            if (_hoverIndex < 0 || _hoverIndex >= _layout.Items.Count) return false;
            int idx = _layout.Items[_hoverIndex].ItemIndex;
            if (idx < 0 || idx >= _page.Items.Count) return false;
            item = _page.Items[idx];
            return true;
        }

        private void DrawHint(Graphics g, int w, int h)
        {
            float dpi = _dpi;
            bool hover = false;
            string line1;
            string line2 = null;
            WheelItem hovered;
            if (TryGetHoveredItem(out hovered))
            {
                hover = true;
                line1 = hovered.Name;
                if (hovered.QuickPinned)
                {
                    // Quick pins share the red "x" visual with window closing, but only remove
                    // the pin record (never close the app or delete the underlying file).
                    if (hovered.SpaceKind == WheelItem.KindSpaceFolder)
                        line2 = "松开打开文件夹  ·  停留 0.5 秒展开  ·  左上 × 移除固定  ·  拖到其他位置取消";
                    else
                        line2 = "松开启动  ·  左上 × 移除固定  ·  拖到其他位置取消";
                }
                else if (hovered.SpaceKind == WheelItem.KindSpaceFolder)
                    line2 = "松开打开文件夹  ·  停留 0.5 秒展开  ·  拖到其他位置取消";
                else if (hovered.SpaceKind == WheelItem.KindSpaceApp)
                    line2 = "松开启动  ·  拖到其他位置取消";
                else if (hovered.SpaceKind == WheelItem.KindSpaceUrl)
                    line2 = "松开用浏览器打开网址  ·  拖到其他位置取消";
                else if (hovered.SpaceKind == WheelItem.KindSpaceWindow)
                {
                    if (hovered.HasExpansion)
                        line2 = "松开切换  ·  停留 0.5 秒展开  ·  左上 × 退出  ·  其他位置取消";
                    else
                        line2 = "松开切换到该窗口  ·  左上角 × 退出应用  ·  拖到其他位置取消";
                }
                else if (hovered.SpaceKind == WheelItem.KindSpaceResident)
                    line2 = "停留 0.5 秒展开快速设置  ·  拖到其他位置取消";
                else if (hovered.SpaceKind == WheelItem.KindSpaceComm)
                {
                    string unread;
                    if (!hovered.CommUnreadKnown) unread = "未读：该应用未公开数量";
                    else if (hovered.CommUnreadCount > 0) unread = "未读 " + hovered.CommUnreadCount + " 条";
                    else unread = "暂无未读";
                    string action = hovered.WindowHandle == IntPtr.Zero ? "松开启动" : "松开切换到该应用";
                    line2 = unread + "  ·  " + action + "  ·  拖到其他位置取消";
                }
                else
                    line2 = (_catalog != null && _catalog.PageCount > 1)
                        ? "松开启动  ·  拖到其他位置取消  ·  滚轮翻页"
                        : "松开启动  ·  拖到其他位置取消";
            }
            else
            {
                line1 = DefaultHint();
            }

            float maxTextW = Math.Max(40f, w - 140f * dpi);
            float padX = 24f * dpi;
            float pillH = (hover ? 64f : 44f) * dpi;
            float titleSize = (hover ? 15f : 13.5f) * dpi;
            float subSize = 11.5f * dpi;

            FontStyle titleStyle = hover ? FontStyle.Bold : FontStyle.Regular;
            using (Font titleFont = new Font(_fontName, titleSize, titleStyle, GraphicsUnit.Pixel))
            using (Font subFont = new Font(_fontName, subSize, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat measureFmt = new StringFormat(StringFormat.GenericTypographic))
            using (StringFormat drawFmt = new StringFormat(StringFormat.GenericTypographic))
            {
                measureFmt.FormatFlags |= StringFormatFlags.NoWrap;
                SizeF m1 = g.MeasureString(line1, titleFont, 100000, measureFmt);
                SizeF m2 = hover && !string.IsNullOrEmpty(line2) ? g.MeasureString(line2, subFont, 100000, measureFmt) : SizeF.Empty;
                float maxW = Math.Max(m1.Width, m2.Width) + 10f * dpi;
                float tw = Math.Min(maxW, maxTextW);
                bool trimmed = maxW > maxTextW;
                float pillW = tw + padX * 2f;
                float x = (w - pillW) * 0.5f;
                float y = h - 22f * dpi - pillH;
                RectangleF pill = new RectangleF(x, y, pillW, pillH);

                using (GraphicsPath path = RoundRect(pill, hover ? 20f * dpi : pillH * 0.5f))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 14, 16, 21)))
                    {
                        g.FillPath(b, path);
                    }
                    using (Pen p = new Pen(Color.FromArgb(38, 255, 255, 255), 1f * dpi))
                    {
                        g.DrawPath(p, path);
                    }
                }

                drawFmt.FormatFlags = StringFormatFlags.NoWrap;
                drawFmt.Trimming = StringTrimming.EllipsisCharacter;
                drawFmt.Alignment = trimmed ? StringAlignment.Near : StringAlignment.Center;

                if (hover)
                {
                    drawFmt.LineAlignment = StringAlignment.Center;
                    RectangleF r1 = new RectangleF(x + padX, y + 7f * dpi, tw, 27f * dpi);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(246, 246, 248, 252)))
                    {
                        g.DrawString(line1, titleFont, tb, r1, drawFmt);
                    }
                    if (!string.IsNullOrEmpty(line2))
                    {
                        RectangleF r2 = new RectangleF(x + padX, y + 34f * dpi, tw, 22f * dpi);
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(235, 248, 202, 108)))
                        {
                            g.DrawString(line2, subFont, sb, r2, drawFmt);
                        }
                    }
                }
                else
                {
                    drawFmt.LineAlignment = StringAlignment.Center;
                    RectangleF r1 = new RectangleF(x + padX, y, tw, pillH);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(225, 228, 233, 242)))
                    {
                        g.DrawString(line1, titleFont, tb, r1, drawFmt);
                    }
                }
            }
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.1f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }
    }
}
