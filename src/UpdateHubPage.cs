using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Plain, understated page for application updates and update preferences. Plugin downloads live in the Plugin Store page.</summary>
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
        private readonly SectionLabel _manualHint;
        private bool _checking;
        private bool _updating;
        private UpdateInfo _latest;
        private string _staged;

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
            _manualHint = new SectionLabel("发行包来自官方 GitHub Releases，附带 SHA-256 校验。插件与特效请到「插件商店」获取。", "", true);

            Controls.Add(_status);
            Controls.Add(_checkButton);
            Controls.Add(_updateButton);
            Controls.Add(_releaseButton);
            Controls.Add(_startupCard);
            Controls.Add(_autoCard);
            Controls.Add(_manualHint);

            _checkButton.Click += delegate { StartCheck(false); };
            _updateButton.Click += delegate { UpdateButtonClicked(); };
            _releaseButton.Click += delegate { OpenUrl(AppVersion.ReleasesPage); };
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
            UpdateProgress.Changed += OnUpdateProgressChanged;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) UpdateProgress.Changed -= OnUpdateProgressChanged;
            base.Dispose(disposing);
        }

        private void OnUpdateProgressChanged()
        {
            if (IsDisposed) return;
            try
            {
                if (IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        UpdateButtons();
                    }));
                }
            }
            catch { }
        }

        public void RefreshState()
        {
            _startupCard.Toggle.Checked = AppSettings.IsCheckUpdatesOnStartup();
            _autoCard.Toggle.Checked = AppSettings.IsAutoUpdate();
            UpdateButtons();
            Arrage();
        }

        /// <summary>Starts a visible update check even when the panel is currently on another page.
        /// The result is shown with the regular toast; General settings is where the full status lives.</summary>
        public void CheckForUpdatesNow()
        {
            StartCheck(false);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrage();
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
            bool updatingNow = UpdateProgress.Snapshot().Active;
            bool busy = _checking || _updating || updatingNow;
            _checkButton.Enabled = !busy;
            _checkButton.Text = _checking ? "正在检查…" : "检查更新";
            if (!string.IsNullOrEmpty(_staged))
            {
                _updateButton.Text = updatingNow ? "正在更新…" : "重启并更新";
                _updateButton.Enabled = !_updating && !_checking && !updatingNow;
            }
            else if (_latest != null && _latest.IsNewer)
            {
                _updateButton.Text = (_updating || updatingNow) ? "正在下载并校验…" : "下载并安装 v" + _latest.Version;
                _updateButton.Enabled = !busy;
            }
            else
            {
                _updateButton.Text = "立即更新";
                _updateButton.Enabled = false;
            }
            _status.Busy = busy;
            _status.Invalidate();
        }

        private void StartCheck(bool silent)
        {
            if (_checking || _updating || UpdateProgress.Snapshot().Active) return;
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
                        SetStatus(true, false, false, "发现新版本 v" + info.Version, "最新发行版 v" + info.Version + (notes.Length > 0 ? "\r\n" + notes : "\r\n点击「下载并安装」获取官方发行包；下载后会校验 SHA-256。"));
                        if (!silent) _notify("发现新版本 v" + info.Version + "。", true);
                    }
                    else
                    {
                        _latest = info;
                        _staged = null;
                        SetStatus(false, true, false, "已是最新版本 v" + AppVersion.Current, "GitHub 上没有比当前更新的正式发行版。");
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
            if (_updating || _checking) return;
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
            string version = _latest != null ? _latest.Version : "";
            UpdateProgress.BeginInstall(version);
            string error;
            bool launched = UpdateInstaller.LaunchAndExit(_staged, out error);
            if (!launched)
            {
                UpdateProgress.Fail("无法启动更新助手。");
                _notify("无法启动更新助手：" + (error ?? "未知错误"), false);
                return;
            }
            TrayContext.HideForRestart();
            try { FindForm().Close(); } catch { }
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
            int margin = 24, top = 0;
            int cw = Math.Max(200, (int)Math.Round(W) - margin * 2);
            const int statusH = 128, buttonH = 34;
            _status.SetBounds(P(margin), P(top), P(cw), P(statusH));
            int rowY = top + statusH + 12;
            _checkButton.SetBounds(P(margin), P(rowY), P(118), P(buttonH));
            _updateButton.SetBounds(P(margin + 118 + 10), P(rowY), P(160), P(buttonH));
            _releaseButton.SetBounds(P(margin + 118 + 10 + 160 + 10), P(rowY), P(138), P(buttonH));
            int cardsY = rowY + buttonH + 14;
            int half = (cw - 16) / 2;
            _startupCard.SetBounds(P(margin), P(cardsY), P(half), P(88));
            _autoCard.SetBounds(P(margin + half + 16), P(cardsY), P(half), P(88));
            int y = cardsY + 88 + 16;
            _manualHint.SetBounds(P(margin), P(y), P(cw), P(22));
            y += 22 + 8;
            AutoScrollMinSize = new Size(0, P(y));
        }

        private int P(float logical) { return (int)Math.Round(logical * PanelTheme.UiScale); }
    }

    /// <summary>
    /// Quiet, flat status card for the update page: no gradient banner, just a white surface with a
    /// small state pill, the current version, the headline and two lines of detail.
    /// </summary>
    internal sealed class UpdateStatusCard : Control
    {
        private readonly HoverAnimator _glow;
        public string Headline = "检查应用更新";
        public string Detail = "检查 GitHub 上的正式发行版并校验 SHA-256，安装包仅来自官方 Releases。";
        public bool Busy;
        public bool HasUpdate;
        public bool UpToDate;
        public bool Failed;

        public UpdateStatusCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _glow = new HoverAnimator(this);
            BackColor = PanelTheme.PageBg;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // An opaque page-colored surface keeps the rounded corners clean at every DPI scale.
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = Width / PanelTheme.UiScale, h = Height / PanelTheme.UiScale;
            RectangleF card = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            PanelTheme.FillRound(g, card, 16f, PanelTheme.Card);
            UpdateProgressSnapshot progress = UpdateProgress.Snapshot();
            if (progress.Active)
            {
                DrawProgress(g, card, w, h, progress);
                return;
            }
            PanelTheme.DrawRound(g, card, 16f, PanelTheme.Border, 1f);

            // Current version chip and caption, top-left.
            string version = "v" + AppVersion.Current;
            Font versionFont = PanelTheme.GetFont(11.5f, FontStyle.Bold);
            float vw = g.MeasureString(version, versionFont).Width + 20f;
            RectangleF vr = new RectangleF(24f, 17f, vw, 24f);
            PanelTheme.FillRound(g, vr, 12f, PanelTheme.AccentSoft);
            PanelTheme.DrawText(g, version, versionFont, PanelTheme.Accent, vr.X, vr.Y, vr.Width, vr.Height, StringAlignment.Center, StringAlignment.Center);
            PanelTheme.DrawText(g, "当前版本", PanelTheme.GetFont(12f), PanelTheme.TextSecondary,
                vr.Right + 10f, 17f, 70f, 24f, StringAlignment.Near, StringAlignment.Center);

            // Plain status pill, top-right.
            string badge = Busy ? "检查中…" : (HasUpdate ? "可更新" : (UpToDate ? "已是最新" : (Failed ? "检查失败" : "未检查")));
            Color badgeText, badgeBg;
            if (Failed) { badgeText = Color.FromArgb(185, 28, 28); badgeBg = Color.FromArgb(254, 226, 226); }
            else if (HasUpdate) { badgeText = Color.FromArgb(180, 83, 9); badgeBg = Color.FromArgb(254, 243, 199); }
            else if (UpToDate) { badgeText = Color.FromArgb(4, 120, 87); badgeBg = Color.FromArgb(209, 250, 229); }
            else { badgeText = PanelTheme.TextSecondary; badgeBg = Color.FromArgb(241, 245, 249); }
            Font badgeFont = PanelTheme.GetFont(11f, FontStyle.Bold);
            float bw = g.MeasureString(badge, badgeFont).Width + 24f;
            RectangleF br = new RectangleF(w - bw - 22f, 17f, bw, 24f);
            PanelTheme.FillRound(g, br, 12f, badgeBg);
            PanelTheme.DrawText(g, badge, badgeFont, badgeText, br.X, br.Y, br.Width, br.Height, StringAlignment.Center, StringAlignment.Center);

            // Headline and a short explanation.
            PanelTheme.DrawText(g, Headline, PanelTheme.GetFont(20f, FontStyle.Bold), PanelTheme.TextPrimary,
                24f, 48f, w - 48f, 30f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, Detail, PanelTheme.GetFont(12f), PanelTheme.TextSecondary,
                24f, 82f, w - 48f, 42f, StringAlignment.Near, StringAlignment.Near, true, true);
            PanelTheme.DrawHoverGlow(g, card, 16f, _glow.Amount);
        }

        private void DrawProgress(Graphics g, RectangleF card, float w, float h, UpdateProgressSnapshot progress)
        {
            float fraction = (float)Math.Max(0d, Math.Min(1d, progress.Fraction));
            float thickness = 12f;
            float inset = 0.5f + thickness / 2f;
            RectangleF frame = new RectangleF(inset, inset, w - inset * 2f, h - inset * 2f);
            using (GraphicsPath path = PanelTheme.RoundPath(frame, 12f))
            {
                using (Pen track = new Pen(Color.FromArgb(226, 232, 240), thickness))
                {
                    track.LineJoin = LineJoin.Round;
                    g.DrawPath(track, path);
                }
                if (fraction > 0.001f)
                {
                    using (Pen fill = new Pen(PanelTheme.Accent, thickness))
                    {
                        fill.LineJoin = LineJoin.Round;
                        fill.StartCap = LineCap.Round;
                        fill.EndCap = LineCap.Round;
                        GraphicsState saved = g.Save();
                        try
                        {
                            using (GraphicsPath clip = new GraphicsPath())
                            {
                                clip.AddRectangle(new RectangleF(card.X, card.Y, w * fraction, h));
                                g.SetClip(clip, CombineMode.Intersect);
                                g.DrawPath(fill, path);
                            }
                        }
                        finally { g.Restore(saved); }
                    }
                }
            }

            int percent = (int)Math.Floor(fraction * 100f);
            PanelTheme.DrawText(g, percent.ToString() + "%", PanelTheme.GetFont(29f, FontStyle.Bold), PanelTheme.Accent,
                24f, 28f, w - 48f, 38f, StringAlignment.Center, StringAlignment.Center);
            string title = "正在更新桌面转盘" + (string.IsNullOrEmpty(progress.Version) ? "" : " v" + progress.Version);
            PanelTheme.DrawText(g, title, PanelTheme.GetFont(13f, FontStyle.Bold), PanelTheme.TextPrimary,
                24f, 68f, w - 48f, 20f, StringAlignment.Center, StringAlignment.Center, false, true);
            string detail;
            if (!string.IsNullOrEmpty(progress.Phase) && progress.Phase.StartsWith("正在下载", StringComparison.Ordinal))
            {
                if (progress.BytesTotal > 0)
                    detail = "已下载 " + UpdateProgress.FormatBytes(progress.BytesReceived) + " / " + UpdateProgress.FormatBytes(progress.BytesTotal);
                else if (progress.BytesReceived > 0)
                    detail = "已下载 " + UpdateProgress.FormatBytes(progress.BytesReceived);
                else
                    detail = "正在连接下载服务器…";
            }
            else detail = string.IsNullOrEmpty(progress.Phase) ? "请稍候…" : progress.Phase;
            PanelTheme.DrawText(g, detail, PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary,
                24f, 90f, w - 48f, 22f, StringAlignment.Center, StringAlignment.Center, false, true);
        }
    }
}
