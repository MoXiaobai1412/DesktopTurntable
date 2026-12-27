using System;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>General settings: gesture master switches, startup and all application update controls.</summary>
    internal sealed class GeneralSettingsPage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly SettingCard _wheelCard;
        private readonly SettingCard _spaceCard;
        private readonly SettingCard _startupCard;
        private readonly SliderCard _sensitivityCard;
        private readonly ChoiceCard _appearance;
        private readonly SectionLabel _updateCaption;
        private readonly UpdateHubPage _updates;

        public GeneralSettingsPage(WheelController controller, Action<string, bool> notify, Func<bool, bool> applyArrows, Action refreshAll)
        {
            _controller = controller;
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;

            _wheelCard = new SettingCard("长按转盘", "在桌面文件夹上按住鼠标左键，等待约 0.5 秒展开转盘。",
                GlyphKind.Wheel, Color.FromArgb(37, 99, 235), Color.FromArgb(219, 234, 254));
            _spaceCard = new SettingCard("转盘空间", "在桌面空白处长按打开常用项转盘。关闭后左侧转盘空间入口隐藏。",
                GlyphKind.Sparkle, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _startupCard = new SettingCard("开机自动启动", "登录 Windows 后自动运行桌面转盘，无需手动打开。",
                GlyphKind.Startup, Color.FromArgb(217, 119, 6), Color.FromArgb(254, 243, 199));
            _sensitivityCard = new SliderCard("长按响应时间", "设置按住鼠标后展开转盘的等待时间。",
                GlyphKind.Clock, Color.FromArgb(180, 83, 9), Color.FromArgb(254, 243, 199),
                AppSettings.MinPressDelayMs, AppSettings.MaxPressDelayMs, 10, AppSettings.GetPressDelayMs(),
                delegate(int ms)
                {
                    if (ms >= 1000) return (ms / 1000.0).ToString("0.00") + " 秒";
                    return ms + " 毫秒";
                });
            _appearance = new ChoiceCard("控制面板外观", "选择控制面板的背景和侧栏配色。",
                GlyphKind.Backdrop, PanelTheme.Accent, PanelTheme.AccentSoft,
                new string[] { "Windows 原生", "经典", "海蓝", "暮紫" }, new int[] { 0, 1, 2, 3 });
            _appearance.SelectionChanged += delegate
            {
                AppSettings.SetPanelAppearance(_appearance.SelectedValue);
                ControlPanelForm panel = FindForm() as ControlPanelForm;
                if (panel != null) panel.ApplyAppearance(_appearance.SelectedValue);
            };
            Controls.Add(_appearance);
            _updateCaption = new SectionLabel("应用更新", "检查 GitHub 正式发行版 · SHA-256 校验", false);
            _updates = new UpdateHubPage(controller, notify, refreshAll);
            _updates.AutoScroll = false;

            Controls.Add(_wheelCard);
            Controls.Add(_spaceCard);
            Controls.Add(_startupCard);
            Controls.Add(_sensitivityCard);
            Controls.Add(_updateCaption);
            Controls.Add(_updates);

            _wheelCard.Toggle.CheckedChanged += delegate
            {
                bool next = _wheelCard.Toggle.Checked;
                AppSettings.SetEnabled(next);
                try { _controller.SetEnabled(next); } catch (Exception ex) { AppLog.Error("SetEnabled from panel failed", ex); }
                _notify(next ? "已启用长按转盘。" : "已暂停长按转盘，可随时在这里重新启用。", true);
                if (_refreshAll != null) _refreshAll();
            };
            _spaceCard.Toggle.CheckedChanged += delegate
            {
                bool next = _spaceCard.Toggle.Checked;
                AppSettings.SetSpaceEnabled(next);
                _notify(next ? "已开启转盘空间，左侧“转盘空间”设置已显示。" : "已关闭转盘空间，左侧“转盘空间”入口已隐藏。", true);
                if (_refreshAll != null) _refreshAll();
            };
            _startupCard.Toggle.CheckedChanged += delegate
            {
                bool next = _startupCard.Toggle.Checked;
                AppSettings.SetAutoStart(next);
                bool actual = AppSettings.IsAutoStart();
                _notify(actual ? "已设置为开机自动启动。" : "已取消开机自动启动。", actual == next);
                if (_refreshAll != null) _refreshAll();
            };
            _sensitivityCard.ValueChanged += delegate
            {
                AppSettings.SetPressDelayMs(_sensitivityCard.Value);
                if (_notify != null)
                    _notify("长按响应时间已调整为 " + (_sensitivityCard.Value / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " 秒，立即生效。", true);
                if (_refreshAll != null) _refreshAll();
            };
        }

        public void RefreshState()
        {
            using (PanelScrollLayout.Begin(this))
            {
                _appearance.SelectedValue = AppSettings.GetPanelAppearance();
                _wheelCard.Toggle.Checked = AppSettings.IsEnabled();
                _spaceCard.Toggle.Checked = AppSettings.IsSpaceEnabled();
                _startupCard.Toggle.Checked = AppSettings.IsAutoStart();
                _sensitivityCard.Value = AppSettings.GetPressDelayMs();
                string delay = (AppSettings.GetPressDelayMs() / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                string wheelSub = "在桌面文件夹上按住鼠标左键约 " + delay + " 秒展开转盘。";
                if (!string.Equals(_wheelCard.Subtitle, wheelSub, StringComparison.Ordinal)) { _wheelCard.Subtitle = wheelSub; _wheelCard.Invalidate(); }
                string spaceSub = AppSettings.IsAdvancedSpaceEnabled()
                ? "空白处长按，或高级模式下左右键同按。关闭后隐藏入口。"
                : "空白处长按打开常用项转盘。关闭后隐藏左侧入口。";
                if (!string.Equals(_spaceCard.Subtitle, spaceSub, StringComparison.Ordinal)) { _spaceCard.Subtitle = spaceSub; _spaceCard.Invalidate(); }
                if (_updates != null) _updates.RefreshState();
                ArrangeChildren();
            }
        }

        /// <summary>Triggered by clicking the version pill at the bottom-left of the sidebar.</summary>
        public void CheckForUpdatesNow()
        {
            if (_updates != null) _updates.CheckForUpdatesNow();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeChildren(); }

        private void ArrangeChildren()
        {
            if (_wheelCard == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int cardH = PanelTheme.P(66);
                int step = cardH + PanelTheme.P(3);
                _wheelCard.SetBounds(x, 0, w, cardH);
                _spaceCard.SetBounds(x, step, w, cardH);
                _startupCard.SetBounds(x, step * 2, w, cardH);
                _sensitivityCard.SetBounds(x, step * 3, w, w >= PanelTheme.P(640) ? cardH : PanelTheme.P(106));
                _appearance.SetBounds(x, _sensitivityCard.Bottom + PanelTheme.P(3), w, PanelTheme.P(78));
                int captionY = _appearance.Bottom + PanelTheme.P(18);
                _updateCaption.SetBounds(x, captionY, w, PanelTheme.P(20));
                int updTop = captionY + PanelTheme.P(20) + PanelTheme.P(6);
                // UpdateHubPage paints its own 24px inner gutter; give it the full page width so its
                // cards line up exactly with the general setting cards above.
                _updates.SetBounds(0, updTop, ClientSize.Width, PanelTheme.P(322));
                int updH = _updates.AutoScrollMinSize.Height;
                if (updH < PanelTheme.P(200)) updH = PanelTheme.P(322);
                _updates.Height = updH;
                int bottom = updTop + updH;
                AutoScrollMinSize = new Size(0, bottom);
            }
        }
    }
}
