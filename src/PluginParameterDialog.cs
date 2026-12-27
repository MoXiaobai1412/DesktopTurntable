using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Editor for plugin-declared settings. Secret fields are masked by default and can be revealed
    /// temporarily; required fields are checked before anything is written to disk.
    /// </summary>
    internal sealed class PluginParameterDialog : Form
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private const int DialogWidth = 620;
        private const int DialogBottomPad = 24;
        private const int ContentX = 24;
        private const int ContentW = 552;
        private const int InputH = 36;
        private const int ButtonH = 36;
        private const int MaxVisibleHeight = 760;

        private sealed class EditorRow
        {
            public PluginParameterSection Section;
            public WheelPluginParameter Parameter;
            public TextBox Input;
            public Label LabelControl;
            public Label DescriptionControl;
            public PillButton RevealButton;
        }

        private readonly string _dialogTitle;
        private readonly List<PluginParameterSection> _sections = new List<PluginParameterSection>();
        private readonly List<EditorRow> _rows = new List<EditorRow>();
        private readonly Label _message;
        private readonly PillButton _saveButton;
        private readonly PillButton _cancelButton;
        private int _desiredHeight;

        public bool Saved { get; private set; }

        public PluginParameterDialog(string dialogTitle, IList<PluginParameterSection> sections)
        {
            _dialogTitle = string.IsNullOrEmpty(dialogTitle) ? "插件参数" : dialogTitle;
            Text = _dialogTitle + " · 参数设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            ForeColor = PanelTheme.TextPrimary;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            AutoScroll = true;
            Font = PanelTheme.GetFont(13f);

            int y = PanelTheme.P(92);
            int sectionCount = 0;
            if (sections != null) for (int i = 0; i < sections.Count; i++) if (sections[i] != null) sectionCount++;
            bool showSectionNames = sectionCount > 1;
            if (sections != null)
            {
                for (int i = 0; i < sections.Count; i++)
                {
                    PluginParameterSection source = sections[i];
                    if (source == null) continue;
                    List<WheelPluginParameter> parameters = WheelPluginSettings.NormalizeParameters(source.Parameters);
                    if (parameters.Count == 0) continue;
                    PluginParameterSection clean = new PluginParameterSection(source.PluginId, source.PluginName, parameters);
                    _sections.Add(clean);
                    if (showSectionNames)
                    {
                        Label sectionLabel = new Label();
                        sectionLabel.AutoSize = false;
                        sectionLabel.BackColor = Color.Transparent;
                        sectionLabel.ForeColor = PanelTheme.TextPrimary;
                        sectionLabel.Font = PanelTheme.GetFont(14f, FontStyle.Bold);
                        sectionLabel.Text = clean.PluginName + "  ·  " + clean.PluginId;
                        sectionLabel.SetBounds(PanelTheme.P(ContentX), y, PanelTheme.P(ContentW), PanelTheme.P(26));
                        Controls.Add(sectionLabel);
                        y += PanelTheme.P(32);
                    }
                    for (int p = 0; p < parameters.Count; p++)
                    {
                        WheelPluginParameter parameter = parameters[p];
                        EditorRow row = new EditorRow();
                        row.Section = clean;
                        row.Parameter = parameter;

                        row.LabelControl = new Label();
                        row.LabelControl.AutoSize = false;
                        row.LabelControl.BackColor = Color.Transparent;
                        row.LabelControl.ForeColor = PanelTheme.TextPrimary;
                        row.LabelControl.Font = PanelTheme.GetFont(13f, FontStyle.Bold);
                        row.LabelControl.Text = parameter.Label + (parameter.Required ? "  *" : "");
                        row.LabelControl.SetBounds(PanelTheme.P(ContentX), y, PanelTheme.P(ContentW), PanelTheme.P(22));
                        Controls.Add(row.LabelControl);
                        y += PanelTheme.P(24);

                        if (!string.IsNullOrEmpty(parameter.Description))
                        {
                            row.DescriptionControl = new Label();
                            row.DescriptionControl.AutoSize = false;
                            row.DescriptionControl.BackColor = Color.Transparent;
                            row.DescriptionControl.ForeColor = PanelTheme.TextSecondary;
                            row.DescriptionControl.Font = PanelTheme.GetFont(11.5f);
                            row.DescriptionControl.Text = parameter.Description;
                            row.DescriptionControl.SetBounds(PanelTheme.P(ContentX), y, PanelTheme.P(ContentW), PanelTheme.P(34));
                            Controls.Add(row.DescriptionControl);
                            y += PanelTheme.P(34);
                        }

                        row.Input = new TextBox();
                        row.Input.BorderStyle = BorderStyle.FixedSingle;
                        row.Input.AutoSize = false;
                        row.Input.Font = PanelTheme.GetFont(14f);
                        row.Input.BackColor = Color.White;
                        row.Input.ForeColor = PanelTheme.TextPrimary;
                        row.Input.AccessibleName = parameter.Label;
                        row.Input.AccessibleDescription = parameter.Description;
                        if (parameter.MaxLength > 0) row.Input.MaxLength = parameter.MaxLength;
                        string stored;
                        row.Input.Text = WheelPluginSettings.TryGetValue(clean.PluginId, parameter.Key, out stored)
                            ? stored : (parameter.DefaultValue ?? "");
                        row.Input.KeyDown += OnInputKeyDown;
                        if (parameter.IsSecret)
                        {
                            row.Input.UseSystemPasswordChar = true;
                            row.RevealButton = new PillButton("显示密钥", PillButtonStyle.Ghost);
                            row.RevealButton.Font = PanelTheme.GetFont(12f, FontStyle.Bold);
                            row.RevealButton.AccessibleName = (row.Input.UseSystemPasswordChar ? "显示密钥 " : "隐藏密钥 ") + parameter.Label;
                            row.RevealButton.Click += OnRevealClick;
                            row.RevealButton.Tag = row;
                            int revealW = 88;
                            int revealPx = PanelTheme.P(revealW);
                            int gapPx = PanelTheme.P(8);
                            row.Input.SetBounds(PanelTheme.P(ContentX), y, PanelTheme.P(ContentW) - revealPx - gapPx, PanelTheme.P(InputH));
                            row.RevealButton.SetBounds(PanelTheme.P(ContentX + ContentW - revealW), y + PanelTheme.P(1), revealPx, PanelTheme.P(34));
                            Controls.Add(row.RevealButton);
                        }
                        else
                        {
                            row.Input.SetBounds(PanelTheme.P(ContentX), y, PanelTheme.P(ContentW), PanelTheme.P(InputH));
                        }
                        Controls.Add(row.Input);
                        y += PanelTheme.P(InputH + 18);
                        _rows.Add(row);
                    }
                }
            }

            // Keep a small gap even when the last row used the full footer spacing.
            _message = new Label();
            _message.AutoSize = false;
            _message.BackColor = Color.Transparent;
            _message.ForeColor = PanelTheme.Danger;
            _message.Font = PanelTheme.GetFont(12f);
            _message.Text = "";
            _message.SetBounds(PanelTheme.P(ContentX), y - PanelTheme.P(4), PanelTheme.P(ContentW), PanelTheme.P(22));
            Controls.Add(_message);
            y += PanelTheme.P(24);

            _saveButton = new PillButton("保存参数", PillButtonStyle.Primary);
            _cancelButton = new PillButton("取消", PillButtonStyle.Secondary);
            _saveButton.Font = PanelTheme.GetFont(13f, FontStyle.Bold);
            _cancelButton.Font = PanelTheme.GetFont(13f, FontStyle.Bold);
            _saveButton.AccessibleName = "保存插件参数";
            _cancelButton.AccessibleName = "取消编辑插件参数";
            _saveButton.Click += delegate { Submit(); };
            _cancelButton.Click += delegate { CloseWithCancel(); };
            int saveW = PanelTheme.P(124);
            int cancelW = PanelTheme.P(86);
            int buttonGap = PanelTheme.P(10);
            _saveButton.SetBounds(PanelTheme.P(ContentX + ContentW) - saveW, y, saveW, PanelTheme.P(ButtonH));
            _cancelButton.SetBounds(_saveButton.Left - buttonGap - cancelW, y, cancelW, PanelTheme.P(ButtonH));
            Controls.Add(_saveButton);
            Controls.Add(_cancelButton);
            y += PanelTheme.P(ButtonH + DialogBottomPad);

            _desiredHeight = y;
            AutoScrollMinSize = new Size(0, _desiredHeight);
            ClientSize = new Size(PanelTheme.P(DialogWidth), PanelTheme.P(Math.Min(_desiredHeight, MaxVisibleHeight)));
        }

        internal int EditorCount { get { return _rows.Count; } }

        internal string GetEditorValue(string pluginId, string key)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                EditorRow row = _rows[i];
                if (string.Equals(row.Section.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(row.Parameter.Key, key, StringComparison.OrdinalIgnoreCase))
                    return row.Input.Text;
            }
            return null;
        }

        internal void SetEditorValue(string pluginId, string key, string value)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                EditorRow row = _rows[i];
                if (string.Equals(row.Section.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(row.Parameter.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    row.Input.Text = value ?? "";
                    return;
                }
            }
        }

        internal bool IsEditorMasked(string pluginId, string key)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                EditorRow row = _rows[i];
                if (string.Equals(row.Section.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(row.Parameter.Key, key, StringComparison.OrdinalIgnoreCase))
                    return row.Input.UseSystemPasswordChar;
            }
            return false;
        }

        internal bool ToggleEditorMask(string pluginId, string key)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                EditorRow row = _rows[i];
                if (string.Equals(row.Section.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(row.Parameter.Key, key, StringComparison.OrdinalIgnoreCase) &&
                    row.RevealButton != null)
                {
                    ToggleReveal(row);
                    return true;
                }
            }
            return false;
        }

        private void OnRevealClick(object sender, EventArgs e)
        {
            EditorRow row = ((Control)sender).Tag as EditorRow;
            if (row != null) ToggleReveal(row);
        }

        private void ToggleReveal(EditorRow row)
        {
            if (row == null || row.RevealButton == null) return;
            bool show = row.Input.UseSystemPasswordChar;
            row.Input.UseSystemPasswordChar = !show;
            row.RevealButton.Text = show ? "隐藏密钥" : "显示密钥";
            row.RevealButton.AccessibleName = (show ? "隐藏密钥 " : "显示密钥 ") + row.Parameter.Label;
            row.RevealButton.Invalidate();
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                Submit();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CloseWithCancel();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = ClientSize.Width / PanelTheme.UiScale;
            PanelTheme.DrawText(g, _dialogTitle, PanelTheme.GetFont(19f, FontStyle.Bold), PanelTheme.TextPrimary,
                24f, 18f, w - 48f, 30f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "带 * 为必填项。参数仅保存在这台电脑上，保存后立即生效。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                24f, 52f, w - 48f, 24f, StringAlignment.Near, StringAlignment.Center);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            for (int i = 0; i < _rows.Count; i++)
            {
                EditorRow row = _rows[i];
                if (!string.IsNullOrEmpty(row.Parameter.Placeholder))
                {
                    try { SendMessage(row.Input.Handle, 0x1501, new IntPtr(1), row.Parameter.Placeholder); } catch { }
                }
            }
            if (_rows.Count > 0) _rows[0].Input.Focus();
            else _saveButton.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                CloseWithCancel();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void CloseWithCancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        /// <summary>Validates and writes every field. Returns false and keeps the editor open when a field is invalid.</summary>
        internal bool Submit()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                EditorRow row = _rows[i];
                string value = row.Input.Text ?? "";
                if (row.Parameter.Minimum.HasValue && row.Parameter.Maximum.HasValue)
                {
                    int n;
                    if (!int.TryParse(value, out n) || n < row.Parameter.Minimum.Value || n > row.Parameter.Maximum.Value)
                    {
                        _message.Text = "请输入 " + row.Parameter.Minimum + " 到 " + row.Parameter.Maximum + " 之间的整数。";
                        row.Input.Focus();
                        row.Input.SelectAll();
                        return false;
                    }
                }
                if (row.Parameter.Required && value.Trim().Length == 0)
                {
                    _message.Text = "请填写「" + row.Parameter.Label + "」，这是必填参数。";
                    row.Input.Focus();
                    row.Input.SelectAll();
                    return false;
                }
                if (row.Parameter.MaxLength > 0 && value.Length > row.Parameter.MaxLength)
                {
                    _message.Text = "「" + row.Parameter.Label + "」不能超过 " + row.Parameter.MaxLength + " 个字符。";
                    row.Input.Focus();
                    return false;
                }
            }
            for (int i = 0; i < _rows.Count; i++)
            {
                EditorRow row = _rows[i];
                if (!WheelPluginSettings.SetValue(row.Section.PluginId, row.Parameter.Key, row.Input.Text ?? ""))
                {
                    _message.Text = "无法保存插件参数，请检查本机用户目录是否可写后重试。";
                    return false;
                }
            }
            Saved = true;
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }
    }
}
