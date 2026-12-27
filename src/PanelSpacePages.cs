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
        private readonly SettingCard _quickGrabCard;
        private readonly SettingCard _quickPinCard;
        private readonly PillButton[] _grabButtons;
        private readonly PillButton _pinShortcutButton;
        private bool _capturingGrabKey;
        private bool _capturingShortcut;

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
            _quickGrabCard = new SettingCard("快捷抓取 · 右键",
                "转盘打开后将鼠标停在文件或文件夹上，按住选定的鼠标键或按键即可直接拖出。只响应右键、中键、侧键或键盘，不占用左键。",
                GlyphKind.ShortcutArrow, Color.FromArgb(14, 116, 144), Color.FromArgb(236, 254, 255));
            _quickPinCard = new SettingCard("快捷固定 · Ctrl+B",
                "在转盘空间里将鼠标停在文件或文件夹上，按此快捷键固定到外圈，再按一次取消。",
                GlyphKind.Sparkle, Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255));
            _grabButtons = new PillButton[]
            {
                new PillButton("鼠标右键", PillButtonStyle.Primary),
                new PillButton("鼠标中键", PillButtonStyle.Secondary),
                new PillButton("侧键 X1", PillButtonStyle.Secondary),
                new PillButton("侧键 X2", PillButtonStyle.Secondary),
                new PillButton("键盘按键", PillButtonStyle.Secondary)
            };
            _pinShortcutButton = new PillButton("录制快捷键", PillButtonStyle.Secondary);

            Controls.Add(_advancedCard);
            Controls.Add(_browserBar);
            Controls.Add(_pinsCard);
            Controls.Add(_quickGrabCard);
            Controls.AddRange(_grabButtons);
            Controls.Add(_quickPinCard);
            Controls.Add(_pinShortcutButton);

            _quickGrabCard.Toggle.CheckedChanged += delegate
            {
                AppSettings.SetQuickGrabEnabled(_quickGrabCard.Toggle.Checked);
                if (_notify != null) _notify(_quickGrabCard.Toggle.Checked ? "已开启快捷抓取：在转盘空间里按住选定鼠标键拖出文件。" : "已关闭快捷抓取。", true);
            };
            for (int i = 0; i < _grabButtons.Length; i++)
            {
                int index = i;
                _grabButtons[i].Click += delegate
                {
                    if (index == 4) BeginGrabKeyCapture();
                    else SetGrabButton(index + 1);
                };
                _grabButtons[i].KeyDown += OnGrabButtonKeyDown;
                _grabButtons[i].LostFocus += delegate { if (_capturingGrabKey) { _capturingGrabKey = false; RefreshGrabButtons(); } };
            }
            _quickPinCard.Toggle.CheckedChanged += delegate
            {
                AppSettings.SetQuickPinEnabled(_quickPinCard.Toggle.Checked);
                string shortcut = AppSettings.GetQuickPinShortcut();
                if (_notify != null) _notify(_quickPinCard.Toggle.Checked ? "已开启快捷固定：在转盘空间悬停文件后按 " + shortcut + " 即可固定或取消。" : "已关闭 " + shortcut + " 快捷固定。", true);
            };
            _pinShortcutButton.Click += delegate
            {
                if (_capturingShortcut) { _capturingShortcut = false; RefreshShortcutUi(); return; }
                _capturingShortcut = true;
                _pinShortcutButton.Text = "请按下新快捷键…";
                _pinShortcutButton.Focus();
            };
            _pinShortcutButton.KeyDown += OnPinShortcutKeyDown;
            _pinShortcutButton.LostFocus += delegate { if (_capturingShortcut) { _capturingShortcut = false; RefreshShortcutUi(); } };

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
                _quickGrabCard.Toggle.Checked = AppSettings.IsQuickGrabEnabled();
                _quickPinCard.Toggle.Checked = AppSettings.IsQuickPinEnabled();
                _capturingGrabKey = false;
                _capturingShortcut = false;
                RefreshGrabButtons();
                RefreshShortcutUi();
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
                int extraY = pinsY + pinsH + PanelTheme.P(20);
                _quickGrabCard.SetBounds(x, extraY, w, PanelTheme.P(92));
                int grabButtonY = extraY + PanelTheme.P(96);
                int buttonW = PanelTheme.P(98);
                int buttonGap = PanelTheme.P(8);
                int startX = x + PanelTheme.P(54);
                for (int i = 0; i < _grabButtons.Length; i++)
                    _grabButtons[i].SetBounds(startX + i * (buttonW + buttonGap), grabButtonY, buttonW, PanelTheme.P(34));
                int pinY = grabButtonY + PanelTheme.P(58);
                _quickPinCard.SetBounds(x, pinY, w, PanelTheme.P(92));
                int shortcutY = pinY + PanelTheme.P(104);
                _pinShortcutButton.SetBounds(startX, shortcutY, PanelTheme.P(190), PanelTheme.P(34));
                AutoScrollMinSize = new Size(0, shortcutY + PanelTheme.P(34) + PanelTheme.P(24));
            }
        }

        private void SetGrabButton(int button)
        {
            AppSettings.SetQuickGrabButton(button);
            _capturingGrabKey = false;
            RefreshGrabButtons();
            if (_notify != null) _notify("快捷抓取已设置为" + (button == 1 ? "鼠标右键" : button == 2 ? "鼠标中键" : button == 3 ? "侧键 X1" : "侧键 X2") + "；仅在转盘打开时生效，不会改变左右键同时按住的转盘空间激活。", true);
        }

        private void BeginGrabKeyCapture()
        {
            _capturingGrabKey = true;
            _capturingShortcut = false;
            _grabButtons[4].Text = "请按键…";
            _grabButtons[4].Focus();
            if (_notify != null) _notify("请按下一个键盘按键作为快捷抓取键（Esc 取消）；转盘打开后可用它直接抓取文件。", true);
        }

        private void OnGrabButtonKeyDown(object sender, KeyEventArgs e)
        {
            if (!_capturingGrabKey) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            Keys code = e.KeyCode & Keys.KeyCode;
            if (code == Keys.Escape) { _capturingGrabKey = false; RefreshGrabButtons(); return; }
            if (QuickInputBinding.IsModifierKey(code)) return;
            _capturingGrabKey = false;
            AppSettings.SetQuickGrabKeyboard((int)code);
            RefreshGrabButtons();
            if (_notify != null) _notify("快捷抓取已设置为键盘" + QuickInputBinding.GrabKeyName((int)code).Replace("按键 ", "「按键 ") + "」；仅在转盘打开时生效。", true);
        }

        private void OnPinShortcutKeyDown(object sender, KeyEventArgs e)
        {
            if (!_capturingShortcut) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            Keys code = e.KeyCode & Keys.KeyCode;
            if (code == Keys.Escape) { _capturingShortcut = false; RefreshShortcutUi(); return; }
            if (QuickInputBinding.IsModifierKey(code)) return;
            bool functionKey = code >= Keys.F1 && code <= Keys.F24;
            if (!e.Control && !e.Alt && !e.Shift && !functionKey)
            {
                if (_notify != null) _notify("请同时按住 Ctrl、Alt 或 Shift 再按一个键；也可以使用 F1～F24。Esc 取消。", false);
                return;
            }
            string shortcut = QuickInputBinding.FormatShortcut(code, e.Control, e.Alt, e.Shift, false);
            AppSettings.SetQuickPinShortcut(shortcut);
            _capturingShortcut = false;
            RefreshShortcutUi();
            if (_notify != null) _notify("快捷固定已改为 " + shortcut + (_quickPinCard.Toggle.Checked ? "；在转盘空间悬停文件时按下即可固定或取消。" : "；开启「快捷固定」后生效。"), true);
        }

        private void RefreshGrabButtons()
        {
            int selected = _capturingGrabKey ? -1 : AppSettings.GetQuickGrabButton();
            for (int i = 0; i < 4; i++)
                _grabButtons[i].Style = selected == i + 1 ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
            _grabButtons[4].Style = selected == 0 ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
            if (_capturingGrabKey) _grabButtons[4].Text = "请按键…";
            else if (selected == 0) _grabButtons[4].Text = QuickInputBinding.GrabKeyName(AppSettings.GetQuickGrabKey());
            else _grabButtons[4].Text = "键盘按键";
            string title = selected == 0 ? "快捷抓取 · " + QuickInputBinding.GrabKeyName(AppSettings.GetQuickGrabKey()) : "快捷抓取 · " + (selected == 4 ? "侧键 X2" : selected == 3 ? "侧键 X1" : selected == 2 ? "鼠标中键" : "鼠标右键");
            if (!string.Equals(_quickGrabCard.Title, title, StringComparison.Ordinal)) { _quickGrabCard.Title = title; _quickGrabCard.Invalidate(); }
        }

        private void RefreshShortcutUi()
        {
            string shortcut = AppSettings.GetQuickPinShortcut();
            _pinShortcutButton.Text = _capturingShortcut ? "请按下新快捷键…" : "录制快捷键 · " + shortcut;
            string title = "快捷固定 · " + shortcut;
            string subtitle = "在转盘空间里将鼠标停在文件或文件夹上，按 " + shortcut + " 固定到外圈，再按一次取消。";
            if (!string.Equals(_quickPinCard.Title, title, StringComparison.Ordinal) || !string.Equals(_quickPinCard.Subtitle, subtitle, StringComparison.Ordinal))
            {
                _quickPinCard.Title = title;
                _quickPinCard.Subtitle = subtitle;
                _quickPinCard.Invalidate();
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
            _backgroundNote = new SectionLabel("在左侧「灰幕特效」中切换背景，或到「特效商店」下载更多特效。", "", true);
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
