using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Modern page for application updates, update preferences and the GitHub plugin catalog.</summary>
    internal sealed class UpdateHubPage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly UpdateStatusCard _status;
        private readonly PillButton _checkButton;
        private readonly PillButton _updateButton;
        private readonly PillButton _releaseButton;
        private readonly SettingCard _startupCard;
        private readonly SettingCard _autoCard;
        private readonly SectionLabel _marketTitle;
        private readonly PillButton _installButton;
        private readonly PillButton _reloadButton;
        private readonly PillButton _openButton;
        private readonly Label _marketHint;
        private readonly SectionLabel _manualTitle;
        private readonly Label _manualHint;
        private readonly List<MarketItemCard> _cards = new List<MarketItemCard>();
        private List<MarketItem> _items = new List<MarketItem>();
        private string _itemsSignature = "";
        private bool _checking;
        private bool _updating;
        private bool _installing;
        private bool _loadingMarket;
        private bool _autoLoadQueued;
        private UpdateInfo _latest;
        private string _staged;
        private string _marketMessage = "";
        private int _marketY;

        public UpdateHubPage(WheelController controller, Action<string, bool> notify, Action refreshAll)
        {
            _controller = controller;
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;

            _status = new UpdateStatusCard();
            _checkButton = new PillButton("检查更新", PillButtonStyle.Secondary);
            _updateButton = new PillButton("立即更新", PillButtonStyle.Primary);
            _releaseButton = new PillButton("打开 Releases", PillButtonStyle.Secondary);
            _startupCard = new SettingCard("启动时检查应用更新", "启动时静默查询 GitHub 是否有新版应用；插件与特效版本不参与。", GlyphKind.Update,
                Color.FromArgb(37, 99, 235), Color.FromArgb(219, 234, 254));
            _autoCard = new SettingCard("发现新版后自动下载安装", "开启后自动下载、校验并重启安装；关闭则只提醒，由你手动确认。", GlyphKind.Download,
                Color.FromArgb(13, 148, 136), Color.FromArgb(204, 251, 241));
            _marketTitle = new SectionLabel("GitHub 插件与特效商店", "", false);
            _installButton = new PillButton("安装所选", PillButtonStyle.Primary);
            _reloadButton = new PillButton("重新拉取", PillButtonStyle.Secondary);
            _openButton = new PillButton("打开插件目录", PillButtonStyle.Secondary);
            _marketHint = new Label();
            _marketHint.AutoSize = false;
            _marketHint.BackColor = PanelTheme.PageBg;
            _marketHint.ForeColor = PanelTheme.TextMuted;
            _marketHint.Font = PanelTheme.GetFont(11.5f);
            _marketHint.TextAlign = ContentAlignment.MiddleLeft;
            _marketHint.Text = "连接 GitHub 读取商店目录…";
            _manualTitle = new SectionLabel("更多发布与帮助", "", false);
            _manualHint = new Label();
            _manualHint.AutoSize = false;
            _manualHint.BackColor = PanelTheme.PageBg;
            _manualHint.ForeColor = PanelTheme.TextMuted;
            _manualHint.Font = PanelTheme.GetFont(11.5f);
            _manualHint.TextAlign = ContentAlignment.TopLeft;
            _manualHint.Text = "GitHub Releases 发布完整的程序安装包、版本说明和 SHA-256 校验文件；商店插件以独立 DLL 发布。\r\n制作灰幕特效请阅读仓库 examples\\effects\\README.md，制作转盘空间扩展请阅读 docs\\expansions.md。";

            Controls.Add(_status);
            Controls.Add(_checkButton);
            Controls.Add(_updateButton);
            Controls.Add(_releaseButton);
            Controls.Add(_startupCard);
            Controls.Add(_autoCard);
            Controls.Add(_marketTitle);
            Controls.Add(_installButton);
            Controls.Add(_reloadButton);
            Controls.Add(_openButton);
            Controls.Add(_marketHint);
            Controls.Add(_manualTitle);
            Controls.Add(_manualHint);

            _checkButton.Click += delegate { StartCheck(false); };
            _updateButton.Click += delegate { UpdateButtonClicked(); };
            _releaseButton.Click += delegate { OpenUrl(AppVersion.ReleasesPage); };
            _installButton.Click += delegate { InstallSelected(); };
            _reloadButton.Click += delegate { FetchMarket(); };
            _openButton.Click += delegate { OpenPluginsFolder(); };
            _startupCard.Toggle.CheckedChanged += delegate
            {
                AppSettings.SetCheckUpdatesOnStartup(_startupCard.Toggle.Checked);
                _notify(_startupCard.Toggle.Checked ? "已开启启动时检查应用更新。" : "已关闭启动时检查应用更新。", true);
            };
            _autoCard.Toggle.CheckedChanged += delegate
            {
                AppSettings.SetAutoUpdate(_autoCard.Toggle.Checked);
                _notify(_autoCard.Toggle.Checked ? "已开启自动更新：发现新版并校验通过后会自动重启安装。" : "已切换为手动更新：新版只提醒，由你确认下载。", true);
            };
        }

        public void RefreshState()
        {
            _startupCard.Toggle.Checked = AppSettings.IsCheckUpdatesOnStartup();
            _autoCard.Toggle.Checked = AppSettings.IsAutoUpdate();
            UpdateButtons();
            Arrage();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !_autoLoadQueued)
            {
                _autoLoadQueued = true;
                try { BeginInvoke(new Action(FetchMarket)); } catch { }
            }
        }

        private void SetStatus(bool hasUpdate, bool upToDate, bool failed, string title, string detail)
        {
            _status.HasUpdate = hasUpdate;
            _status.UpToDate = upToDate;
            _status.Failed = failed;
            _status.Headline = title;
            _status.Detail = detail;
            _status.Invalidate();
        }

        private void UpdateButtons()
        {
            bool busy = _checking || _updating || _installing;
            _checkButton.Enabled = !busy;
            _reloadButton.Enabled = !_loadingMarket && !busy;
            _checkButton.Text = _checking ? "正在检查…" : "检查更新";
            _installButton.Enabled = !busy && _installButton.EnabledCount() > 0;
            _installButton.Text = _installing ? "正在安装…" : "安装所选";
            if (!string.IsNullOrEmpty(_staged))
            {
                _updateButton.Text = "重启并更新";
                _updateButton.Enabled = !_updating && !_checking && !_installing;
            }
            else if (_latest != null && _latest.IsNewer)
            {
                _updateButton.Text = _updating ? "正在下载并校验…" : "下载并安装 v" + _latest.Version;
                _updateButton.Enabled = !busy;
            }
            else
            {
                _updateButton.Text = "立即更新";
                _updateButton.Enabled = false;
            }
            _status.Busy = busy || _loadingMarket;
            _status.Invalidate();
        }

        private void StartCheck(bool silent)
        {
            if (_checking || _updating || _installing) return;
            _checking = true;
            SetStatus(false, false, false, "正在检查新版本…", "正在连接 GitHub Releases，对照当前版本 v" + AppVersion.Current + "。");
            UpdateButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo info = null;
                string error = null;
                try { info = UpdateService.CheckForUpdate(); }
                catch (Exception ex) { error = ex.Message; }
                PostUi(delegate
                {
                    _checking = false;
                    if (error != null)
                    {
                        SetStatus(false, false, true, "暂时无法检查更新", "网络请求失败：" + error + "\r\n请检查网络连接后重试，或直接打开 Releases 页面手动下载。");
                        if (!silent) _notify("检查更新失败：" + error, false);
                    }
                    else if (info != null && info.IsNewer)
                    {
                        _latest = info;
                        _staged = null;
                        string notes = CleanNotes(info.Title, info.Notes);
                        SetStatus(true, false, false, "发现新版本 v" + info.Version, "当前 v" + AppVersion.Current + " · 最新发行版 v" + info.Version + (notes.Length > 0 ? "\r\n" + notes : "\r\n点击「下载并安装」获取官方发行包；下载后会校验 SHA-256。"));
                        if (!silent) _notify("发现新版本 v" + info.Version + "。", true);
                    }
                    else
                    {
                        _latest = info;
                        _staged = null;
                        SetStatus(false, true, false, "已是最新版本 v" + AppVersion.Current, "GitHub 上没有比当前更新的正式发行版。插件与特效的更新请在下方商店查看。");
                        if (!silent) _notify("当前已是最新版本 v" + AppVersion.Current + "。", true);
                    }
                    UpdateButtons();
                });
            });
        }

        private static string CleanNotes(string title, string notes)
        {
            string text = ((title ?? "") + " " + (notes ?? "")).Replace("\r", " ").Replace("\n", " ").Trim();
            while (text.IndexOf("  ", StringComparison.Ordinal) >= 0) text = text.Replace("  ", " ");
            if (text.Length > 150) text = text.Substring(0, 149) + "…";
            return text;
        }

        private void UpdateButtonClicked()
        {
            if (_updating || _checking || _installing) return;
            if (!string.IsNullOrEmpty(_staged)) { LaunchStaged(); return; }
            if (_latest == null || !_latest.IsNewer) return;
            UpdateInfo info = _latest;
            _updating = true;
            SetStatus(true, false, false, "正在下载 v" + info.Version, "正在获取官方发行包并校验 SHA-256，请稍候；期间可以继续正常使用桌面。");
            UpdateButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string staged = null;
                string error = null;
                try { error = UpdateService.DownloadUpdate(info, out staged); }
                catch (Exception ex) { error = ex.Message; }
                PostUi(delegate
                {
                    _updating = false;
                    if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(staged))
                    {
                        SetStatus(true, false, true, "下载更新失败", "未能准备新版本：" + (error ?? "未生成安装文件") + "\r\n请检查网络后重试，或打开 Releases 页面手动下载。");
                        _notify("下载更新失败：" + (error ?? "未知错误"), false);
                    }
                    else
                    {
                        _staged = staged;
                        SetStatus(true, false, false, "新版本 v" + info.Version + " 已就绪", "下载和校验已完成。点击「重启并更新」后，程序会自动退出、替换文件并重新启动。");
                        _notify("更新已下载并通过校验，点击「重启并更新」即可安装。", true);
                    }
                    UpdateButtons();
                });
            });
        }

        private void LaunchStaged()
        {
            string error;
            bool launched = UpdateInstaller.LaunchAndExit(_staged, out error);
            if (!launched)
            {
                _notify("无法启动更新助手：" + (error ?? "未知错误"), false);
                return;
            }
            TrayContext.HideForRestart();
            try { FindForm().Close(); } catch { }
        }

        private void FetchMarket()
        {
            if (_loadingMarket || _installing) return;
            _loadingMarket = true;
            _marketMessage = "正在从 GitHub 拉取商店目录…";
            _marketHint.Text = _marketMessage;
            UpdateButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<MarketItem> items = null;
                string error = null;
                try { items = MarketService.Fetch(); }
                catch (Exception ex) { error = ex.Message; }
                PostUi(delegate
                {
                    _loadingMarket = false;
                    if (error != null)
                    {
                        _marketMessage = "商店目录拉取失败：" + error;
                        _notify("插件商店拉取失败：" + error, false);
                    }
                    else
                    {
                        _items = items ?? new List<MarketItem>();
                        _marketMessage = _items.Count == 0 ? "商店目录暂时为空。" : "共 " + _items.Count + " 个插件与特效 · 列表自动从 GitHub 拉取 · 只下载通过 SHA-256 校验的 DLL";
                    }
                    _marketHint.Text = _marketMessage;
                    RebuildMarket();
                    UpdateButtons();
                });
            });
        }

        private string ItemsSignature()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < _items.Count; i++)
            {
                MarketItem item = _items[i];
                bool update;
                bool installed = MarketService.IsInstalled(item, out update);
                sb.Append(item.Id).Append('|').Append(installed).Append('|').Append(update).Append(';');
            }
            return sb.ToString();
        }

        private void RebuildMarket()
        {
            _itemsSignature = ItemsSignature();
            for (int i = 0; i < _cards.Count; i++) { Controls.Remove(_cards[i]); _cards[i].Dispose(); }
            _cards.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                MarketItem item = _items[i];
                bool update;
                bool installed = MarketService.IsInstalled(item, out update);
                MarketItemCard card = new MarketItemCard(item, installed, update);
                card.SelectionChanged += delegate { UpdateButtons(); };
                _cards.Add(card);
                Controls.Add(card);
            }
            Arrage();
        }

        private void InstallSelected()
        {
            if (_installing || _loadingMarket || _checking || _updating) return;
            List<MarketItem> selected = new List<MarketItem>();
            for (int i = 0; i < _cards.Count; i++) if (_cards[i].Selected) selected.Add(_cards[i].Item);
            if (selected.Count == 0) return;
            _installing = true;
            _marketHint.Text = "正在下载并校验 " + selected.Count + " 个插件，请稍候…";
            UpdateButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                int ok = 0;
                string error = null;
                string last = null;
                for (int i = 0; i < selected.Count; i++)
                {
                    try
                    {
                        last = MarketService.Install(selected[i]);
                        if (!string.IsNullOrEmpty(last)) { error = selected[i].Name + "：" + last; break; }
                        ok++;
                    }
                    catch (Exception ex) { error = selected[i].Name + "：" + ex.Message; break; }
                }
                PostUi(delegate
                {
                    _installing = false;
                    try
                    {
                        WheelExpansionRegistry.Reload();
                        BackdropEffectRegistry.Reload();
                    }
                    catch (Exception ex) { AppLog.Error("Reload after marketplace install failed", ex); }
                    if (_refreshAll != null) _refreshAll();
                    RebuildMarket();
                    _marketMessage = ok > 0
                        ? "已安装或更新 " + ok + " 个插件，已重新加载插件列表，可在「插件管理」中启用或停用。"
                        : "未安装任何插件。";
                    if (error != null) _marketMessage += " " + error;
                    _marketHint.Text = _marketMessage;
                    _notify(error == null ? "成功安装 " + ok + " 个插件。" : "已安装 " + ok + " 个；失败：" + error, error == null);
                    UpdateButtons();
                });
            });
        }

        private void OpenPluginsFolder()
        {
            try
            {
                string dir = WheelExpansionRegistry.ExpansionsDirectory;
                System.IO.Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex) { _notify("无法打开插件目录：" + ex.Message, false); }
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
            catch (Exception ex) { _notify("无法打开链接：" + ex.Message, false); }
        }

        private void PostUi(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); } catch { }
        }

        private void Arrage()
        {
            if (_status == null) return;
            float s = PanelTheme.UiScale;
            float W = Width / s;
            int margin = 24, top = 22;
            int cw = Math.Max(200, (int)Math.Round(W) - margin * 2);
            _status.SetBounds(P(margin), P(top), P(cw), P(184));
            int rowY = top + 184 + 12;
            _checkButton.SetBounds(P(margin), P(rowY), P(116), P(36));
            _updateButton.SetBounds(P(margin + 128), P(rowY), P(190), P(36));
            _releaseButton.SetBounds(P(margin + 330), P(rowY), P(138), P(36));
            int cardsY = rowY + 36 + 16;
            int half = (cw - 16) / 2;
            _startupCard.SetBounds(P(margin), P(cardsY), P(half), P(94));
            _autoCard.SetBounds(P(margin + half + 16), P(cardsY), P(half), P(94));
            int marketTop = cardsY + 94 + 24;
            _marketTitle.SetBounds(P(margin), P(marketTop), P(330), P(30));
            int bx = margin + cw;
            _openButton.SetBounds(P(bx - 130), P(marketTop), P(130), P(34)); bx -= 130 + 8;
            _reloadButton.SetBounds(P(bx - 112), P(marketTop), P(112), P(34)); bx -= 112 + 8;
            _installButton.SetBounds(P(bx - 124), P(marketTop), P(124), P(34));
            _marketHint.SetBounds(P(margin), P(marketTop + 34), P(cw), P(34));
            int y = marketTop + 34 + 34;
            _marketY = y;
            bool anyShown = _cards.Count > 0;
            for (int i = 0; i < _cards.Count; i++)
            {
                _cards[i].SetBounds(P(margin), P(y), P(cw), P(76));
                y += 76 + 8;
            }
            if (_loadingMarket || _cards.Count == 0)
            {
                _marketHint.SetBounds(P(margin), P(marketTop + 34), P(cw), P(34));
            }
            y += 6;
            _manualTitle.SetBounds(P(margin), P(y), P(cw), P(30));
            y += 36;
            _manualHint.SetBounds(P(margin), P(y), P(cw), P(56));
            y += 72;
            AutoScrollMinSize = new Size(0, P(y));
        }

        private int P(float logical) { return (int)Math.Round(logical * PanelTheme.UiScale); }
    }

    internal sealed class UpdateStatusCard : Control
    {
        public string Headline = "版本更新与下载";
        public string Detail = "当前版本 v" + AppVersion.Current + " · 检查 GitHub 上的正式版本，也可以从商店获取新的转盘空间拓展与灰幕特效。";
        public bool Busy;
        public bool HasUpdate;
        public bool UpToDate;
        public bool Failed;

        public UpdateStatusCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            g.ScaleTransform(PanelTheme.UiScale, PanelTheme.UiScale);
            float w = Width / PanelTheme.UiScale, h = Height / PanelTheme.UiScale;
            RectangleF card = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            Color a = Failed ? Color.FromArgb(120, 53, 15) : Color.FromArgb(29, 78, 216);
            Color b = Failed ? Color.FromArgb(180, 83, 9) : Color.FromArgb(6, 148, 160);
            if (UpToDate) { a = Color.FromArgb(4, 120, 87); b = Color.FromArgb(8, 145, 178); }
            using (LinearGradientBrush bg = new LinearGradientBrush(card, a, b, 12f))
            using (GraphicsPath path = PanelTheme.RoundPath(card, 20f))
                g.FillPath(bg, path);
            using (Pen ring = new Pen(Color.FromArgb(40, 255, 255, 255), 1.5f))
            {
                g.DrawEllipse(ring, w - 160f, -40f, 190f, 190f);
                g.DrawEllipse(ring, w - 105f, -5f, 120f, 120f);
                g.DrawEllipse(ring, w - 70f, 20f, 50f, 50f);
            }
            PanelTheme.DrawText(g, "桌面转盘  ·  v" + AppVersion.Current, PanelTheme.GetFont(11f, FontStyle.Bold), Color.FromArgb(205, 235, 255), 28f, 22f, w - 56f, 20f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, Headline, PanelTheme.GetFont(26f, FontStyle.Bold), Color.White, 28f, 46f, w - 56f, 40f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, Detail, PanelTheme.GetFont(12.5f), Color.FromArgb(228, 242, 255), 29f, 96f, w - 100f, 68f, StringAlignment.Near, StringAlignment.Near, true);
            string badge = Busy ? "● 正在处理" : (HasUpdate ? "↑ 可更新" : (UpToDate ? "✓ 最新版" : (Failed ? "! 需要重试" : "版本 " + AppVersion.Current)));
            SizeF badgeSize = g.MeasureString(badge, PanelTheme.GetFont(11f, FontStyle.Bold));
            float bw = badgeSize.Width + 24f;
            RectangleF br = new RectangleF(w - bw - 24f, 22f, bw, 26f);
            PanelTheme.FillRound(g, br, 13f, Color.FromArgb(48, 255, 255, 255));
            PanelTheme.DrawText(g, badge, PanelTheme.GetFont(11f, FontStyle.Bold), Color.White, br.X, br.Y, br.Width, br.Height, StringAlignment.Center, StringAlignment.Center);
        }
    }

    internal sealed class MarketItemCard : Control
    {
        public readonly MarketItem Item;
        public readonly bool Installed;
        public readonly bool UpdateAvailable;
        private bool _hover;
        private bool _selected;
        public event Action SelectionChanged;

        public bool Selected { get { return _selected; } }

        public MarketItemCard(MarketItem item, bool installed, bool updateAvailable)
        {
            Item = item; Installed = installed; UpdateAvailable = updateAvailable;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.PageBg;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            g.ScaleTransform(PanelTheme.UiScale, PanelTheme.UiScale);
            float w = Width / PanelTheme.UiScale, h = Height / PanelTheme.UiScale;
            RectangleF card = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            Color border = _selected ? PanelTheme.Accent : (_hover ? PanelTheme.BorderStrong : PanelTheme.Border);
            PanelTheme.FillRound(g, card, 14f, _selected ? Color.FromArgb(239, 246, 255) : Color.White);
            PanelTheme.DrawRound(g, card, 14f, border, _selected ? 1.6f : 1f);
            RectangleF box = new RectangleF(18f, (h - 22f) / 2f, 22f, 22f);
            if (_selected)
            {
                PanelTheme.FillRound(g, box, 6f, PanelTheme.Accent);
                using (Pen check = new Pen(Color.White, 2f))
                {
                    check.StartCap = LineCap.Round; check.EndCap = LineCap.Round; check.LineJoin = LineJoin.Round;
                    g.DrawLines(check, new PointF[] { new PointF(box.X + 5f, box.Y + 11f), new PointF(box.X + 9f, box.Y + 15f), new PointF(box.X + 17f, box.Y + 7f) });
                }
            }
            else PanelTheme.DrawRound(g, box, 6f, Color.FromArgb(148, 163, 184), 1.5f);
            float kindX = 58f;
            Color kindColor = Item.IsEffect ? Color.FromArgb(124, 58, 237) : Color.FromArgb(37, 99, 235);
            Color kindBg = Item.IsEffect ? Color.FromArgb(237, 233, 254) : Color.FromArgb(219, 234, 254);
            string kind = Item.IsEffect ? "灰幕特效" : "转盘拓展";
            RectangleF badge = new RectangleF(kindX, (h - 54f) / 2f, 76f, 24f);
            PanelTheme.FillRound(g, badge, 8f, kindBg);
            PanelTheme.DrawText(g, kind, PanelTheme.GetFont(10.5f, FontStyle.Bold), kindColor, badge.X, badge.Y, badge.Width, badge.Height, StringAlignment.Center, StringAlignment.Center);
            float titleX = kindX + 88f;
            string name = Item.Name + "  v" + Item.Version;
            PanelTheme.DrawText(g, name, PanelTheme.GetFont(13.5f, FontStyle.Bold), PanelTheme.TextPrimary, titleX, (h - 54f) / 2f, w - titleX - 160f, 24f, StringAlignment.Near, StringAlignment.Center, false, true);
            string sub = Item.Description;
            if (string.IsNullOrEmpty(sub)) sub = Item.Id + " · 来自 GitHub 插件商店";
            else sub = sub + "  ·  " + Item.Id;
            PanelTheme.DrawText(g, sub, PanelTheme.GetFont(11f), PanelTheme.TextMuted, titleX, (h - 54f) / 2f + 24f, w - titleX - 148f, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
            string state = UpdateAvailable ? "可更新" : (Installed ? "已安装" : "未安装");
            Color stateColor = UpdateAvailable ? Color.FromArgb(180, 83, 9) : (Installed ? Color.FromArgb(4, 120, 87) : PanelTheme.TextMuted);
            Color stateBg = UpdateAvailable ? Color.FromArgb(254, 243, 199) : (Installed ? Color.FromArgb(209, 250, 229) : Color.FromArgb(241, 245, 249));
            RectangleF sr = new RectangleF(w - 100f, (h - 26f) / 2f, 78f, 26f);
            PanelTheme.FillRound(g, sr, 9f, stateBg);
            PanelTheme.DrawText(g, state, PanelTheme.GetFont(10.5f, FontStyle.Bold), stateColor, sr.X, sr.Y, sr.Width, sr.Height, StringAlignment.Center, StringAlignment.Center);
        }

        private void Toggle() { _selected = !_selected; Invalidate(); if (SelectionChanged != null) SelectionChanged(); }
        protected override void OnClick(EventArgs e) { Toggle(); base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; Toggle(); return; } base.OnKeyDown(e); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    }

    internal static class PillButtonUpdateExtensions
    {
        public static int EnabledCount(this PillButton button)
        {
            Control p = button.Parent;
            if (p == null) return 0;
            int count = 0;
            for (int i = 0; i < p.Controls.Count; i++)
            {
                MarketItemCard c = p.Controls[i] as MarketItemCard;
                if (c != null && c.Selected) count++;
            }
            return count;
        }
    }
}
