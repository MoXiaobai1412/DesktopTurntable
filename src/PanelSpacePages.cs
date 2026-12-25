using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>转盘空间 · 设置: advanced mode and URL browser. Long-press delay lives in General settings.</summary>
    internal sealed class SpaceSettingsPage : Panel
    {
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly SettingCard _advancedCard;
        private readonly BrowserSettingBar _browserBar;
        private readonly PinsEditorCard _pinsCard;

        public SpaceSettingsPage(Action<string, bool> notify, Action refreshAll)
        {
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _advancedCard = new SettingCard("高级模式 · 任意页面长按", "同时按住左右键达到响应时间即可进入转盘空间；松右键不退出，只有松左键才退出。",
                GlyphKind.Power, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _browserBar = new BrowserSettingBar();
            _pinsCard = new PinsEditorCard();
            _pinsCard.SetShowBrowserBar(false);
            _pinsCard.Notify += delegate(string m, bool ok) { if (_notify != null) _notify(m, ok); };
            _pinsCard.PinsChanged += delegate { if (_refreshAll != null) _refreshAll(); };

            Controls.Add(_advancedCard);
            Controls.Add(_browserBar);
            Controls.Add(_pinsCard);

            _advancedCard.Toggle.CheckedChanged += delegate
            {
                bool next = _advancedCard.Toggle.Checked;
                AppSettings.SetAdvancedSpaceEnabled(next);
                // Game mode only applies to advanced mode; leaving it on while advanced is off would be confusing.
                if (!next) AppSettings.SetGameModeOn(false);
                if (_notify != null)
                    _notify(next ? "已开启高级模式：在任意页面同时按住左右键，达到响应时间即可进入转盘空间。" :
                        "已关闭高级模式；桌面空白处长按仍可用，转盘空间第二圈「设置」中不再显示游戏模式。", true);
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
            using (PanelScrollLayout.Begin(this))
            {
                _advancedCard.Toggle.Checked = AppSettings.IsAdvancedSpaceEnabled();
                bool game = AppSettings.IsGameModeOn();
                string advancedSub = AppSettings.IsAdvancedSpaceEnabled()
                    ? (game ? "高级模式当前被「游戏模式」暂停：在转盘空间第二圈「设置」中关闭游戏模式即可恢复。" :
                        "同时按住左右键达到响应时间即可进入转盘空间；松右键不退出，只有松左键才退出。")
                    : "同时按住左右键达到响应时间即可进入转盘空间；关闭后转盘空间第二圈「设置」中不显示游戏模式。";
                if (!string.Equals(_advancedCard.Subtitle, advancedSub, StringComparison.Ordinal))
                {
                    _advancedCard.Subtitle = advancedSub;
                    _advancedCard.Invalidate();
                }
                _browserBar.BrowserPath = AppSettings.GetPreferredBrowser();
                ArrangeChildren();
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeChildren(); }

        private void ArrangeChildren()
        {
            if (_advancedCard == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int top = PanelTheme.P(2);
                int gap = PanelTheme.P(14);
                _advancedCard.SetBounds(x, top, w, PanelTheme.P(96));
                int barY = top + PanelTheme.P(96) + PanelTheme.P(14);
                _browserBar.SetBounds(x, barY, w, PanelTheme.P(58));
                int pinsY = barY + PanelTheme.P(58) + gap;
                int count = SpacePins.Normalize(SpacePins.Load()).Count;
                int pinsH = PanelTheme.P(64 + count * 56 + 22);
                if (pinsH < PanelTheme.P(230)) pinsH = PanelTheme.P(230);
                _pinsCard.SetBounds(x, pinsY, w, pinsH);
                AutoScrollMinSize = new Size(0, pinsY + pinsH + PanelTheme.P(18));
            }
        }

        public void ReloadPinsFromDisk()
        {
            _pinsCard.ReloadFromDisk();
            ArrangeChildren();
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
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int count = SpacePins.Normalize(SpacePins.Load()).Count;
                int h = PanelTheme.P(64 + count * 56 + 22);
                if (h < PanelTheme.P(230)) h = PanelTheme.P(230);
                _pinsCard.SetBounds(x, PanelTheme.P(2), w, h);
                AutoScrollMinSize = new Size(0, PanelTheme.P(2) + h + PanelTheme.P(16));
            }
        }
    }

    /// <summary>外观与灰幕 · 视图设置: arrows, wheel outline/names/layout and backdrop tuning.</summary>
    internal sealed class AppearanceSettingsPage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Func<bool, bool> _applyArrows;
        private readonly SettingCard _arrowsCard;
        private readonly SectionLabel _wheelCaption;
        private readonly ChoiceCard _shapeCard;
        private readonly ChoiceCard _labelsCard;
        private readonly WheelGeometryCard _geometryCard;
        private readonly SectionLabel _tuningCaption;
        private readonly SettingCard _blurCard;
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
            _wheelCaption = new SectionLabel("转盘外观", "图标形状、名称与圆环布局 · 即时生效并自动保存", false);
            _shapeCard = new ChoiceCard("图标边框形状", "默认圆形；也可选择圆角方形、方形或菱形，图标会自动适配。",
                GlyphKind.Overview, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255),
                new string[] { "圆形", "圆角方形", "方形", "菱形" }, new int[] { 0, 1, 2, 3 });
            _labelsCard = new ChoiceCard("图标名称显示", "选择每个图标下方名称的显示时机，或仅显示图标让转盘更简洁。",
                GlyphKind.Wheel, Color.FromArgb(14, 116, 144), Color.FromArgb(236, 254, 255),
                new string[] { "始终显示", "悬停显示", "仅显示图标" }, new int[] { 0, 1, 2 });
            _geometryCard = new WheelGeometryCard();
            _tuningCaption = new SectionLabel("灰幕外观", "拖动滑块即可调节 · 即时生效并自动保存", false);
            _blurCard = new SettingCard("背景模糊", "开启后进入灰幕时，桌面背景会呈毛玻璃效果；强度可在下方「模糊度」中调节。",
                GlyphKind.Backdrop, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _tuningCard = new BackdropSettingsCard();
            _backgroundNote = new SectionLabel("灰幕背景特效的挑选、下载与管理，请前往左侧「外观与灰幕 → 灰幕背景」。", "", true);
            Controls.Add(_arrowsCard);
            Controls.Add(_wheelCaption);
            Controls.Add(_shapeCard);
            Controls.Add(_labelsCard);
            Controls.Add(_geometryCard);
            Controls.Add(_tuningCaption);
            Controls.Add(_blurCard);
            Controls.Add(_tuningCard);
            Controls.Add(_backgroundNote);
            _arrowsCard.Toggle.CheckedChanged += delegate
            {
                if (_applyArrows != null) _applyArrows(_arrowsCard.Toggle.Checked);
            };
            _shapeCard.SelectionChanged += delegate
            {
                int shape = _shapeCard.SelectedValue;
                AppSettings.SetWheelIconShape(shape);
                string[] names = { "圆形", "圆角方形", "方形", "菱形" };
                ApplyViewChange("图标边框已切换为" + names[shape] + "。");
            };
            _labelsCard.SelectionChanged += delegate
            {
                int mode = _labelsCard.SelectedValue;
                AppSettings.SetWheelLabelMode(mode);
                string message = mode == 0 ? "图标名称已设为始终显示。" : (mode == 1 ? "图标名称已设为仅悬停显示。" : "图标名称已隐藏，仅显示图标。");
                ApplyViewChange(message);
            };
            _geometryCard.ValueChanged += delegate(string key, int value)
            {
                string message = null;
                if (key == "size") message = "图标大小已调整为 " + value + "%。";
                else if (key == "ringspacing") message = "环形间距已调整为 " + value + "%。";
                else if (key == "innerspacing") message = "层间半径已调整为 " + value + "%。";
                ApplyViewChange(message);
            };
            _blurCard.Toggle.CheckedChanged += delegate
            {
                bool enabled = _blurCard.Toggle.Checked;
                AppSettings.SetBackdropBlurEnabled(enabled);
                ApplyViewChange(enabled ? "已开启背景模糊：进入灰幕时桌面背景将呈毛玻璃效果。" : "已关闭背景模糊。");
            };
            _tuningCard.ValueChanged += delegate(string key, int value)
            {
                string message = null;
                if (key == "opacity") message = "灰幕不透明度已调整为 " + value + "%。";
                else if (key == "brightness") message = "灰幕亮度已调整为 " + value + "%。";
                else if (key == "blur") message = AppSettings.IsBackdropBlurEnabled()
                    ? "背景模糊度已调整为 " + value + " 像素。"
                    : "背景模糊已关闭；模糊度已预设为 " + value + " 像素。";
                else if (key == "fadein") message = "灰幕出现渐变已调整为 " + value + " 毫秒。";
                else if (key == "fadeout") message = "灰幕消失渐变已调整为 " + value + " 毫秒。";
                ApplyViewChange(message);
            };
        }

        private void ApplyViewChange(string message)
        {
            try { if (_controller != null) _controller.ReloadBackdropSettings(); } catch (Exception ex) { AppLog.Error("Reload view settings failed", ex); }
            if (_notify != null && message != null) _notify(message, true);
        }

        public void RefreshState()
        {
            using (PanelScrollLayout.Begin(this))
            {
                _arrowsCard.Toggle.Checked = AppSettings.IsShortcutArrowsHidden();
                _shapeCard.SelectedValue = AppSettings.GetWheelIconShape();
                _labelsCard.SelectedValue = AppSettings.GetWheelLabelMode();
                _geometryCard.RefreshFromSettings();
                _blurCard.Toggle.Checked = AppSettings.IsBackdropBlurEnabled();
                _tuningCard.RefreshFromSettings();
                ArrangeChildren();
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeChildren(); }

        private void ArrangeChildren()
        {
            if (_arrowsCard == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int y = PanelTheme.P(2);
                _arrowsCard.SetBounds(x, y, w, PanelTheme.P(92));
                y += PanelTheme.P(92) + PanelTheme.P(14);
                _wheelCaption.SetBounds(x, y, w, PanelTheme.P(20));
                y += PanelTheme.P(25);
                _shapeCard.SetBounds(x, y, w, PanelTheme.P(104));
                y += PanelTheme.P(104) + PanelTheme.P(10);
                _labelsCard.SetBounds(x, y, w, PanelTheme.P(104));
                y += PanelTheme.P(104) + PanelTheme.P(12);
                _geometryCard.SetBounds(x, y, w, PanelTheme.P(130));
                y += PanelTheme.P(130) + PanelTheme.P(16);
                _tuningCaption.SetBounds(x, y, w, PanelTheme.P(20));
                y += PanelTheme.P(25);
                _blurCard.SetBounds(x, y, w, PanelTheme.P(92));
                y += PanelTheme.P(92) + PanelTheme.P(10);
                _tuningCard.SetBounds(x, y, w, PanelTheme.P(186));
                y += PanelTheme.P(186) + PanelTheme.P(8);
                _backgroundNote.SetBounds(x, y, w, PanelTheme.P(24));
                y += PanelTheme.P(24) + PanelTheme.P(18);
                AutoScrollMinSize = new Size(0, y);
            }
        }
    }
}
