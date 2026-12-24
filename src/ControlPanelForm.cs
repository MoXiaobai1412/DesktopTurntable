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
    /// Modern, dark-sidebar control panel for the desktop turntable. Everything here writes through
    /// the same AppSettings / registry objects as the tray menu, so the two stay in sync.
    /// </summary>
    internal sealed class ControlPanelForm : Form
    {
        private const int LogicalWidth = 1040;
        private const int LogicalHeight = 650;
        private const string GitHubUrl = "https://github.com/MoXiaobai1412/DesktopTurntable";

        private readonly WheelController _controller;
        private readonly string _startPage;
        private readonly float _scale;

        private SidebarControl _sidebar;
        private ContentHeader _header;
        private Panel _host;
        private ToastControl _toast;
        private readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();
        private OverviewPage _overviewPage;
        private SpacePage _spacePage;
        private AppearancePage _appearancePage;
        private PluginsPage _pluginsPage;
        private IconRepositoryPage _iconsPage;
        private UpdateHubPage _updatePage;
        private HelpPage _helpPage;
        private string _currentPage = "overview";

        private bool _dragging;
        private Point _dragCursorStart;
        private Point _dragFormStart;

        public ControlPanelForm(WheelController controller, string startPage)
        {
            _controller = controller;
            _startPage = string.IsNullOrEmpty(startPage) ? "overview" : startPage;

            // Work in logical pixels: DPI scaling multiplies every coordinate and font uniformly.
            float dpiScale = 1f;
            try
            {
                using (Graphics g = CreateGraphics()) dpiScale = Math.Max(1f, g.DpiX / 96f);
            }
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

        private static string FontFamilyName()
        {
            return "Microsoft YaHei UI";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int preference = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33, ref preference, sizeof(int));
            }
            catch { }
        }

        private void BuildChrome()
        {
            _sidebar = new SidebarControl();
            _sidebar.AddItem("overview", "概览", GlyphKind.Overview);
            _sidebar.AddItem("space", "转盘空间", GlyphKind.Wheel);
            _sidebar.AddItem("appearance", "外观与灰幕", GlyphKind.Backdrop);
            _sidebar.AddItem("plugins", "插件管理", GlyphKind.Sparkle);
            _sidebar.AddItem("icons", "自定义图标", GlyphKind.Folder);
            _sidebar.AddItem("update", "更新与下载", GlyphKind.Update);
            _sidebar.AddItem("help", "使用说明", GlyphKind.Help);
            _sidebar.AddLink("GitHub 开源仓库", GitHubUrl, OpenGitHub);
            Controls.Add(_sidebar);

            _header = new ContentHeader();
            Controls.Add(_header);

            _host = new Panel();
            _host.BackColor = PanelTheme.PageBg;
            Controls.Add(_host);

            _toast = new ToastControl();
            _host.Controls.Add(_toast);
        }

        private void OpenGitHub()
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = GitHubUrl, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开浏览器，请手动访问：\r\n" + GitHubUrl + "\r\n\r\n" + ex.Message,
                    "GitHub 开源仓库", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void BuildPages()
        {
            _overviewPage = new OverviewPage(_controller,
                delegate(string m, bool ok) { ShowToast(m, ok); },
                delegate(string key) { Navigate(key); },
                delegate { RefreshAll(); },
                ApplyShortcutArrows);
            _spacePage = new SpacePage(
                delegate(string m, bool ok) { ShowToast(m, ok); },
                delegate { RefreshAll(); });
            _appearancePage = new AppearancePage(_controller,
                delegate(string m, bool ok) { ShowToast(m, ok); },
                ApplyShortcutArrows,
                delegate { RefreshAll(); });
            _pluginsPage = new PluginsPage(_controller,
                delegate(string m, bool ok) { ShowToast(m, ok); },
                delegate { RefreshAll(); });
            _iconsPage = new IconRepositoryPage(
                delegate(string m, bool ok) { ShowToast(m, ok); });
            _iconsPage.PinsChanged += delegate { RefreshAll(); };
            _updatePage = new UpdateHubPage(_controller,
                delegate(string m, bool ok) { ShowToast(m, ok); },
                delegate { RefreshAll(); });
            _helpPage = new HelpPage(
                delegate(string key) { Navigate(key); });

            _pages["overview"] = _overviewPage;
            _pages["space"] = _spacePage;
            _pages["appearance"] = _appearancePage;
            _pages["plugins"] = _pluginsPage;
            _pages["icons"] = _iconsPage;
            _pages["update"] = _updatePage;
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
                _dragging = true;
                _dragCursorStart = Cursor.Position;
                _dragFormStart = Location;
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChrome();
        }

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
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Close();
                return;
            }
            base.OnKeyDown(e);
        }

        private void Navigate(string key)
        {
            if (key == null || !_pages.ContainsKey(key)) key = "overview";
            _currentPage = key;
            foreach (KeyValuePair<string, Panel> kv in _pages) kv.Value.Visible = kv.Key == key;
            Panel target = _pages[key];
            target.BringToFront();
            _toast.BringToFront();
            target.PerformLayout();

            switch (key)
            {
                case "overview":
                    _header.Title = "概览";
                    _header.Subtitle = "桌面转盘的所有设置都在这里，修改后立即生效。";
                    _overviewPage.RefreshState();
                    break;
                case "space":
                    _header.Title = "转盘空间";
                    _header.Subtitle = "管理空白处长按手势，以及转盘第一层的常用项。";
                    _spacePage.ReloadPins();
                    _spacePage.RefreshState();
                    break;
                case "appearance":
                    _header.Title = "外观与灰幕";
                    _header.Subtitle = "隐藏快捷方式小箭头，挑选喜欢的灰幕背景特效。";
                    _appearancePage.RefreshState();
                    break;
                case "plugins":
                    _header.Title = "插件管理";
                    _header.Subtitle = "在插件商店安装或更新拓展与特效；也可随时启用、停用或删除已安装的插件。";
                    _pluginsPage.RefreshState();
                    break;
                case "icons":
                    _header.Title = "自定义图标";
                    _header.Subtitle = "管理 SVG 图标库与桌面自定义图标；绑定到任意文件、快捷方式或文件夹。";
                    _iconsPage.RefreshState();
                    break;
                case "update":
                    _header.Title = "更新与下载";
                    _header.Subtitle = "检查桌面转盘新版本，设置启动时检查与自动更新；插件和特效请到「插件管理 → 插件商店」获取。";
                    _updatePage.RefreshState();
                    break;
                case "help":
                    _header.Title = "使用说明";
                    _header.Subtitle = "从长按、翻页到转盘空间，一页看懂桌面转盘的全部玩法。";
                    _helpPage.ScrollToTop();
                    break;
            }
            _header.Invalidate();
            _sidebar.SelectItem(key);
            UpdateHeaderState();
        }

        private void UpdateHeaderState()
        {
            bool running = AppSettings.IsEnabled();
            if (_header.Running != running) { _header.Running = running; _header.Invalidate(); }
            _sidebar.UpdateStatus(running, AppSettings.IsAutoStart());
        }

        private void RefreshAll()
        {
            if (_header == null) return;
            UpdateHeaderState();
            _overviewPage.RefreshState();
            _spacePage.RefreshState();
            _appearancePage.RefreshState();
            _pluginsPage.RefreshState();
            _iconsPage.RefreshState();
            _updatePage.RefreshState();
        }

        /// <summary>Applies the shell-wide overlay setting and keeps the wheel's clean-icon switch in sync.</summary>
        private bool ApplyShortcutArrows(bool hide)
        {
            ShortcutArrowApplyResult result;
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                result = ShortcutArrowManager.Apply(hide, true);
            }
            catch (Exception ex)
            {
                AppLog.Error("ApplyShortcutArrows failed", ex);
                result = new ShortcutArrowApplyResult();
                result.Success = false;
                result.Message = "应用快捷方式小箭头设置失败：" + ex.Message;
            }
            finally
            {
                Cursor = previous;
            }
            if (result != null && result.Success)
            {
                AppSettings.SetShortcutArrowsHidden(hide);
                ShortcutArrowState.Hidden = hide;
                bool restartOk = !result.RestartAttempted || result.RestartSucceeded;
                ShowToast(result.Message, restartOk);
            }
            else
            {
                ShowToast(result != null ? result.Message : "应用快捷方式小箭头设置失败。", false);
            }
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

    internal sealed class SectionLabel : Control
    {
        public string Title;
        public string Trailing;
        public bool IsHint;

        public SectionLabel(string title, string trailing, bool isHint)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            Title = title ?? "";
            Trailing = trailing ?? "";
            IsHint = isHint;
            TabStop = false;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            if (IsHint)
            {
                PanelTheme.DrawText(g, Title, PanelTheme.GetFont(11.5f), PanelTheme.TextMuted, 0f, 0f, w, h, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            PanelTheme.DrawText(g, Title, PanelTheme.GetFont(14.5f, FontStyle.Bold), PanelTheme.TextPrimary, 1f, 0f, w * 0.6f, h, StringAlignment.Near, StringAlignment.Center);
            if (!string.IsNullOrEmpty(Trailing))
                PanelTheme.DrawText(g, Trailing, PanelTheme.GetFont(11.5f), PanelTheme.TextMuted, w * 0.45f, 0f, w * 0.55f, h, StringAlignment.Far, StringAlignment.Center, false, true);
        }
    }

    internal sealed class OverviewPage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Action<string> _navigate;
        private readonly Action _refreshAll;
        private readonly Func<bool, bool> _applyArrows;

        private readonly SectionLabel _settingsCaption;
        private readonly SectionLabel _spaceCaption;
        private readonly SectionLabel _footer;
        private readonly SettingCard _wheelCard;
        private readonly SettingCard _startupCard;
        private readonly SettingCard _arrowsCard;
        private readonly SettingCard _effectCard;
        private readonly PinsPreviewCard _pinsCard;

        public OverviewPage(WheelController controller, Action<string, bool> notify, Action<string> navigate, Action refreshAll, Func<bool, bool> applyArrows)
        {
            _controller = controller;
            _notify = notify;
            _navigate = navigate;
            _refreshAll = refreshAll;
            _applyArrows = applyArrows;

            BackColor = PanelTheme.PageBg;
            _settingsCaption = new SectionLabel("常用设置", "修改后立即生效，无需重启", false);
            _wheelCard = new SettingCard("长按转盘", "在桌面文件夹上按住鼠标左键约 0.5 秒，展开转盘。", GlyphKind.Wheel,
                PanelTheme.Accent, PanelTheme.AccentSoft);
            _startupCard = new SettingCard("开机自动启动", "登录 Windows 后自动运行桌面转盘，无需手动打开。", GlyphKind.Startup,
                Color.FromArgb(217, 119, 6), Color.FromArgb(254, 243, 199));
            _arrowsCard = new SettingCard("隐藏快捷方式小箭头", "隐藏桌面、开始菜单和转盘的小箭头。切换时重启资源管理器。", GlyphKind.ShortcutArrow,
                Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _effectCard = new SettingCard("灰幕背景特效", "当前：经典灰幕", GlyphKind.Backdrop,
                Color.FromArgb(8, 145, 178), Color.FromArgb(207, 250, 254));
            _effectCard.Toggle.Visible = false;
            _effectCard.Cursor = Cursors.Hand;
            _spaceCaption = new SectionLabel("转盘空间", "长按桌面空白处，快速唤出常用项", false);
            _pinsCard = new PinsPreviewCard();
            _footer = new SectionLabel("所有设置仅保存在本机 · 桌面转盘不联网，也不会移动或修改你的文件", "", true);

            Controls.Add(_settingsCaption);
            Controls.Add(_wheelCard);
            Controls.Add(_startupCard);
            Controls.Add(_arrowsCard);
            Controls.Add(_effectCard);
            Controls.Add(_spaceCaption);
            Controls.Add(_pinsCard);
            Controls.Add(_footer);

            _wheelCard.Toggle.CheckedChanged += delegate
            {
                bool next = _wheelCard.Toggle.Checked;
                AppSettings.SetEnabled(next);
                try { _controller.SetEnabled(next); } catch (Exception ex) { AppLog.Error("SetEnabled from panel failed", ex); }
                _notify(next ? "已启用长按转盘。" : "已暂停长按转盘，可随时在这里重新启用。", true);
                _refreshAll();
            };
            _startupCard.Toggle.CheckedChanged += delegate
            {
                bool next = _startupCard.Toggle.Checked;
                AppSettings.SetAutoStart(next);
                bool actual = AppSettings.IsAutoStart();
                _notify(actual ? "已设置为开机自动启动。" : "已取消开机自动启动。", actual == next);
                _refreshAll();
            };
            _arrowsCard.Toggle.CheckedChanged += delegate
            {
                if (_applyArrows != null) _applyArrows(_arrowsCard.Toggle.Checked);
            };
            _effectCard.Click += delegate { if (_navigate != null) _navigate("appearance"); };
            _pinsCard.ManageButton.Click += delegate { if (_navigate != null) _navigate("space"); };
        }

        public void RefreshState()
        {
            _wheelCard.Toggle.Checked = AppSettings.IsEnabled();
            _startupCard.Toggle.Checked = AppSettings.IsAutoStart();
            _arrowsCard.Toggle.Checked = AppSettings.IsShortcutArrowsHidden();

            BackdropEffectEntry effect = BackdropEffectRegistry.Find(AppSettings.GetBackdropEffect());
            if (effect == null) effect = BackdropEffectRegistry.Find(BackdropEffectRegistry.DefaultId);
            string effectName = effect != null ? effect.DisplayName + (effect.Animated ? "（动态）" : "") + (effect.BuiltIn ? "" : " · 插件") : "经典灰幕";
            string subtitle = "当前：" + effectName + " · 点击可更换";
            if (!string.Equals(_effectCard.Subtitle, subtitle, StringComparison.Ordinal))
            {
                _effectCard.Subtitle = subtitle;
                _effectCard.Invalidate();
            }

            List<string> pins = SpacePins.Load();
            _pinsCard.SetPins(pins);
            bool running = AppSettings.IsEnabled();
            string summary = (running ? "● 运行中" : "● 已暂停")
                + " · 常用项 " + pins.Count + "/" + SpacePins.MaxPins
                + " · 灰幕特效 " + BackdropEffectRegistry.All().Count + " 种"
                + " · 拓展 " + WheelExpansionRegistry.All().Count + " 个";
            if (!string.Equals(_settingsCaption.Trailing, summary, StringComparison.Ordinal))
            {
                _settingsCaption.Trailing = summary;
                _settingsCaption.Invalidate();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        private void Relayout()
        {
            if (_settingsCaption == null) return;
            int x = PanelTheme.P(24);
            int w = Math.Max(PanelTheme.P(200), Width - PanelTheme.P(48));
            int colW = (w - PanelTheme.P(16)) / 2;
            _settingsCaption.SetBounds(x, PanelTheme.P(4), w, PanelTheme.P(18));
            _wheelCard.SetBounds(x, PanelTheme.P(30), colW, PanelTheme.P(112));
            _startupCard.SetBounds(x + colW + PanelTheme.P(16), PanelTheme.P(30), w - colW - PanelTheme.P(16), PanelTheme.P(112));
            _arrowsCard.SetBounds(x, PanelTheme.P(156), colW, PanelTheme.P(112));
            _effectCard.SetBounds(x + colW + PanelTheme.P(16), PanelTheme.P(156), w - colW - PanelTheme.P(16), PanelTheme.P(112));
            _spaceCaption.SetBounds(x, PanelTheme.P(290), w, PanelTheme.P(18));
            _pinsCard.SetBounds(x, PanelTheme.P(316), w, PanelTheme.P(136));
            _footer.SetBounds(x, PanelTheme.P(484), w, PanelTheme.P(18));
        }
    }

    internal sealed class SpacePage : Panel
    {
        private readonly SettingCard _spaceCard;
        private readonly PinsEditorCard _pinsCard;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private bool _relayouting;

        public SpacePage(Action<string, bool> notify, Action refreshAll)
        {
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;

            _spaceCard = new SettingCard("启用空白处长按 - 转盘空间", "在桌面空白处按住鼠标左键约 0.5 秒即可唤出转盘空间。关闭后空白处长按不再触发，桌面文件夹长按与托盘功能不受影响。",
                GlyphKind.Wheel, Color.FromArgb(37, 99, 235), Color.FromArgb(219, 234, 254));
            _pinsCard = new PinsEditorCard();
            Controls.Add(_spaceCard);
            Controls.Add(_pinsCard);

            _spaceCard.Toggle.CheckedChanged += delegate
            {
                bool next = _spaceCard.Toggle.Checked;
                AppSettings.SetSpaceEnabled(next);
                _notify(next ? "已启用空白处长按进入转盘空间。" : "已关闭空白处长按进入转盘空间；桌面文件夹长按仍可用。", true);
                if (_refreshAll != null) _refreshAll();
            };
            _pinsCard.Notify += delegate(string m, bool ok) { if (_notify != null) _notify(m, ok); };
            _pinsCard.PinsChanged += delegate { if (_refreshAll != null) _refreshAll(); };
            _pinsCard.DefaultBrowserRequested += delegate
            {
                AppSettings.SetPreferredBrowser("");
                _pinsCard.BrowserPath = "";
                if (_notify != null) _notify("已改为使用系统默认浏览器打开网址。", true);
            };
            _pinsCard.ChooseBrowserRequested += delegate
            {
                using (OpenFileDialog od = new OpenFileDialog())
                {
                    od.Title = "选择用于打开网址的浏览器";
                    od.Filter = "浏览器程序|*.exe|所有文件|*.*";
                    od.CheckFileExists = true;
                    try
                    {
                        string current = AppSettings.GetPreferredBrowser();
                        if (current.Length > 0 && File.Exists(current)) od.InitialDirectory = Path.GetDirectoryName(current);
                        else od.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                    }
                    catch { }
                    if (od.ShowDialog(FindForm()) != DialogResult.OK) return;
                    string chosen = Path.GetFullPath(od.FileName);
                    AppSettings.SetPreferredBrowser(chosen);
                    _pinsCard.BrowserPath = AppSettings.GetPreferredBrowser();
                    if (_notify != null) _notify("已设置使用「" + Path.GetFileName(chosen) + "」打开网址。", true);
                }
            };
        }

        public void RefreshState()
        {
            _spaceCard.Toggle.Checked = AppSettings.IsSpaceEnabled();
            _pinsCard.BrowserPath = AppSettings.GetPreferredBrowser();
        }

        public void ReloadPins()
        {
            _pinsCard.ReloadFromDisk();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        private void Relayout()
        {
            if (_spaceCard == null || _relayouting) return;
            _relayouting = true;
            try
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(200), Width - PanelTheme.P(48));
                int top = PanelTheme.P(2);
                _spaceCard.SetBounds(x, top, w, PanelTheme.P(92));
                int listTop = top + PanelTheme.P(102);
                int listHeight = Math.Max(PanelTheme.P(460), Height - listTop - PanelTheme.P(4));
                _pinsCard.SetBounds(x, listTop, w, listHeight);
                int contentBottom = listTop + listHeight + PanelTheme.P(4);
                // Reset stale scroll extents when the window shrinks; otherwise WinForms
                // keeps a horizontal scrollbar from the previous, wider layout.
                AutoScrollMinSize = Size.Empty;
                AutoScrollPosition = Point.Empty;
                PerformLayout();
                AutoScrollMinSize = new Size(0, contentBottom);
            }
            finally { _relayouting = false; }
        }
    }

    internal sealed class AppearancePage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Func<bool, bool> _applyArrows;
        private readonly Action _refreshAll;

        private readonly SettingCard _arrowsCard;
        private readonly SectionLabel _effectsCaption;
        private readonly PillButton _reloadButton;
        private readonly PillButton _openButton;
        private readonly List<EffectCard> _cards = new List<EffectCard>();
        private string _builtSignature = "";

        public AppearancePage(WheelController controller, Action<string, bool> notify, Func<bool, bool> applyArrows, Action refreshAll)
        {
            _controller = controller;
            _notify = notify;
            _applyArrows = applyArrows;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;

            _arrowsCard = new SettingCard("隐藏快捷方式小箭头", "隐藏桌面、开始菜单和转盘快捷方式的小箭头；切换时会重启资源管理器（已打开的文件窗口会关闭）。",
                GlyphKind.ShortcutArrow, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _effectsCaption = new SectionLabel("灰幕背景特效", "", false);
            _reloadButton = new PillButton("重新加载特效", PillButtonStyle.Secondary);
            _openButton = new PillButton("打开特效文件夹", PillButtonStyle.Secondary);
            Controls.Add(_arrowsCard);
            Controls.Add(_effectsCaption);
            Controls.Add(_reloadButton);
            Controls.Add(_openButton);

            _arrowsCard.Toggle.CheckedChanged += delegate
            {
                if (_applyArrows != null) _applyArrows(_arrowsCard.Toggle.Checked);
            };
            _reloadButton.Click += OnReloadEffects;
            _openButton.Click += OnOpenEffectsFolder;
        }

        public void RefreshState()
        {
            _arrowsCard.Toggle.Checked = AppSettings.IsShortcutArrowsHidden();
            List<BackdropEffectEntry> all = EnabledEffects(BackdropEffectRegistry.All());
            string sig = BuildSignature(all);
            if (sig != _builtSignature) RebuildCards(all);
            string current = EffectiveEffectId(all);
            for (int i = 0; i < _cards.Count; i++)
                _cards[i].Selected = string.Equals(_cards[i].EffectId, current, StringComparison.OrdinalIgnoreCase);
            _effectsCaption.Trailing = "共 " + all.Count + " 种 · 点击卡片立即切换";
            _effectsCaption.Invalidate();
        }

        private static string BuildSignature(List<BackdropEffectEntry> all)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < all.Count; i++)
            {
                BackdropEffectEntry e = all[i];
                sb.Append(e.Id).Append('|').Append(e.DisplayName).Append('|').Append(e.Animated).Append('|').Append(e.BuiltIn).Append(';');
            }
            return sb.ToString();
        }

        private static List<BackdropEffectEntry> EnabledEffects(List<BackdropEffectEntry> all)
        {
            List<BackdropEffectEntry> enabled = new List<BackdropEffectEntry>();
            for (int i = 0; i < all.Count; i++) if (all[i].Enabled) enabled.Add(all[i]);
            return enabled;
        }

        private static string EffectiveEffectId(List<BackdropEffectEntry> all)
        {
            string current = AppSettings.GetBackdropEffect();
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].Id, current, StringComparison.OrdinalIgnoreCase)) return all[i].Id;
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].Id, BackdropEffectRegistry.DefaultId, StringComparison.OrdinalIgnoreCase)) return all[i].Id;
            return all.Count > 0 ? all[0].Id : "";
        }

        private void RebuildCards(List<BackdropEffectEntry> all)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                EffectCard card = _cards[i];
                card.SelectedRequested -= OnSelectEffect;
                Controls.Remove(card);
                card.Dispose();
            }
            _cards.Clear();
            _builtSignature = BuildSignature(all);
            for (int i = 0; i < all.Count; i++)
            {
                BackdropEffectEntry entry = all[i];
                EffectCard card = new EffectCard(entry, EffectCard.Describe(entry.Id));
                card.SelectedRequested += OnSelectEffect;
                _cards.Add(card);
                Controls.Add(card);
            }
            ArrangeCards();
        }

        private void OnSelectEffect(string id)
        {
            BackdropEffectEntry entry = BackdropEffectRegistry.Find(id);
            if (entry == null) return;
            AppSettings.SetBackdropEffect(entry.Id);
            try { _controller.SetBackdropEffect(entry.Id); } catch (Exception ex) { AppLog.Error("SetBackdropEffect from panel failed", ex); }
            if (_notify != null) _notify("灰幕背景特效已切换为：" + entry.DisplayName, true);
            if (_refreshAll != null) _refreshAll();
        }

        private void OnReloadEffects(object sender, EventArgs e)
        {
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try { BackdropEffectRegistry.Reload(); }
            catch (Exception ex) { AppLog.Error("Reload effects from panel failed", ex); }
            finally { Cursor = previous; }
            try
            {
                List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
                string current = AppSettings.GetBackdropEffect();
                BackdropEffectEntry effective = BackdropEffectRegistry.Find(current);
                if (effective != null && !string.Equals(effective.Id, current, StringComparison.OrdinalIgnoreCase))
                {
                    AppSettings.SetBackdropEffect(effective.Id);
                    try { _controller.SetBackdropEffect(effective.Id); } catch (Exception ex) { AppLog.Error("Fallback backdrop after reload failed", ex); }
                }
                if (_notify != null)
                    _notify("已重新加载灰幕特效：共 " + all.Count + " 种（其中插件 " + BackdropEffectRegistry.PluginCount + " 个）。", true);
            }
            catch (Exception ex) { AppLog.Error("Refresh effects after reload failed", ex); }
            if (_refreshAll != null) _refreshAll();
        }

        private void OnOpenEffectsFolder(object sender, EventArgs e)
        {
            try
            {
                string dir = BackdropEffectRegistry.EffectsDirectory;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                if (_notify != null) _notify("已打开灰幕特效插件文件夹：" + dir, true);
            }
            catch (Exception ex)
            {
                if (_notify != null) _notify("无法打开特效文件夹：" + ex.Message, false);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ArrangeCards();
        }

        private void ArrangeCards()
        {
            if (_arrowsCard == null) return;
            int x = PanelTheme.P(24);
            int w = Math.Max(PanelTheme.P(200), ClientSize.Width - PanelTheme.P(48));
            int top = PanelTheme.P(2);
            _arrowsCard.SetBounds(x, top, w, PanelTheme.P(92));
            int captionY = top + PanelTheme.P(100);
            int captionH = PanelTheme.P(20);
            int reloadW = PanelTheme.P(108), openW = PanelTheme.P(112);
            int buttonH = PanelTheme.P(32);
            int buttonY = captionY - PanelTheme.P(6);
            _openButton.SetBounds(x + w - openW, buttonY, openW, buttonH);
            _reloadButton.SetBounds(_openButton.Left - PanelTheme.P(8) - reloadW, buttonY, reloadW, buttonH);
            _effectsCaption.SetBounds(x, captionY, Math.Max(PanelTheme.P(120), w - reloadW - openW - PanelTheme.P(24)), captionH);

            int cardTop = captionY + captionH + PanelTheme.P(8);
            int gap = PanelTheme.P(10);
            int colGap = PanelTheme.P(12);
            int colW = (w - colGap) / 2;
            int cardH = PanelTheme.P(72);
            for (int i = 0; i < _cards.Count; i++)
            {
                int col = i % 2, row = i / 2;
                _cards[i].SetBounds(x + col * (colW + colGap), cardTop + row * (cardH + gap), colW, cardH);
            }
            int rows = (_cards.Count + 1) / 2;
            int contentBottom = rows > 0 ? cardTop + rows * (cardH + gap) + PanelTheme.P(16) : cardTop + PanelTheme.P(40);
            AutoScrollMinSize = new Size(0, contentBottom);
        }
    }

    internal sealed class PluginsPage : Panel
    {
        private sealed class PluginInfo
        {
            public string Key = "";
            public string Id = "";
            public string DisplayName = "";
            public string TypeLabel = "";
            public string Meta = "";
            public string Source = "";
            public bool BuiltIn;
            public bool Enabled = true;
            public bool IsEffect;
            public bool Animated;
            public int MaxPriority;
            public readonly List<string> Ids = new List<string>();
        }

        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;

        private readonly SectionLabel _expCaption;
        private readonly PillButton _reloadButton;
        private readonly PillButton _openButton;
        private readonly EmptyStateCard _empty;
        private readonly List<PluginCard> _expCards = new List<PluginCard>();
        private string _builtExpSignature = "";
        private int _expBottom;

        private readonly SectionLabel _effectCaption;
        private readonly PillButton _effectReloadButton;
        private readonly PillButton _effectOpenButton;
        private readonly EmptyStateCard _effectEmpty;
        private readonly List<PluginCard> _effectCards = new List<PluginCard>();
        private string _builtEffectSignature = "";

        private readonly SectionLabel _storeCaption;
        private readonly PillButton _storeInstallButton;
        private readonly PillButton _storeReloadButton;
        private readonly Label _storeHint;
        private readonly List<MarketItemCard> _storeCards = new List<MarketItemCard>();
        private List<MarketItem> _storeItems = new List<MarketItem>();
        private string _storeSignature = "";
        private string _storeMessage = "连接 GitHub 读取插件商店目录…";
        private bool _storeLoading;
        private bool _storeInstalling;
        private bool _storeAutoLoadQueued;

        public PluginsPage(WheelController controller, Action<string, bool> notify, Action refreshAll)
        {
            _controller = controller;
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;

            _expCaption = new SectionLabel("转盘空间拓展", "", false);
            _reloadButton = new PillButton("重新加载拓展", PillButtonStyle.Secondary);
            _openButton = new PillButton("打开拓展文件夹", PillButtonStyle.Secondary);
            _empty = new EmptyStateCard("还没有加载转盘空间插件",
                "把实现了 DesktopTurntable.WheelExpansion 的 .dll 放进拓展文件夹，\r\n再点击右上角「重新加载拓展」，下次打开转盘空间时即可生效。");
            Controls.Add(_expCaption);
            Controls.Add(_reloadButton);
            Controls.Add(_openButton);
            Controls.Add(_empty);

            _effectCaption = new SectionLabel("灰幕特效插件", "", false);
            _effectReloadButton = new PillButton("重新加载特效", PillButtonStyle.Secondary);
            _effectOpenButton = new PillButton("打开特效文件夹", PillButtonStyle.Secondary);
            _effectEmpty = new EmptyStateCard("还没有灰幕特效插件",
                "把实现了 DesktopTurntable.BackdropEffect 的 .dll 放进特效文件夹，\r\n再点击右上角「重新加载特效」，即可在这里启用、停用或删除它。");
            Controls.Add(_effectCaption);
            Controls.Add(_effectReloadButton);
            Controls.Add(_effectOpenButton);
            Controls.Add(_effectEmpty);

            _reloadButton.Click += OnReloadExpansions;
            _openButton.Click += OnOpenExpansionsFolder;
            _effectReloadButton.Click += OnReloadEffects;
            _effectOpenButton.Click += OnOpenEffectsFolder;

            _storeCaption = new SectionLabel("插件商店", "", false);
            _storeInstallButton = new PillButton("安装所选", PillButtonStyle.Primary);
            _storeReloadButton = new PillButton("重新拉取", PillButtonStyle.Secondary);
            _storeHint = new Label();
            _storeHint.AutoSize = false;
            _storeHint.BackColor = PanelTheme.PageBg;
            _storeHint.ForeColor = PanelTheme.TextMuted;
            _storeHint.Font = PanelTheme.GetFont(11.5f);
            _storeHint.TextAlign = ContentAlignment.MiddleLeft;
            _storeHint.Text = _storeMessage;
            Controls.Add(_storeCaption);
            Controls.Add(_storeInstallButton);
            Controls.Add(_storeReloadButton);
            Controls.Add(_storeHint);
            _storeInstallButton.Click += delegate { InstallSelectedStore(); };
            _storeReloadButton.Click += delegate { FetchStore(); };
            UpdateStoreButtons();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !_storeAutoLoadQueued)
            {
                _storeAutoLoadQueued = true;
                try { BeginInvoke(new Action(FetchStore)); } catch { }
            }
        }

        public void RefreshState()
        {
            List<WheelExpansionEntry> expAll = WheelExpansionRegistry.All();
            List<PluginInfo> expGroups = BuildExpansionGroups(expAll);
            string expSig = BuildGroupSignature(expGroups);
            if (expSig != _builtExpSignature) RebuildExpansionCards(expGroups);
            for (int i = 0; i < _expCards.Count && i < expGroups.Count; i++)
                _expCards[i].SetEnabledState(expGroups[i].Enabled);
            _empty.Visible = expGroups.Count == 0;
            _expCaption.Trailing = "共 " + expAll.Count + " 个 · 已启用 " + WheelExpansionRegistry.EnabledCount + " 个";
            _expCaption.Invalidate();

            List<BackdropEffectEntry> effectAll = BackdropEffectRegistry.All();
            List<PluginInfo> effectGroups = BuildEffectPluginGroups(effectAll);
            string effectSig = BuildGroupSignature(effectGroups);
            if (effectSig != _builtEffectSignature) RebuildEffectCards(effectGroups);
            int enabledPlugins = 0;
            for (int i = 0; i < _effectCards.Count && i < effectGroups.Count; i++)
            {
                _effectCards[i].SetEnabledState(effectGroups[i].Enabled);
                if (effectGroups[i].Enabled) enabledPlugins++;
            }
            _effectEmpty.Visible = effectGroups.Count == 0;
            _effectCaption.Trailing = "插件 " + effectGroups.Count + " 个 · 已启用 " + enabledPlugins + " 个";
            _effectCaption.Invalidate();
            RefreshStoreCards();
            ArrangeAll();
        }

        // ------------------------------------------------------------------ plugin store

        private void PostUi(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); } catch { }
        }

        private List<MarketEvaluation> EvaluateStore()
        {
            return MarketService.Evaluate(_storeItems, MarketService.InstalledPlugins());
        }

        private static string StoreSignature(List<MarketEvaluation> evals)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < evals.Count; i++)
            {
                MarketEvaluation ev = evals[i];
                sb.Append(ev.Item.Id).Append('|').Append(ev.State).Append('|').Append(ev.Item.Name).Append('|')
                  .Append(ev.Item.Version).Append('|').Append(ev.Reason).Append(';');
            }
            return sb.ToString();
        }

        private void RefreshStoreCards()
        {
            if (_storeCaption == null) return;
            List<MarketEvaluation> evals = EvaluateStore();
            string sig = StoreSignature(evals);
            if (sig != _storeSignature) RebuildStoreCards(evals);
            UpdateStoreCaption(evals);
            UpdateStoreButtons();
        }

        private void UpdateStoreCaption(List<MarketEvaluation> evals)
        {
            int installed = 0, updates = 0, conflicts = 0;
            for (int i = 0; i < evals.Count; i++)
            {
                if (evals[i].State == MarketItemState.Installed) installed++;
                else if (evals[i].State == MarketItemState.UpdateAvailable) updates++;
                else if (evals[i].State == MarketItemState.NameConflict) conflicts++;
            }
            string text = "共 " + evals.Count + " 个";
            if (evals.Count > 0)
            {
                text += " · 已安装 " + installed + " · 可更新 " + updates;
                if (conflicts > 0) text += " · 重名跳过 " + conflicts;
            }
            _storeCaption.Trailing = text;
            _storeCaption.Invalidate();
        }

        private void UpdateStoreButtons()
        {
            if (_storeInstallButton == null) return;
            bool busy = _storeLoading || _storeInstalling;
            _storeReloadButton.Enabled = !busy;
            _storeReloadButton.Text = _storeLoading ? "正在拉取…" : "重新拉取";
            _storeInstallButton.Text = _storeInstalling ? "正在安装…" : "安装所选";
            _storeInstallButton.Enabled = !busy && _storeInstallButton.EnabledCount() > 0;
        }

        private void OnStoreSelectionChanged()
        {
            UpdateStoreButtons();
        }

        private void RebuildStoreCards(List<MarketEvaluation> evals)
        {
            for (int i = 0; i < _storeCards.Count; i++)
            {
                MarketItemCard card = _storeCards[i];
                card.SelectionChanged -= OnStoreSelectionChanged;
                Controls.Remove(card);
                card.Dispose();
            }
            _storeCards.Clear();
            _storeSignature = StoreSignature(evals);
            for (int i = 0; i < evals.Count; i++)
            {
                MarketItemCard card = new MarketItemCard(evals[i]);
                card.SelectionChanged += OnStoreSelectionChanged;
                _storeCards.Add(card);
                Controls.Add(card);
            }
            ArrangeAll();
        }

        private void FetchStore()
        {
            if (_storeLoading || _storeInstalling) return;
            _storeLoading = true;
            _storeMessage = "正在从 GitHub 拉取插件商店目录…";
            _storeHint.Text = _storeMessage;
            UpdateStoreButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<MarketItem> items = null;
                string error = null;
                try { items = MarketService.Fetch(); }
                catch (Exception ex) { error = ex.Message; }
                PostUi(delegate
                {
                    _storeLoading = false;
                    if (error != null)
                    {
                        _storeMessage = "插件商店目录拉取失败：" + error;
                        if (_notify != null) _notify("插件商店拉取失败：" + error, false);
                    }
                    else
                    {
                        _storeItems = items ?? new List<MarketItem>();
                        _storeMessage = _storeItems.Count == 0
                            ? "插件商店目录暂时为空。"
                            : "共 " + _storeItems.Count + " 个插件与特效 · 自动从 GitHub 拉取 · 只下载通过 SHA-256 校验的 DLL · 重名插件自动跳过不下载";
                    }
                    _storeHint.Text = _storeMessage;
                    _storeSignature = "";
                    RefreshStoreCards();
                    UpdateStoreButtons();
                });
            });
        }

        private void InstallSelectedStore()
        {
            if (_storeInstalling || _storeLoading) return;
            List<MarketItem> selected = new List<MarketItem>();
            for (int i = 0; i < _storeCards.Count; i++)
                if (_storeCards[i].Selected && !_storeCards[i].Conflict) selected.Add(_storeCards[i].Item);
            if (selected.Count == 0) return;
            _storeInstalling = true;
            _storeMessage = "正在下载并校验 " + selected.Count + " 个插件，请稍候…";
            _storeHint.Text = _storeMessage;
            UpdateStoreButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                int ok = 0, skipped = 0, upToDate = 0;
                string error = null;
                for (int i = 0; i < selected.Count; i++)
                {
                    MarketItem item = selected[i];
                    try
                    {
                        // Re-evaluate right before downloading: never download a duplicate-name plugin.
                        List<MarketEvaluation> evals = MarketService.Evaluate(_storeItems, MarketService.InstalledPlugins());
                        MarketEvaluation ev = null;
                        for (int k = 0; k < evals.Count; k++) if (evals[k].Item == item) { ev = evals[k]; break; }
                        if (ev != null && ev.Conflict) { skipped++; continue; }
                        if (ev != null && ev.State == MarketItemState.Installed) { upToDate++; continue; }
                        string last = MarketService.Install(item);
                        if (!string.IsNullOrEmpty(last)) { error = item.Name + "：" + last; break; }
                        ok++;
                    }
                    catch (Exception ex) { error = item.Name + "：" + ex.Message; break; }
                }
                PostUi(delegate
                {
                    _storeInstalling = false;
                    try
                    {
                        WheelExpansionRegistry.Reload();
                        BackdropEffectRegistry.Reload();
                    }
                    catch (Exception ex) { AppLog.Error("Reload after marketplace install failed", ex); }
                    if (_refreshAll != null) _refreshAll();
                    List<MarketEvaluation> evals = EvaluateStore();
                    string sig = StoreSignature(evals);
                    if (sig != _storeSignature) RebuildStoreCards(evals);
                    UpdateStoreCaption(evals);
                    string msg = ok > 0 ? "已安装或更新 " + ok + " 个插件。" : "未安装任何插件。";
                    if (skipped > 0) msg += " 已跳过 " + skipped + " 个重名插件（不下载）。";
                    if (upToDate > 0) msg += " " + upToDate + " 个已是最新，无需重复下载。";
                    if (error != null) msg += " 失败：" + error;
                    _storeMessage = msg;
                    _storeHint.Text = _storeMessage;
                    if (_notify != null) _notify(error == null ? msg : "安装未全部成功：" + msg, error == null);
                    UpdateStoreButtons();
                });
            });
        }

        private static List<PluginInfo> BuildExpansionGroups(List<WheelExpansionEntry> all)
        {
            List<PluginInfo> groups = new List<PluginInfo>();
            Dictionary<string, PluginInfo> bySource = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < all.Count; i++)
            {
                WheelExpansionEntry e = all[i];
                if (e.BuiltIn)
                {
                    PluginInfo info = new PluginInfo();
                    info.Key = "builtin:" + e.Id;
                    info.Id = e.Id;
                    info.Ids.Add(e.Id);
                    info.DisplayName = string.IsNullOrEmpty(e.DisplayName) ? e.Id : e.DisplayName;
                    info.TypeLabel = "转盘空间拓展";
                    info.Meta = "标识 " + e.Id + " · 优先级 " + e.Priority;
                    info.Source = "随桌面转盘内置提供";
                    info.BuiltIn = true;
                    info.Enabled = true;
                    groups.Add(info);
                    continue;
                }
                string source = e.Source ?? "";
                string key = source.Length > 0 ? source : ("id:" + e.Id);
                PluginInfo g;
                if (!bySource.TryGetValue(key, out g))
                {
                    g = new PluginInfo();
                    g.Key = key;
                    g.Id = e.Id;
                    g.DisplayName = string.IsNullOrEmpty(e.DisplayName) ? e.Id : e.DisplayName;
                    g.Source = source;
                    g.TypeLabel = "转盘空间拓展";
                    g.Enabled = true;
                    g.MaxPriority = e.Priority;
                    bySource[key] = g;
                    groups.Add(g);
                }
                g.Ids.Add(e.Id);
                if (!e.Enabled) g.Enabled = false;
                if (e.Priority > g.MaxPriority) g.MaxPriority = e.Priority;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                PluginInfo g = groups[i];
                if (g.BuiltIn) continue;
                if (g.Ids.Count > 1)
                {
                    g.DisplayName = g.DisplayName + " 等 " + g.Ids.Count + " 项";
                    g.Meta = "标识 " + string.Join("、", g.Ids.ToArray()) + " · 优先级 " + g.MaxPriority;
                }
                else
                {
                    g.Meta = "标识 " + g.Ids[0] + " · 优先级 " + g.MaxPriority;
                }
            }
            return groups;
        }

        private static List<PluginInfo> BuildEffectPluginGroups(List<BackdropEffectEntry> all)
        {
            List<PluginInfo> groups = new List<PluginInfo>();
            Dictionary<string, PluginInfo> bySource = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < all.Count; i++)
            {
                BackdropEffectEntry e = all[i];
                if (e.BuiltIn) continue;
                string source = e.Source ?? "";
                string key = source.Length > 0 ? source : ("id:" + e.Id);
                PluginInfo g;
                if (!bySource.TryGetValue(key, out g))
                {
                    g = new PluginInfo();
                    g.Key = key;
                    g.Id = e.Id;
                    g.DisplayName = string.IsNullOrEmpty(e.DisplayName) ? e.Id : e.DisplayName;
                    g.Source = source;
                    g.TypeLabel = "灰幕背景特效";
                    g.Enabled = true;
                    g.IsEffect = true;
                    g.Animated = e.Animated;
                    bySource[key] = g;
                    groups.Add(g);
                }
                g.Ids.Add(e.Id);
                if (!e.Enabled) g.Enabled = false;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                PluginInfo g = groups[i];
                string ids = string.Join("、", g.Ids.ToArray());
                if (g.Ids.Count > 1) g.DisplayName = g.DisplayName + " 等 " + g.Ids.Count + " 个特效";
                g.Meta = "标识 " + ids + (g.Animated ? " · 动态" : " · 静态");
            }
            return groups;
        }

        private static string BuildGroupSignature(List<PluginInfo> groups)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < groups.Count; i++)
            {
                PluginInfo g = groups[i];
                sb.Append(g.Key).Append('|').Append(g.Id).Append('|').Append(g.DisplayName).Append('|')
                  .Append(g.Meta).Append('|').Append(g.Source).Append('|').Append(g.BuiltIn).Append(';');
            }
            return sb.ToString();
        }

        private void RebuildExpansionCards(List<PluginInfo> groups)
        {
            for (int i = 0; i < _expCards.Count; i++)
            {
                PluginCard card = _expCards[i];
                card.EnabledRequested -= OnExpansionEnabledRequested;
                card.DeleteRequested -= OnExpansionDeleteRequested;
                Controls.Remove(card);
                card.Dispose();
            }
            _expCards.Clear();
            _builtExpSignature = BuildGroupSignature(groups);
            for (int i = 0; i < groups.Count; i++)
            {
                PluginInfo g = groups[i];
                PluginCard card = new PluginCard(g.Id, g.DisplayName, g.TypeLabel, g.Meta, g.Source, g.BuiltIn, g.Enabled, false);
                card.EnabledRequested += OnExpansionEnabledRequested;
                card.DeleteRequested += OnExpansionDeleteRequested;
                _expCards.Add(card);
                Controls.Add(card);
            }
            _empty.Visible = groups.Count == 0;
            ArrangeAll();
        }

        private void RebuildEffectCards(List<PluginInfo> groups)
        {
            for (int i = 0; i < _effectCards.Count; i++)
            {
                PluginCard card = _effectCards[i];
                card.EnabledRequested -= OnEffectEnabledRequested;
                card.DeleteRequested -= OnEffectDeleteRequested;
                Controls.Remove(card);
                card.Dispose();
            }
            _effectCards.Clear();
            _builtEffectSignature = BuildGroupSignature(groups);
            for (int i = 0; i < groups.Count; i++)
            {
                PluginInfo g = groups[i];
                PluginCard card = new PluginCard(g.Id, g.DisplayName, g.TypeLabel, g.Meta, g.Source, false, g.Enabled, true);
                card.EnabledRequested += OnEffectEnabledRequested;
                card.DeleteRequested += OnEffectDeleteRequested;
                _effectCards.Add(card);
                Controls.Add(card);
            }
            _effectEmpty.Visible = groups.Count == 0;
            ArrangeAll();
        }

        private void OnExpansionEnabledRequested(PluginCard card, bool enabled)
        {
            string name = card.DisplayName;
            bool ok = false;
            try { ok = WheelExpansionRegistry.SetEnabled(card.PluginId, enabled); }
            catch (Exception ex) { AppLog.Error("Set expansion plugin state from panel failed", ex); }
            if (_notify != null)
            {
                if (!ok) _notify("无法更新转盘拓展插件状态：" + name, false);
                else if (enabled) _notify("已启用转盘拓展插件：" + name + "。", true);
                else _notify("已停用转盘拓展插件：" + name + "，可随时再次开启。", true);
            }
            if (_refreshAll != null) _refreshAll();
        }

        private void OnEffectEnabledRequested(PluginCard card, bool enabled)
        {
            string name = card.DisplayName;
            bool ok = false;
            try { ok = BackdropEffectRegistry.SetEnabled(card.PluginId, enabled); }
            catch (Exception ex) { AppLog.Error("Set effect plugin state from panel failed", ex); }
            if (!ok)
            {
                if (_notify != null) _notify("无法更新灰幕特效插件状态：" + name, false);
            }
            else
            {
                string changed = enabled ? null : EnsureUsableBackdrop();
                if (_notify != null)
                {
                    string message = enabled ? "已启用灰幕特效插件：" + name + "。" : "已停用灰幕特效插件：" + name + "。";
                    if (changed != null) message += " 当前灰幕已切换到：" + changed + "。";
                    _notify(message, true);
                }
            }
            if (_refreshAll != null) _refreshAll();
        }

        private string EnsureUsableBackdrop()
        {
            string current = AppSettings.GetBackdropEffect();
            BackdropEffectEntry effective = BackdropEffectRegistry.Find(current);
            if (effective == null) return null;
            if (string.Equals(current, effective.Id, StringComparison.OrdinalIgnoreCase)) return null;
            AppSettings.SetBackdropEffect(effective.Id);
            try { if (_controller != null) _controller.SetBackdropEffect(effective.Id); }
            catch (Exception ex) { AppLog.Error("Fallback backdrop after plugin change failed", ex); }
            return string.IsNullOrEmpty(effective.DisplayName) ? effective.Id : effective.DisplayName;
        }

        private bool ConfirmDelete(string kind, string name, string source)
        {
            string text = "确定要删除这个" + kind + "插件吗？\r\n\r\n" + name + "\r\n" + source +
                "\r\n\r\n插件文件将被删除；如果文件正被占用，会在下次启动桌面转盘时自动删除。";
            return MessageBox.Show(FindForm(), text, "删除插件", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void OnExpansionDeleteRequested(PluginCard card)
        {
            string name = card.DisplayName;
            string source = card.SourcePath;
            if (!ConfirmDelete("转盘空间拓展", name, source)) return;
            bool deferred = false, ok = false;
            string error = null;
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try { ok = WheelExpansionRegistry.Uninstall(card.PluginId, out deferred); }
            catch (Exception ex) { error = ex.Message; AppLog.Error("Uninstall expansion plugin from panel failed", ex); }
            finally { Cursor = previous; }
            if (!ok)
            {
                if (_notify != null) _notify("无法删除转盘拓展插件：" + name + (error == null ? "" : "（" + error + "）"), false);
                return;
            }
            if (_notify != null)
            {
                string message = deferred
                    ? "已移除转盘拓展插件：" + name + "。插件文件将在下次启动桌面转盘时自动删除。"
                    : "已删除转盘拓展插件：" + name + "。";
                _notify(message, true);
            }
            if (_refreshAll != null) _refreshAll();
        }

        private void OnEffectDeleteRequested(PluginCard card)
        {
            string name = card.DisplayName;
            string source = card.SourcePath;
            if (!ConfirmDelete("灰幕特效", name, source)) return;
            bool deferred = false, ok = false;
            string error = null;
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try { ok = BackdropEffectRegistry.Uninstall(card.PluginId, out deferred); }
            catch (Exception ex) { error = ex.Message; AppLog.Error("Uninstall effect plugin from panel failed", ex); }
            finally { Cursor = previous; }
            if (!ok)
            {
                if (_notify != null) _notify("无法删除灰幕特效插件：" + name + (error == null ? "" : "（" + error + "）"), false);
                return;
            }
            string changed = EnsureUsableBackdrop();
            if (_notify != null)
            {
                string message = deferred
                    ? "已移除灰幕特效插件：" + name + "。插件文件将在下次启动桌面转盘时自动删除。"
                    : "已删除灰幕特效插件：" + name + "。";
                if (changed != null) message += " 当前灰幕已切换到：" + changed + "。";
                _notify(message, true);
            }
            if (_refreshAll != null) _refreshAll();
        }

        private void OnReloadExpansions(object sender, EventArgs e)
        {
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try { WheelExpansionRegistry.Reload(); }
            catch (Exception ex) { AppLog.Error("Reload expansions from panel failed", ex); }
            finally { Cursor = previous; }
            try
            {
                int total = WheelExpansionRegistry.All().Count;
                if (_notify != null)
                    _notify("已重新加载转盘拓展：共 " + total + " 个（其中插件 " + WheelExpansionRegistry.PluginCount + " 个）。新插件会在下次打开转盘空间时生效。", true);
            }
            catch (Exception ex) { AppLog.Error("Refresh expansions after reload failed", ex); }
            if (_refreshAll != null) _refreshAll();
        }

        private void OnOpenExpansionsFolder(object sender, EventArgs e)
        {
            try
            {
                string dir = WheelExpansionRegistry.ExpansionsDirectory;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                if (_notify != null) _notify("已打开转盘拓展插件文件夹：" + dir, true);
            }
            catch (Exception ex)
            {
                if (_notify != null) _notify("无法打开拓展文件夹：" + ex.Message, false);
            }
        }

        private void OnReloadEffects(object sender, EventArgs e)
        {
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try { BackdropEffectRegistry.Reload(); }
            catch (Exception ex) { AppLog.Error("Reload effects from plugins page failed", ex); }
            finally { Cursor = previous; }
            try
            {
                string changed = EnsureUsableBackdrop();
                List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
                if (_notify != null)
                {
                    string message = "已重新加载灰幕特效：共 " + all.Count + " 种（其中插件 " + BackdropEffectRegistry.PluginCount + " 个）。";
                    if (changed != null) message += " 当前灰幕已切换到：" + changed + "。";
                    _notify(message, true);
                }
            }
            catch (Exception ex) { AppLog.Error("Refresh effects after reload failed", ex); }
            if (_refreshAll != null) _refreshAll();
        }

        private void OnOpenEffectsFolder(object sender, EventArgs e)
        {
            try
            {
                string dir = BackdropEffectRegistry.EffectsDirectory;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                if (_notify != null) _notify("已打开灰幕特效插件文件夹：" + dir, true);
            }
            catch (Exception ex)
            {
                if (_notify != null) _notify("无法打开特效文件夹：" + ex.Message, false);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ArrangeAll();
        }

        private void ArrangeAll()
        {
            if (_expCaption == null) return;
            int x = PanelTheme.P(24);
            int w = Math.Max(PanelTheme.P(200), ClientSize.Width - PanelTheme.P(48));
            int top = PanelTheme.P(2);
            int captionH = PanelTheme.P(20);
            int buttonH = PanelTheme.P(32);
            int gap = PanelTheme.P(10);
            int cardH = PanelTheme.P(92);

            // ---- 插件商店（置顶）----
            int storeReloadW = PanelTheme.P(104), storeInstallW = PanelTheme.P(112);
            _storeReloadButton.SetBounds(x + w - storeReloadW, top - PanelTheme.P(6), storeReloadW, buttonH);
            _storeInstallButton.SetBounds(_storeReloadButton.Left - PanelTheme.P(8) - storeInstallW, top - PanelTheme.P(6), storeInstallW, buttonH);
            _storeCaption.SetBounds(x, top, Math.Max(PanelTheme.P(120), w - storeReloadW - storeInstallW - PanelTheme.P(24)), captionH);
            int storeHintTop = top + captionH + PanelTheme.P(4);
            int storeHintH = PanelTheme.P(20);
            _storeHint.SetBounds(x, storeHintTop, w, storeHintH);
            int storeCardH = PanelTheme.P(76);
            int storeCardTop = storeHintTop + storeHintH + PanelTheme.P(8);
            for (int i = 0; i < _storeCards.Count; i++)
                _storeCards[i].SetBounds(x, storeCardTop + i * (storeCardH + gap), w, storeCardH);
            int y = _storeCards.Count > 0 ? storeCardTop + _storeCards.Count * (storeCardH + gap) : storeCardTop + PanelTheme.P(4);
            y += PanelTheme.P(16);

            // ---- 转盘空间拓展 ----
            int reloadW = PanelTheme.P(112), openW = PanelTheme.P(128);
            _openButton.SetBounds(x + w - openW, y - PanelTheme.P(6), openW, buttonH);
            _reloadButton.SetBounds(_openButton.Left - PanelTheme.P(8) - reloadW, y - PanelTheme.P(6), reloadW, buttonH);
            _expCaption.SetBounds(x, y, Math.Max(PanelTheme.P(120), w - reloadW - openW - PanelTheme.P(24)), captionH);
            int cardTop = y + captionH + PanelTheme.P(10);
            for (int i = 0; i < _expCards.Count; i++)
                _expCards[i].SetBounds(x, cardTop + i * (cardH + gap), w, cardH);
            if (_expCards.Count > 0) _expBottom = cardTop + _expCards.Count * (cardH + gap);
            else _expBottom = cardTop + PanelTheme.P(172) + PanelTheme.P(14);
            _empty.Visible = _expCards.Count == 0;
            if (_expCards.Count == 0) _empty.SetBounds(x, cardTop, w, PanelTheme.P(172));

            int effectsTop = _expBottom + PanelTheme.P(4);
            int effectReloadW = PanelTheme.P(112), effectOpenW = PanelTheme.P(132);
            _effectOpenButton.SetBounds(x + w - effectOpenW, effectsTop - PanelTheme.P(6), effectOpenW, buttonH);
            _effectReloadButton.SetBounds(_effectOpenButton.Left - PanelTheme.P(8) - effectReloadW, effectsTop - PanelTheme.P(6), effectReloadW, buttonH);
            _effectCaption.SetBounds(x, effectsTop, Math.Max(PanelTheme.P(120), w - effectReloadW - effectOpenW - PanelTheme.P(24)), captionH);
            int effectCardTop = effectsTop + captionH + PanelTheme.P(10);
            for (int i = 0; i < _effectCards.Count; i++)
                _effectCards[i].SetBounds(x, effectCardTop + i * (cardH + gap), w, cardH);
            _effectEmpty.Visible = _effectCards.Count == 0;
            int bottom;
            if (_effectCards.Count > 0)
            {
                bottom = effectCardTop + _effectCards.Count * (cardH + gap) + PanelTheme.P(20);
            }
            else
            {
                _effectEmpty.SetBounds(x, effectCardTop, w, PanelTheme.P(150));
                bottom = effectCardTop + PanelTheme.P(150) + PanelTheme.P(24);
            }
            AutoScrollMinSize = new Size(0, bottom);
        }
    }
}
