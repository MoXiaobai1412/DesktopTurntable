using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Redesigned control panel: grouping, nested hover navigation and reorganised pages.
    /// </summary>
    internal sealed class ControlPanelForm : Form
    {
        private const int LogicalWidth = 1040;
        private const int LogicalHeight = 650;
        private const string GitHubUrl = "https://github.com/MoXiaobai1412/DesktopTurntable";

        private readonly WheelController _controller;
        private readonly string _startPage;
        private readonly float _scale;
        private PanelSidebar _sidebar;
        private ContentHeader _header;
        private Panel _host;
        private ToastControl _toast;
        private FadeOverlay _transition;
        private Timer _pageFadeTimer;
        private Bitmap _fadeBitmap;
        private string _fadeTarget;
        private bool _fadeSwitched;
        private long _fadeStartTick;
        private readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();
        private GeneralSettingsPage _generalPage;
        private SpaceSettingsPage _spaceSettingsPage;
        private SpacePinsHostPage _spacePinsPage;
        private PluginGroupPage _spacePluginsPage;
        private MarketStorePage _spaceStorePage;
        private AppearanceSettingsPage _appearanceSettingsPage;
        private BackdropCenterPage _backdropPage;
        private MarketStorePage _backdropStorePage;
        private IconRepositoryPage _iconsPage;
        private HelpPage _helpPage;
        private string _currentPage = "general";
        private bool _dragging;
        private Point _dragCursorStart;
        private Point _dragFormStart;

        public ControlPanelForm(WheelController controller, string startPage)
        {
            _controller = controller;
            _startPage = string.IsNullOrEmpty(startPage) ? "general" : startPage;
            float dpiScale = 1f;
            try { using (Graphics g = CreateGraphics()) dpiScale = Math.Max(1f, g.DpiX / 96f); }
            catch { dpiScale = 1f; }
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            float fitW = (work.Width - 24f) / (LogicalWidth * dpiScale);
            float fitH = (work.Height - 24f) / (LogicalHeight * dpiScale);
            float fit = Math.Min(1f, Math.Min(fitW, fitH));
            if (fit < 0.7f) fit = 0.7f;
            _scale = dpiScale * fit;
            PanelTheme.UiScale = _scale;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(P(LogicalWidth), P(LogicalHeight));
            MinimumSize = new Size(P(940), P(610));
            BackColor = PanelTheme.PageBg;
            DoubleBuffered = true;
            KeyPreview = true;
            Text = "桌面转盘 · 控制面板";
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildChrome();
            BuildPages();
            WireEvents();
            LayoutChrome();
            RefreshAll();
            Navigate(_startPage);
        }

        private int P(float logical) { return (int)Math.Round(logical * _scale); }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int preference = 2; DwmSetWindowAttribute(Handle, 33, ref preference, sizeof(int)); } catch { }
        }

        private static string RootOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return "general";
            if (key.StartsWith("space-", StringComparison.Ordinal)) return "space";
            if (key.StartsWith("appearance-", StringComparison.Ordinal) || key.StartsWith("backdrop", StringComparison.Ordinal)) return "appearance";
            return key;
        }

        private string NormalizeKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "general";
            switch (key)
            {
                case "overview": return "general";
                case "space": return "space-settings";
                case "appearance": return "appearance-settings";
                case "plugins": return "space-plugins";
                case "update": return "general";
            }
            return key;
        }

        private void BuildChrome()
        {
            _sidebar = new PanelSidebar();
            _sidebar.AddItem("general", "通用设置", GlyphKind.Overview);
            _sidebar.AddGroup("space", "转盘空间", GlyphKind.Wheel);
            _sidebar.AddChild("space", "space-settings", "设置", GlyphKind.Clock);
            _sidebar.AddChild("space", "space-pins", "常用项", GlyphKind.Folder);
            _sidebar.AddChild("space", "space-plugins", "插件拓展", GlyphKind.Sparkle);
            _sidebar.AddGroup("appearance", "外观与灰幕", GlyphKind.Backdrop);
            _sidebar.AddChild("appearance", "appearance-settings", "设置", GlyphKind.ShortcutArrow);
            _sidebar.AddChild("appearance", "backdrop-home", "灰幕背景", GlyphKind.Backdrop);
            _sidebar.AddItem("icons", "自定义图标", GlyphKind.Folder);
            _sidebar.AddItem("help", "使用说明", GlyphKind.Help);
            _sidebar.GitHubRequested += OpenGitHub;
            _sidebar.VersionRequested += delegate { if (_generalPage != null) _generalPage.CheckForUpdatesNow(); };
            Controls.Add(_sidebar);

            _header = new ContentHeader();
            Controls.Add(_header);
            _host = new Panel();
            _host.BackColor = PanelTheme.PageBg;
            Controls.Add(_host);
            _toast = new ToastControl();
            _host.Controls.Add(_toast);
            _transition = new FadeOverlay();
            _transition.Visible = false;
            _host.Controls.Add(_transition);
            _pageFadeTimer = new Timer();
            _pageFadeTimer.Interval = 15;
            _pageFadeTimer.Tick += delegate { PageFadeTick(); };
        }

        private void OpenGitHub()
        {
            try { Process.Start(new ProcessStartInfo { FileName = GitHubUrl, UseShellExecute = true }); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开浏览器，请手动访问：\r\n" + GitHubUrl + "\r\n\r\n" + ex.Message,
                    "GitHub 开源仓库", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void BuildPages()
        {
            Action<string, bool> notify = delegate(string m, bool ok) { ShowToast(m, ok); };
            _generalPage = new GeneralSettingsPage(_controller, notify, ApplyShortcutArrows, RefreshAll);
            _spaceSettingsPage = new SpaceSettingsPage(notify, RefreshAll);
            _spacePinsPage = new SpacePinsHostPage(notify, RefreshAll);
            _spacePluginsPage = new PluginGroupPage(_controller, false, notify, RefreshAll, delegate { Navigate("space-store"); });
            _spaceStorePage = new MarketStorePage(_controller, "expansion", notify, RefreshAll, delegate { Navigate("space-plugins"); });
            _appearanceSettingsPage = new AppearanceSettingsPage(_controller, notify, RefreshAll, ApplyShortcutArrows);
            _backdropPage = new BackdropCenterPage(_controller, notify, RefreshAll, delegate { Navigate("backdrop-store"); });
            _backdropStorePage = new MarketStorePage(_controller, "effect", notify, RefreshAll, delegate { Navigate("backdrop-home"); });
            _iconsPage = new IconRepositoryPage(delegate(string m, bool ok) { ShowToast(m, ok); });
            _iconsPage.PinsChanged += delegate { RefreshAll(); };
            _helpPage = new HelpPage(delegate(string key) { Navigate(key); });

            _pages["general"] = _generalPage;
            _pages["space-settings"] = _spaceSettingsPage;
            _pages["space-pins"] = _spacePinsPage;
            _pages["space-plugins"] = _spacePluginsPage;
            _pages["space-store"] = _spaceStorePage;
            _pages["appearance-settings"] = _appearanceSettingsPage;
            _pages["backdrop-home"] = _backdropPage;
            _pages["backdrop-store"] = _backdropStorePage;
            _pages["icons"] = _iconsPage;
            _pages["help"] = _helpPage;
            foreach (KeyValuePair<string, Panel> kv in _pages)
            {
                Panel page = kv.Value;
                page.BackColor = PanelTheme.PageBg;
                page.Visible = false;
                page.Dock = DockStyle.Fill;
                _host.Controls.Add(page);
            }
        }

        private void WireEvents()
        {
            _sidebar.PageRequested += delegate(string key) { Navigate(key); };
            _header.CloseButton.Click += delegate { Close(); };
            _header.MinButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            _header.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                _dragging = true; _dragCursorStart = Cursor.Position; _dragFormStart = Location;
            };
            _header.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!_dragging) return;
                if ((Control.MouseButtons & MouseButtons.Left) == 0) { _dragging = false; return; }
                Point now = Cursor.Position;
                Location = new Point(_dragFormStart.X + now.X - _dragCursorStart.X, _dragFormStart.Y + now.Y - _dragCursorStart.Y);
            };
            _header.MouseUp += delegate { _dragging = false; };
            _header.MouseCaptureChanged += delegate { _dragging = false; };
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutChrome(); }

        private void LayoutChrome()
        {
            if (_sidebar == null || _header == null || _host == null) return;
            int sidebarW = P(228);
            int headerH = P(82);
            _sidebar.SetBounds(0, 0, sidebarW, ClientSize.Height);
            _header.SetBounds(sidebarW, 0, ClientSize.Width - sidebarW, headerH);
            _host.SetBounds(sidebarW, headerH, ClientSize.Width - sidebarW, ClientSize.Height - headerH);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); return; }
            base.OnKeyDown(e);
        }

        private void Navigate(string key)
        {
            key = NormalizeKey(key);
            if (!AppSettings.IsSpaceEnabled() && key.StartsWith("space-", StringComparison.Ordinal)) key = "general";
            if (key == null || !_pages.ContainsKey(key)) key = "general";
            bool canAnimate = Visible && _host != null && _host.IsHandleCreated && _host.Width > 0 && _host.Height > 0
                && _pages.ContainsKey(_currentPage) && _currentPage != key;
            if (!canAnimate)
            {
                CompletePageFade();
                ApplyPageVisibility(key);
                RefreshPageForKey(key);
                _sidebar.SelectItem(key);
                UpdateHeaderState();
                return;
            }
            if (_pageFadeTimer.Enabled && _fadeTarget == key) return;
            CompletePageFade();
            if (_currentPage == key)
            {
                RefreshPageForKey(key);
                _sidebar.SelectItem(key);
                UpdateHeaderState();
                return;
            }
            Bitmap snapshot = CaptureHostSnapshot();
            _fadeBitmap = snapshot;
            _fadeTarget = key;
            _fadeSwitched = false;
            _fadeStartTick = Stopwatch.GetTimestamp();
            _transition.Bounds = _host.ClientRectangle;
            _transition.SetFrame(snapshot, 1f);
            _transition.Visible = true;
            _transition.BringToFront();
            _toast.BringToFront();
            _pageFadeTimer.Start();
            RefreshPageForKey(key);
            _sidebar.SelectItem(key);
            UpdateHeaderState();
        }

        private void ApplyPageVisibility(string key)
        {
            foreach (KeyValuePair<string, Panel> kv in _pages) kv.Value.Visible = kv.Key == key;
            Panel target = _pages[key];
            target.BringToFront();
            _toast.BringToFront();
            target.PerformLayout();
            _currentPage = key;
        }

        private Bitmap CaptureHostSnapshot()
        {
            int bw = Math.Max(1, _host.Width), bh = Math.Max(1, _host.Height);
            Bitmap bmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
            _host.DrawToBitmap(bmp, new Rectangle(0, 0, bw, bh));
            return bmp;
        }

        private void PageFadeTick()
        {
            if (_fadeTarget == null || _fadeBitmap == null || _transition == null) { if (_pageFadeTimer != null) _pageFadeTimer.Stop(); return; }
            const double totalMs = 230.0;
            double elapsed = (Stopwatch.GetTimestamp() - _fadeStartTick) * 1000.0 / Stopwatch.Frequency;
            double t = Math.Min(1.0, elapsed / totalMs);
            if (t < 0.5)
            {
                double outT = t / 0.5;
                _transition.Opacity = (float)(1.0 - outT * outT * (3.0 - 2.0 * outT));
                return;
            }
            if (!_fadeSwitched)
            {
                _fadeSwitched = true;
                _transition.Visible = false;
                ApplyPageVisibility(_fadeTarget);
                Bitmap next = CaptureHostSnapshot();
                if (_fadeBitmap != null) _fadeBitmap.Dispose();
                _fadeBitmap = next;
                _transition.Bounds = _host.ClientRectangle;
                _transition.SetFrame(next, 0f);
                _transition.Visible = true;
                _transition.BringToFront();
                _toast.BringToFront();
            }
            double inT = (t - 0.5) / 0.5;
            _transition.Opacity = (float)(inT * inT * (3.0 - 2.0 * inT));
            if (t >= 1.0) CompletePageFade();
        }

        private void CompletePageFade()
        {
            if (_pageFadeTimer != null) _pageFadeTimer.Stop();
            if (_transition != null)
            {
                _transition.Visible = false;
                _transition.SetFrame(null, 0f);
            }
            if (_fadeTarget != null && !_fadeSwitched) ApplyPageVisibility(_fadeTarget);
            _fadeTarget = null;
            _fadeSwitched = false;
            _fadeStartTick = 0;
            if (_fadeBitmap != null) { _fadeBitmap.Dispose(); _fadeBitmap = null; }
            if (_toast != null && _host != null && _toast.Parent == _host) _toast.BringToFront();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try
                {
                    if (_pageFadeTimer != null) { _pageFadeTimer.Stop(); _pageFadeTimer.Dispose(); }
                    if (_fadeBitmap != null) { _fadeBitmap.Dispose(); _fadeBitmap = null; }
                    if (_transition != null) _transition.SetFrame(null, 0f);
                }
                catch { }
            }
            base.Dispose(disposing);
        }

        private void RefreshPageForKey(string key)
        {
            switch (key)
            {
                case "general":
                    _header.Title = "通用设置";
                    _header.Subtitle = "长按转盘、转盘空间、开机启动与应用更新，统一在这里管理。";
                    _generalPage.RefreshState();
                    break;
                case "space-settings":
                    _header.Title = "转盘空间 · 设置";
                    _header.Subtitle = "响应时间、高级模式与网址打开方式。";
                    _spaceSettingsPage.RefreshState();
                    break;
                case "space-pins":
                    _header.Title = "转盘空间 · 常用项";
                    _header.Subtitle = "配置转盘第一层的六个常用项，可改名、换图标和排序。";
                    _spacePinsPage.ReloadFromDisk();
                    break;
                case "space-plugins":
                    _header.Title = "转盘空间 · 插件拓展";
                    _header.Subtitle = "管理已安装的转盘拓展；也可以从插件商店获取更多拓展。";
                    _spacePluginsPage.RefreshState();
                    break;
                case "space-store":
                    _header.Title = "插件商店 · 转盘拓展";
                    _header.Subtitle = "只展示转盘空间拓展插件；可直接下载、更新、启用或删除。";
                    _spaceStorePage.RefreshState();
                    break;
                case "appearance-settings":
                    _header.Title = "外观与灰幕 · 设置";
                    _header.Subtitle = "快捷方式小箭头与灰幕透明感、亮度、渐变速度。";
                    _appearanceSettingsPage.RefreshState();
                    break;
                case "backdrop-home":
                    _header.Title = "外观与灰幕 · 灰幕背景";
                    _header.Subtitle = "挑选、启用或管理灰幕特效；灰幕外观参数请前往左侧「设置」。";
                    _backdropPage.RefreshState();
                    break;
                case "backdrop-store":
                    _header.Title = "插件商店 · 灰幕特效";
                    _header.Subtitle = "只展示灰幕背景特效插件；可直接下载、更新、启用或删除。";
                    _backdropStorePage.RefreshState();
                    break;
                case "icons":
                    _header.Title = "自定义图标";
                    _header.Subtitle = "管理 SVG 图标库与桌面自定义图标；绑定到任意文件、快捷方式或文件夹。";
                    _iconsPage.RefreshState();
                    break;
                case "help":
                    _header.Title = "使用说明";
                    _header.Subtitle = "从长按、翻页到转盘空间，一页看懂桌面转盘的全部玩法。";
                    _helpPage.ScrollToTop();
                    break;
            }
            _header.Invalidate();
        }

        private void UpdateHeaderState()
        {
            bool running = AppSettings.IsEnabled();
            if (_header.Running != running) { _header.Running = running; _header.Invalidate(); }
        }

        private void RefreshAll()
        {
            if (_header == null) return;
            UpdateHeaderState();
            bool space = AppSettings.IsSpaceEnabled();
            _sidebar.SetGroupVisible("space", space);
            if (!space && _currentPage.StartsWith("space-", StringComparison.Ordinal)) Navigate("general");
            _generalPage.RefreshState();
            _spaceSettingsPage.RefreshState();
            _spacePluginsPage.RefreshState();
            _spaceStorePage.RefreshState();
            _appearanceSettingsPage.RefreshState();
            _backdropPage.RefreshState();
            _backdropStorePage.RefreshState();
            _iconsPage.RefreshState();
        }

        private bool ApplyShortcutArrows(bool hide)
        {
            ShortcutArrowApplyResult result;
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try { result = ShortcutArrowManager.Apply(hide, true); }
            catch (Exception ex)
            {
                AppLog.Error("ApplyShortcutArrows failed", ex);
                result = new ShortcutArrowApplyResult();
                result.Success = false;
                result.Message = "应用快捷方式小箭头设置失败：" + ex.Message;
            }
            finally { Cursor = previous; }
            if (result != null && result.Success)
            {
                AppSettings.SetShortcutArrowsHidden(hide);
                ShortcutArrowState.Hidden = hide;
                bool restartOk = !result.RestartAttempted || result.RestartSucceeded;
                ShowToast(result.Message, restartOk);
            }
            else ShowToast(result != null ? result.Message : "应用快捷方式小箭头设置失败。", false);
            RefreshAll();
            return result != null && result.Success;
        }

        private void ShowToast(string message, bool success)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (_toast == null || _toast.IsDisposed) return;
            _toast.ShowToast(message, success);
        }
    }

    /// <summary>Short cross-fade layer used while switching pages; it paints a captured page snapshot over the page background.</summary>
    internal sealed class FadeOverlay : Control
    {
        private Bitmap _frame;
        private float _opacity;

        public float Opacity
        {
            get { return _opacity; }
            set { _opacity = Math.Max(0f, Math.Min(1f, value)); Invalidate(); Update(); }
        }

        public FadeOverlay()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            TabStop = false;
        }

        public void SetFrame(Bitmap frame, float opacity)
        {
            _frame = frame;
            _opacity = opacity;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            // Opaque controls own their whole surface. Clear explicitly here so a fading
            // snapshot blends against the page background instead of a black backbuffer.
            g.Clear(PanelTheme.PageBg);
            if (_frame == null || _opacity <= 0.005f) return;
            using (ImageAttributes attr = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = _opacity;
                attr.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(_frame, new Rectangle(0, 0, Width, Height), 0, 0, _frame.Width, _frame.Height, GraphicsUnit.Pixel, attr);
            }
        }
    }

    internal sealed class SidePanelEntry
    {
        public string Key;
        public string Title;
        public GlyphKind Glyph;
        public bool IsGroup;
        public bool IsChild;
        public bool Visible = true;
        public readonly List<SidePanelEntry> Children = new List<SidePanelEntry>();
    }

    /// <summary>One self-painted row in the new compact sidebar.</summary>
    internal sealed class SidePanelRow : Control
    {
        public readonly SidePanelEntry Entry;
        private bool _hover;
        private bool _expanded;
        private bool _selected;
        private bool _activeGroup;
        private readonly Timer _anim;
        private float _hoverT;
        private float _activeT;
        private long _lastAnimTick;

        public bool Expanded
        {
            get { return _expanded; }
            set { if (_expanded == value) return; _expanded = value; Kick(); Invalidate(); }
        }
        public bool Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Kick(); Invalidate(); }
        }
        public bool ActiveGroup
        {
            get { return _activeGroup; }
            set { if (_activeGroup == value) return; _activeGroup = value; Kick(); Invalidate(); }
        }

        public SidePanelRow(SidePanelEntry entry)
        {
            Entry = entry;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.SidebarTop;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PageTab;
            AccessibleName = entry.Title;
            _anim = new Timer();
            _anim.Interval = 15;
            _anim.Tick += OnAnimTick;
        }

        private void Kick()
        {
            if (IsDisposed) return;
            if (!_anim.Enabled) { _lastAnimTick = 0; _anim.Start(); }
        }

        private static float Approach(float value, float target, double dt, float speed)
        {
            float next = value + (target - value) * (float)(1.0 - Math.Exp(-dt * speed));
            if (Math.Abs(target - next) < 0.012f) return target;
            return next;
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            long now = Stopwatch.GetTimestamp();
            double dt = _lastAnimTick == 0 ? 0.016 : Math.Min(0.05, (now - _lastAnimTick) / (double)Stopwatch.Frequency);
            _lastAnimTick = now;
            bool soft = _hover || (Entry.IsGroup && _expanded);
            _hoverT = Approach(_hoverT, soft ? 1f : 0f, dt, 20f);
            _activeT = Approach(_activeT, (_selected || _activeGroup) ? 1f : 0f, dt, 24f);
            Invalidate();
            if ((_hoverT == 0f || _hoverT == 1f) && (_activeT == 0f || _activeT == 1f)) { _anim.Stop(); _lastAnimTick = 0; }
        }

        private static Color Blend(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { _anim.Stop(); _anim.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(BackColor); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF box = new RectangleF(1f, 1f, w - 2f, h - 2f);
            bool active = Selected || ActiveGroup;
            if (_hoverT > 0.01f)
                PanelTheme.FillRound(g, box, Entry.IsChild ? 10f : 12f, Color.FromArgb((int)(25f * _hoverT), 255, 255, 255));
            if (_activeT > 0.01f)
            {
                int alpha = (int)(255f * _activeT);
                using (LinearGradientBrush lgb = new LinearGradientBrush(new RectangleF(0, 0, w, h), Color.FromArgb(alpha, 37, 99, 235), Color.FromArgb(alpha, 14, 165, 233), 0f))
                using (GraphicsPath path = PanelTheme.RoundPath(new RectangleF(1f, 1f, w - 2f, h - 2f), Entry.IsChild ? 10f : 12f))
                    g.FillPath(lgb, path);
                if (!Entry.IsChild) PanelTheme.FillRound(g, new RectangleF(0f, h / 2f - 10f, 3.5f, 20f), 2f, Color.FromArgb((int)(191f * _activeT), 219, 254));
            }

            Color fg = Blend(PanelTheme.SidebarText, Color.White, _activeT);
            Color accent = Blend(Color.FromArgb(147, 197, 253), Color.White, _activeT);
            Color dotColor = Blend(Color.FromArgb(96, 165, 250), Color.White, _activeT);
            bool bold = active && _activeT > 0.45f;
            if (Entry.IsChild)
            {
                using (SolidBrush dot = new SolidBrush(dotColor))
                    g.FillEllipse(dot, 15f, h / 2f - 2.5f, 5f, 5f);
                PanelTheme.DrawText(g, Entry.Title, PanelTheme.GetFont(12.8f, bold ? FontStyle.Bold : FontStyle.Regular), fg,
                    31f, 0, w - 44f, h, StringAlignment.Near, StringAlignment.Center);
                return;
            }
            UiGlyphs.Draw(g, Entry.Glyph, new RectangleF(16f, (h - 20f) / 2f, 20f, 20f), accent);
            PanelTheme.DrawText(g, Entry.Title, PanelTheme.GetFont(14.5f, bold ? FontStyle.Bold : FontStyle.Regular), fg,
                48f, 0, w - 62f, h, StringAlignment.Near, StringAlignment.Center);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Kick(); Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Kick(); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); return; }
            base.OnKeyDown(e);
        }
    }

    internal sealed class PanelSidebar : Panel
    {
        private readonly List<SidePanelEntry> _entries = new List<SidePanelEntry>();
        private readonly Dictionary<string, SidePanelRow> _rows = new Dictionary<string, SidePanelRow>();
        private readonly Timer _collapseTimer;
        private readonly Timer _motionTimer;
        private readonly Dictionary<string, float> _expandProgress = new Dictionary<string, float>();
        private long _motionLastTick;
        private string _selectedKey = "general";
        private string _activeGroup;
        private string _expandedKey;
        private RectangleF _githubRect;
        private RectangleF _versionRect;
        private int _footerHover;
        public event Action<string> PageRequested;
        public event Action GitHubRequested;
        public event Action VersionRequested;

        public PanelSidebar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.SidebarTop;
            DoubleBuffered = true;
            _collapseTimer = new Timer();
            _collapseTimer.Interval = 170;
            _collapseTimer.Tick += delegate { _collapseTimer.Stop(); CollapseIfOutside(); };
            _motionTimer = new Timer();
            _motionTimer.Interval = 15;
            _motionTimer.Tick += delegate { MotionTick(); };
        }

        public void AddItem(string key, string title, GlyphKind glyph)
        {
            AddEntry(new SidePanelEntry { Key = key, Title = title, Glyph = glyph }, null);
        }

        public void AddGroup(string key, string title, GlyphKind glyph)
        {
            AddEntry(new SidePanelEntry { Key = key, Title = title, Glyph = glyph, IsGroup = true }, null);
        }

        public void AddChild(string parentKey, string key, string title, GlyphKind glyph)
        {
            SidePanelEntry parent = FindEntry(parentKey);
            if (parent == null) return;
            parent.IsGroup = true;
            AddEntry(new SidePanelEntry { Key = key, Title = title, Glyph = glyph, IsChild = true }, parent);
        }

        private SidePanelEntry FindEntry(string key)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Key == key) return _entries[i];
                for (int j = 0; j < _entries[i].Children.Count; j++) if (_entries[i].Children[j].Key == key) return _entries[i].Children[j];
            }
            return null;
        }

        private void AddEntry(SidePanelEntry entry, SidePanelEntry parent)
        {
            if (parent == null) _entries.Add(entry); else parent.Children.Add(entry);
            SidePanelRow row = new SidePanelRow(entry);
            row.Tag = entry;
            row.Click += delegate
            {
                string target = entry.IsGroup && entry.Children.Count > 0 ? entry.Children[0].Key : entry.Key;
                _collapseTimer.Stop();
                if (PageRequested != null) PageRequested(target);
            };
            row.MouseEnter += delegate { OnRowEnter(row); };
            row.MouseLeave += delegate { OnRowLeave(row); };
            _rows[entry.Key] = row;
            _expandProgress[entry.Key] = 0f;
            Controls.Add(row);
            Relayout();
        }

        private void StartMotion()
        {
            if (!_motionTimer.Enabled) { _motionLastTick = 0; _motionTimer.Start(); }
        }

        private void MotionTick()
        {
            long now = Stopwatch.GetTimestamp();
            double dt = _motionLastTick == 0 ? 0.016 : Math.Min(0.05, (now - _motionLastTick) / (double)Stopwatch.Frequency);
            _motionLastTick = now;
            bool moving = false;
            for (int i = 0; i < _entries.Count; i++)
            {
                SidePanelEntry root = _entries[i];
                if (root.Children.Count == 0) continue;
                float cur;
                if (!_expandProgress.TryGetValue(root.Key, out cur)) cur = 0f;
                float target = root.Visible && _expandedKey == root.Key ? 1f : 0f;
                if (cur == target) continue;
                float next = cur + (target - cur) * (float)(1.0 - Math.Exp(-dt * 19.0));
                if (Math.Abs(target - next) < 0.006f) next = target;
                _expandProgress[root.Key] = next;
                moving = true;
            }
            Relayout();
            if (!moving) { _motionTimer.Stop(); _motionLastTick = 0; }
        }

        private void OnRowEnter(SidePanelRow row)
        {
            SidePanelEntry e = row.Entry;
            _collapseTimer.Stop();
            if (e.IsGroup)
            {
                if (_expandedKey != e.Key) { _expandedKey = e.Key; StartMotion(); Relayout(); }
            }
            else if (!e.IsChild)
            {
                if (_expandedKey != _activeGroup) { _expandedKey = _activeGroup; StartMotion(); Relayout(); }
            }
        }

        private void OnRowLeave(SidePanelRow row) { if (row.Entry.IsGroup || row.Entry.IsChild) { _collapseTimer.Stop(); _collapseTimer.Start(); } }

        protected override void OnMouseEnter(EventArgs e) { _collapseTimer.Stop(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e)
        {
            _collapseTimer.Stop(); _collapseTimer.Start();
            if (_footerHover != 0) { _footerHover = 0; Invalidate(); }
            base.OnMouseLeave(e);
        }

        private void CollapseIfOutside()
        {
            if (!IsHandleCreated) return;
            Point p = PointToClient(Cursor.Position);
            bool insideGroup = false;
            if (_expandedKey != null)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    SidePanelEntry root = _entries[i];
                    if (!root.Visible) continue;
                    if (root.Key == _expandedKey)
                    {
                        SidePanelRow row = _rows[root.Key];
                        if (row.Visible && row.Bounds.Contains(p)) insideGroup = true;
                        for (int j = 0; j < root.Children.Count; j++)
                        {
                            SidePanelRow cr = _rows[root.Children[j].Key];
                            if (cr.Visible && cr.Bounds.Contains(p)) insideGroup = true;
                        }
                    }
                    for (int j = 0; j < root.Children.Count; j++)
                    {
                        SidePanelEntry other = root.Children[j];
                        if (other.Key == _expandedKey) { SidePanelRow r = _rows[other.Key]; if (r.Visible && r.Bounds.Contains(p)) insideGroup = true; }
                    }
                }
            }
            if (!insideGroup && _expandedKey != _activeGroup) { _expandedKey = _activeGroup; StartMotion(); Relayout(); }
        }

        public void SelectItem(string key)
        {
            _selectedKey = key ?? "";
            _activeGroup = ControlPanelFormRootOf(key);
            _expandedKey = _activeGroup;
            foreach (KeyValuePair<string, SidePanelRow> kv in _rows) kv.Value.Selected = kv.Key == _selectedKey;
            for (int i = 0; i < _entries.Count; i++)
            {
                SidePanelEntry root = _entries[i];
                SidePanelRow row = _rows[root.Key];
                row.ActiveGroup = root.IsGroup && root.Key == _activeGroup;
                row.Selected = root.Key == _selectedKey && !root.IsGroup ? true : (root.IsGroup ? row.Selected : false);
            }
            StartMotion();
            Relayout();
            Invalidate();
        }

        private static string ControlPanelFormRootOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key.StartsWith("space-", StringComparison.Ordinal)) return "space";
            if (key.StartsWith("appearance-", StringComparison.Ordinal) || key.StartsWith("backdrop", StringComparison.Ordinal)) return "appearance";
            return null;
        }

        public void SetGroupVisible(string key, bool visible)
        {
            SidePanelEntry e = null;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Key == key) { e = _entries[i]; break; }
            if (e == null || e.Visible == visible) return;
            e.Visible = visible;
            if (!visible && _expandedKey == key) _expandedKey = null;
            StartMotion();
            Relayout();
        }

        /// <summary>Kept for compatibility with older helpers; the footer no longer shows a status card.</summary>
        public void UpdateStatus(bool wheelEnabled, bool autoStart) { }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        private void Relayout()
        {
            int x = PanelTheme.P(12);
            int w = Width - PanelTheme.P(24);
            int y = PanelTheme.P(102);
            int h = PanelTheme.P(44);
            int gap = PanelTheme.P(6);
            int childH = PanelTheme.P(34);
            int childGap = PanelTheme.P(3);
            foreach (SidePanelEntry root in _entries)
            {
                SidePanelRow row = _rows[root.Key];
                row.Visible = root.Visible;
                if (!root.Visible)
                {
                    row.Expanded = false;
                    for (int j = 0; j < root.Children.Count; j++) _rows[root.Children[j].Key].Visible = false;
                    continue;
                }
                bool expandedTarget = root.IsGroup && root.Key == _expandedKey;
                float p;
                if (!_expandProgress.TryGetValue(root.Key, out p)) p = 0f;
                p = Math.Max(0f, Math.Min(1f, p));
                float e = p * p * (3f - 2f * p);
                row.ActiveGroup = root.IsGroup && root.Key == _activeGroup;
                row.Expanded = expandedTarget || p > 0.005f;
                row.SetBounds(x, y, w, h);
                y += h + gap;
                if (root.Children.Count > 0)
                {
                    if (e > 0.002f)
                    {
                        int childY = y;
                        int scaledH = Math.Max(1, (int)Math.Round(childH * e));
                        int scaledGap = Math.Max(1, (int)Math.Round(childGap * e));
                        for (int j = 0; j < root.Children.Count; j++)
                        {
                            SidePanelEntry child = root.Children[j];
                            SidePanelRow cr = _rows[child.Key];
                            cr.Visible = true;
                            cr.Expanded = false;
                            cr.SetBounds(PanelTheme.P(20), childY, Width - PanelTheme.P(30), scaledH);
                            childY += scaledH + scaledGap;
                        }
                        y = childY + (int)Math.Round(PanelTheme.P(3) * e);
                    }
                    else
                    {
                        for (int j = 0; j < root.Children.Count; j++) _rows[root.Children[j].Key].Visible = false;
                    }
                }
                row.Invalidate();
            }
            float wl = Width / PanelTheme.UiScale, hl = Height / PanelTheme.UiScale;
            _githubRect = new RectangleF(18f, hl - 98f, wl - 36f, 38f);
            _versionRect = new RectangleF((wl - 132f) / 2f, hl - 54f, 132f, 28f);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (LinearGradientBrush lgb = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), PanelTheme.SidebarTop, PanelTheme.SidebarBottom, 110f))
                e.Graphics.FillRectangle(lgb, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(PanelTheme.UiScale, PanelTheme.UiScale);
            float w = Width / PanelTheme.UiScale, h = Height / PanelTheme.UiScale;
            using (Pen decor = new Pen(Color.FromArgb(12, 255, 255, 255), 1.2f))
            {
                g.DrawEllipse(decor, w - 150f, h - 205f, 290f, 290f);
                g.DrawEllipse(decor, w - 100f, h - 155f, 190f, 190f);
            }
            RectangleF tile = new RectangleF(20f, 26f, 42f, 42f);
            using (LinearGradientBrush lgb = new LinearGradientBrush(tile, Color.FromArgb(59, 130, 246), Color.FromArgb(34, 211, 238), 45f))
            using (GraphicsPath path = PanelTheme.RoundPath(tile, 13f))
                g.FillPath(lgb, path);
            UiGlyphs.Draw(g, GlyphKind.Wheel, new RectangleF(tile.X + 9f, tile.Y + 9f, 24f, 24f), Color.White);
            PanelTheme.DrawText(g, "桌面转盘", PanelTheme.GetFont(18f, FontStyle.Bold), Color.White, 72f, 24f, w - 82f, 26f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "控制面板  ·  CONTROL CENTER", PanelTheme.GetFont(9.5f), Color.FromArgb(125, 211, 252), 73f, 49f, w - 82f, 18f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "设置导航", PanelTheme.GetFont(10.5f, FontStyle.Bold), Color.FromArgb(105, 126, 160), 26f, 82f, w - 40f, 16f, StringAlignment.Near, StringAlignment.Center);

            RectangleF gh = _githubRect;
            bool ghHover = _footerHover == 1;
            using (LinearGradientBrush gb = new LinearGradientBrush(gh, Color.FromArgb(ghHover ? 46 : 24, 255, 255, 255), Color.FromArgb(ghHover ? 30 : 12, 125, 211, 252), 20f))
            using (GraphicsPath gp = PanelTheme.RoundPath(gh, 11f))
                g.FillPath(gb, gp);
            PanelTheme.DrawRound(g, gh, 11f, Color.FromArgb(ghHover ? 90 : 40, 191, 219, 254), 1f);
            PanelTheme.DrawText(g, "GitHub 开源仓库  ↗", PanelTheme.GetFont(11.2f, FontStyle.Bold), Color.FromArgb(ghHover ? 255 : 226, 240, 255), gh.X, gh.Y, gh.Width, gh.Height, StringAlignment.Center, StringAlignment.Center);

            RectangleF vr = _versionRect;
            bool verHover = _footerHover == 2;
            PanelTheme.FillRound(g, vr, 14f, Color.FromArgb(verHover ? 54 : 26, 255, 255, 255));
            PanelTheme.DrawRound(g, vr, 14f, Color.FromArgb(verHover ? 96 : 42, 125, 211, 252), 1f);
            PanelTheme.DrawText(g, "v" + AppVersion.Current + "  ·  检查更新  ↻", PanelTheme.GetFont(9.4f, FontStyle.Bold), Color.FromArgb(verHover ? 255 : 173, 226, 255), vr.X, vr.Y, vr.Width, vr.Height, StringAlignment.Center, StringAlignment.Center);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF lp = new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale);
            int hover = _githubRect.Contains(lp) ? 1 : (_versionRect.Contains(lp) ? 2 : 0);
            Cursor = hover != 0 ? Cursors.Hand : Cursors.Default;
            if (hover != _footerHover) { _footerHover = hover; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            PointF lp = new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale);
            if (_githubRect.Contains(lp)) { if (GitHubRequested != null) GitHubRequested(); }
            else if (_versionRect.Contains(lp)) { if (VersionRequested != null) VersionRequested(); }
        }
    }
}
