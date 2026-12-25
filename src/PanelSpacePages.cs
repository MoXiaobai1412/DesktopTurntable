using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>转盘空间 · 设置: delay, advanced mode and URL browser.</summary>
    internal sealed class SpaceSettingsPage : Panel
    {
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly SliderCard _sensitivityCard;
        private readonly SettingCard _advancedCard;
        private readonly BrowserSettingBar _browserBar;

        public SpaceSettingsPage(Action<string, bool> notify, Action refreshAll)
        {
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _sensitivityCard = new SliderCard("长按响应时间", "按住桌面文件夹、空白处或高级模式下双键后，等待多久展开转盘。",
                GlyphKind.Clock, Color.FromArgb(180, 83, 9), Color.FromArgb(254, 243, 199),
                AppSettings.MinPressDelayMs, AppSettings.MaxPressDelayMs, 10, AppSettings.GetPressDelayMs(),
                delegate(int ms)
                {
                    if (ms >= 1000) return (ms / 1000.0).ToString("0.00") + " 秒";
                    return ms + " 毫秒";
                });
            _advancedCard = new SettingCard("高级模式 · 任意页面长按", "同时按住左右键达到响应时间即可进入转盘空间；松右键不退出，只有松左键才退出。",
                GlyphKind.Power, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _browserBar = new BrowserSettingBar();

            Controls.Add(_sensitivityCard);
            Controls.Add(_advancedCard);
            Controls.Add(_browserBar);

            _sensitivityCard.ValueChanged += delegate
            {
                AppSettings.SetPressDelayMs(_sensitivityCard.Value);
                if (_notify != null)
                    _notify("长按响应时间已调整为 " + (_sensitivityCard.Value / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " 秒，立即生效。", true);
                if (_refreshAll != null) _refreshAll();
            };
            _advancedCard.Toggle.CheckedChanged += delegate
            {
                bool next = _advancedCard.Toggle.Checked;
                AppSettings.SetAdvancedSpaceEnabled(next);
                // Game mode only applies to advanced mode; leaving it on while advanced is off would be confusing.
                if (!next) AppSettings.SetGameModeOn(false);
                if (_notify != null)
                    _notify(next ? "已开启高级模式：在任意页面同时按住左右键，达到响应时间即可进入转盘空间。" :
                        "已关闭高级模式；桌面空白处长按仍可用，转盘设置中不再显示游戏模式。", true);
                if (_refreshAll != null) _refreshAll();
            };
            _browserBar.DefaultRequested += delegate
            {
                AppSettings.SetPreferredBrowser("");
                _browserBar.BrowserPath = "";
                if (_notify != null) _notify("已改为使用系统默认浏览器打开网址。", true);
            };
            _browserBar.ChooseRequested += delegate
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
                    _browserBar.BrowserPath = AppSettings.GetPreferredBrowser();
                    if (_notify != null) _notify("已设置使用「" + Path.GetFileName(chosen) + "」打开网址。", true);
                }
            };
        }

        public void RefreshState()
        {
            _sensitivityCard.Value = AppSettings.GetPressDelayMs();
            _advancedCard.Toggle.Checked = AppSettings.IsAdvancedSpaceEnabled();
            bool game = AppSettings.IsGameModeOn();
            string advancedSub = AppSettings.IsAdvancedSpaceEnabled()
                ? (game ? "高级模式当前被「游戏模式」暂停：在转盘设置第二层关闭游戏模式即可恢复。" :
                    "同时按住左右键达到响应时间即可进入转盘空间；松右键不退出，只有松左键才退出。")
                : "同时按住左右键达到响应时间即可进入转盘空间；关闭后转盘设置中不显示游戏模式。";
            if (!string.Equals(_advancedCard.Subtitle, advancedSub, StringComparison.Ordinal))
            {
                _advancedCard.Subtitle = advancedSub;
                _advancedCard.Invalidate();
            }
            _browserBar.BrowserPath = AppSettings.GetPreferredBrowser();
            ArrangeChildren();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeChildren(); }

        private void ArrangeChildren()
        {
            if (_sensitivityCard == null) return;
            int x = PanelTheme.P(24);
            int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
            int top = PanelTheme.P(2);
            int gap = PanelTheme.P(14);
            _sensitivityCard.SetBounds(x, top, w, PanelTheme.P(112));
            _advancedCard.SetBounds(x, top + PanelTheme.P(112) + gap, w, PanelTheme.P(96));
            int barY = top + PanelTheme.P(112) + gap + PanelTheme.P(96) + PanelTheme.P(14);
            _browserBar.SetBounds(x, barY, w, PanelTheme.P(58));
            AutoScrollMinSize = new Size(0, barY + PanelTheme.P(58) + PanelTheme.P(18));
        }
    }

    /// <summary>转盘空间 · 常用项: the six first-ring pins editor.</summary>
    internal sealed class SpacePinsHostPage : Panel
    {
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly PinsEditorCard _pinsCard;

        public SpacePinsHostPage(Action<string, bool> notify, Action refreshAll)
        {
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _pinsCard = new PinsEditorCard();
            _pinsCard.SetShowBrowserBar(false);
            _pinsCard.Notify += delegate(string m, bool ok) { if (_notify != null) _notify(m, ok); };
            _pinsCard.PinsChanged += delegate { if (_refreshAll != null) _refreshAll(); };
            Controls.Add(_pinsCard);
        }

        public void ReloadFromDisk()
        {
            _pinsCard.ReloadFromDisk();
            ArrangeChildren();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeChildren(); }

        private void ArrangeChildren()
        {
            if (_pinsCard == null) return;
            int x = PanelTheme.P(24);
            int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
            int count = SpacePins.Normalize(SpacePins.Load()).Count;
            int h = PanelTheme.P(64 + count * 56 + 22);
            if (h < PanelTheme.P(230)) h = PanelTheme.P(230);
            _pinsCard.SetBounds(x, PanelTheme.P(2), w, h);
            AutoScrollMinSize = new Size(0, PanelTheme.P(2) + h + PanelTheme.P(16));
        }
    }

    /// <summary>外观与灰幕 · 设置: shell appearance switch.</summary>
    internal sealed class AppearanceSettingsPage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Func<bool, bool> _applyArrows;
        private readonly SettingCard _arrowsCard;
        private readonly SectionLabel _tuningCaption;
        private readonly BackdropSettingsCard _tuningCard;
        private readonly SectionLabel _backgroundNote;

        public AppearanceSettingsPage(WheelController controller, Action<string, bool> notify, Action refreshAll, Func<bool, bool> applyArrows)
        {
            _controller = controller;
            _notify = notify;
            _applyArrows = applyArrows;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _arrowsCard = new SettingCard("隐藏快捷方式小箭头", "隐藏桌面、开始菜单和转盘快捷方式的小箭头；切换时会重启资源管理器（已打开的文件窗口会关闭）。",
                GlyphKind.ShortcutArrow, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _tuningCaption = new SectionLabel("灰幕外观", "拖动滑块即可调节 · 即时生效并自动保存", false);
            _tuningCard = new BackdropSettingsCard();
            _backgroundNote = new SectionLabel("灰幕背景特效的挑选、下载与管理，请前往左侧「外观与灰幕 → 灰幕背景」。", "", true);
            Controls.Add(_arrowsCard);
            Controls.Add(_tuningCaption);
            Controls.Add(_tuningCard);
            Controls.Add(_backgroundNote);
            _arrowsCard.Toggle.CheckedChanged += delegate
            {
                if (_applyArrows != null) _applyArrows(_arrowsCard.Toggle.Checked);
            };
            _tuningCard.ValueChanged += delegate(string key, int value)
            {
                try { if (_controller != null) _controller.ReloadBackdropSettings(); } catch (Exception ex) { AppLog.Error("Reload backdrop tuning failed", ex); }
                if (_notify == null) return;
                if (key == "opacity") _notify("灰幕透明度已调整为 " + value + "%。", true);
                else if (key == "brightness") _notify("灰幕亮度已调整为 " + value + "%。", true);
                else if (key == "fadein") _notify("灰幕出现渐变已调整为 " + value + " 毫秒。", true);
                else if (key == "fadeout") _notify("灰幕消失渐变已调整为 " + value + " 毫秒。", true);
            };
        }

        public void RefreshState()
        {
            _arrowsCard.Toggle.Checked = AppSettings.IsShortcutArrowsHidden();
            _tuningCard.RefreshFromSettings();
            ArrangeChildren();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeChildren(); }

        private void ArrangeChildren()
        {
            if (_arrowsCard == null) return;
            int x = PanelTheme.P(24);
            int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
            _arrowsCard.SetBounds(x, PanelTheme.P(2), w, PanelTheme.P(92));
            int captionY = PanelTheme.P(108);
            _tuningCaption.SetBounds(x, captionY, w, PanelTheme.P(20));
            int tuningY = captionY + PanelTheme.P(25);
            _tuningCard.SetBounds(x, tuningY, w, PanelTheme.P(130));
            _backgroundNote.SetBounds(x, tuningY + PanelTheme.P(130) + PanelTheme.P(8), w, PanelTheme.P(24));
            AutoScrollMinSize = new Size(0, tuningY + PanelTheme.P(130) + PanelTheme.P(42));
        }
    }
}
