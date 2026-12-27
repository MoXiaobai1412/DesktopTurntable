using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Themed editor for turning pasted SVG markup (for example from Iconfont) into a library icon.</summary>
    internal sealed class SvgCodeDialog : Form
    {
        private readonly TextBox _nameBox;
        private readonly TextBox _codeBox;
        private readonly IconPreviewPanel _preview;
        private readonly Label _status;
        private readonly PillButton _pasteButton;
        private readonly PillButton _cancelButton;
        private readonly PillButton _saveButton;
        private readonly System.Windows.Forms.Timer _debounce;
        private string _validSvg;

        public string ResultSvg { get; private set; }
        public string ResultName { get; private set; }

        public SvgCodeDialog() : this(null) { }

        public SvgCodeDialog(string initialSvg)
        {
            Text = "粘贴 SVG 代码";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = PanelTheme.P(800, 640);
            DoubleBuffered = true;
            KeyPreview = true;

            _nameBox = new TextBox();
            _nameBox.AutoSize = false;
            _nameBox.BorderStyle = BorderStyle.FixedSingle;
            _nameBox.Font = PanelTheme.GetFont(13f);
            _nameBox.BackColor = Color.White;
            _nameBox.ForeColor = PanelTheme.TextPrimary;
            _nameBox.MaxLength = 64;
            _nameBox.Text = "iconfont 图标";
            _nameBox.AccessibleName = "图标名称";
            _nameBox.KeyDown += delegate(object sender, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter) { ke.Handled = true; ke.SuppressKeyPress = true; SaveCode(); }
                else if (ke.KeyCode == Keys.Escape) { ke.Handled = true; ke.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            Controls.Add(_nameBox);

            _pasteButton = new PillButton("从剪贴板粘贴", PillButtonStyle.Secondary);
            _pasteButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _pasteButton.Click += delegate { PasteFromClipboard(); };
            Controls.Add(_pasteButton);

            _codeBox = new TextBox();
            _codeBox.Multiline = true;
            _codeBox.BorderStyle = BorderStyle.None;
            _codeBox.ScrollBars = ScrollBars.Both;
            _codeBox.WordWrap = false;
            _codeBox.AcceptsTab = true;
            _codeBox.AcceptsReturn = true;
            _codeBox.MaxLength = CustomIconLibrary.MaxSvgBytes;
            _codeBox.Font = new Font("Consolas", PanelTheme.P(14f), GraphicsUnit.Pixel);
            _codeBox.BackColor = Color.White;
            _codeBox.ForeColor = PanelTheme.TextPrimary;
            _codeBox.AccessibleName = "SVG 代码";
            _codeBox.GotFocus += delegate { Invalidate(); };
            _codeBox.LostFocus += delegate { Invalidate(); };
            _codeBox.TextChanged += delegate { SchedulePreview(); };
            Controls.Add(_codeBox);

            _preview = new IconPreviewPanel();
            _preview.SetBadgeText("");
            Controls.Add(_preview);

            _status = new Label();
            _status.AutoSize = false;
            _status.BackColor = Color.Transparent;
            _status.ForeColor = PanelTheme.TextSecondary;
            _status.Font = PanelTheme.GetFont(11.5f);
            Controls.Add(_status);

            _cancelButton = new PillButton("取消", PillButtonStyle.Secondary);
            _cancelButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancelButton);

            _saveButton = new PillButton("使用此图标", PillButtonStyle.Primary);
            _saveButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _saveButton.Enabled = false;
            _saveButton.Click += delegate { SaveCode(); };
            Controls.Add(_saveButton);

            _debounce = new System.Windows.Forms.Timer();
            _debounce.Interval = 250;
            _debounce.Tick += delegate { _debounce.Stop(); UpdatePreview(); };

            ApplyLayout();
            if (!string.IsNullOrEmpty(initialSvg)) _codeBox.Text = initialSvg.Trim();
            _debounce.Stop();
            UpdatePreview();
        }

        private void ApplyLayout()
        {
            int w = ClientSize.Width;
            _nameBox.SetBounds(PanelTheme.P(106), PanelTheme.P(111), PanelTheme.P(270), PanelTheme.P(34));
            _pasteButton.SetBounds(w - PanelTheme.P(32) - PanelTheme.P(140), PanelTheme.P(111), PanelTheme.P(140), PanelTheme.P(34));
            _codeBox.SetBounds(PanelTheme.P(46), PanelTheme.P(196), PanelTheme.P(502), PanelTheme.P(322));
            _preview.SetBounds(PanelTheme.P(578), PanelTheme.P(182), PanelTheme.P(190), PanelTheme.P(190));
            _status.SetBounds(PanelTheme.P(580), PanelTheme.P(388), PanelTheme.P(188), PanelTheme.P(122));
            _saveButton.SetBounds(w - PanelTheme.P(32) - PanelTheme.P(132), PanelTheme.P(582), PanelTheme.P(132), PanelTheme.P(36));
            _cancelButton.SetBounds(_saveButton.Left - PanelTheme.P(10) - PanelTheme.P(92), PanelTheme.P(582), PanelTheme.P(92), PanelTheme.P(36));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = ClientSize.Width / PanelTheme.UiScale;
            PanelTheme.DrawText(g, "粘贴 SVG 代码", PanelTheme.GetFont(21f, FontStyle.Bold), PanelTheme.TextPrimary, 32f, 18f, w - 64f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "把 Iconfont 等来源的完整 SVG 代码粘贴到下方，预览无误后即可保存为自定义图标。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary, 32f, 54f, w - 64f, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, "代码只在本机解析和保存，不会上传到网络。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 32f, 78f, w - 64f, 18f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "图标名称", PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextPrimary, 32f, 111f, 68f, 34f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "用于在图标仓库中显示", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 386f, 116f, 220f, 24f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "SVG 代码", PanelTheme.GetFont(13f, FontStyle.Bold), PanelTheme.TextPrimary, 32f, 158f, 160f, 22f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "图标预览", PanelTheme.GetFont(13f, FontStyle.Bold), PanelTheme.TextPrimary, 578f, 158f, 190f, 22f, StringAlignment.Near, StringAlignment.Center);

            RectangleF editor = new RectangleF(32f, 182f, 530f, 350f);
            PanelTheme.FillRound(g, editor, 5f, PanelTheme.Card);
            PanelTheme.DrawRound(g, editor, 5f, PanelTheme.Border, 1f);
            using (Pen edge = new Pen(_codeBox.Focused ? PanelTheme.Accent : PanelTheme.BorderStrong, _codeBox.Focused ? 2 : 1))
                g.DrawLine(edge, editor.Left + 3, editor.Bottom, editor.Right - 3, editor.Bottom);
            PanelTheme.DrawText(g, "支持路径、圆形、渐变与常见 SVG 形状；上限约 800 KB。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 34f, 536f, w - 68f, 18f, StringAlignment.Near, StringAlignment.Center);
            using (Pen sep = new Pen(PanelTheme.Border, 1f)) g.DrawLine(sep, 32f, 564f, w - 32f, 564f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (string.IsNullOrEmpty(_codeBox.Text))
            {
                string clip = ReadClipboardSvg();
                if (clip != null)
                {
                    _debounce.Stop();
                    _codeBox.Text = clip;
                    _debounce.Stop();
                    UpdatePreview();
                    SetStatus("已读取剪贴板中的 SVG 代码。可以修改名称，然后点击「使用此图标」。", false);
                }
            }
            _codeBox.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == (Keys.Control | Keys.S)) { SaveCode(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _debounce != null) _debounce.Dispose();
            base.Dispose(disposing);
        }

        private void SchedulePreview()
        {
            _debounce.Stop();
            _debounce.Start();
        }

        private void SetStatus(string text, bool error)
        {
            _status.ForeColor = error ? PanelTheme.Danger : PanelTheme.TextSecondary;
            _status.Text = text;
        }

        private string ReadClipboardSvg()
        {
            try
            {
                if (!Clipboard.ContainsText()) return null;
                string text = Clipboard.GetText();
                if (string.IsNullOrEmpty(text) || text.IndexOf("<svg", StringComparison.OrdinalIgnoreCase) < 0) return null;
                return text.Trim();
            }
            catch { return null; }
        }

        private void PasteFromClipboard()
        {
            try
            {
                if (!Clipboard.ContainsText())
                {
                    SetStatus("剪贴板中没有文本。请先复制一整段 SVG 代码。", true);
                    return;
                }
                string text = Clipboard.GetText();
                if (string.IsNullOrEmpty(text) || text.IndexOf("<svg", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    SetStatus("剪贴板里的文本不是完整的 SVG 代码，需要包含 svg 标签。", true);
                    return;
                }
                _debounce.Stop();
                _codeBox.Text = text.Trim();
                _debounce.Stop();
                UpdatePreview();
                _codeBox.Focus();
                _codeBox.Select(0, 0);
            }
            catch (Exception ex) { SetStatus("读取剪贴板失败：" + ex.Message, true); }
        }

        private void UpdatePreview()
        {
            string text = _codeBox.Text == null ? "" : _codeBox.Text.Trim();
            if (text.Length == 0)
            {
                _validSvg = null;
                _preview.ClearImage();
                _saveButton.Enabled = false;
                SetStatus("把整段 SVG 代码粘贴到左侧，图标预览会显示在这里。也可以直接粘贴后按 Ctrl+S。", false);
                return;
            }
            if (Encoding.UTF8.GetByteCount(text) > CustomIconLibrary.MaxSvgBytes)
            {
                _validSvg = null;
                _preview.ClearImage();
                _saveButton.Enabled = false;
                SetStatus("SVG 代码过大（上限约 800 KB），请换一个更小的图标。", true);
                return;
            }
            string error;
            Bitmap image = SvgRenderer.Render(text, 256, out error);
            if (image == null)
            {
                _validSvg = null;
                _preview.ClearImage();
                _saveButton.Enabled = false;
                SetStatus("SVG 无法解析：" + (error ?? "格式不受支持"), true);
                return;
            }
            _validSvg = text;
            _preview.SetImage(image, true);
            _saveButton.Enabled = true;
            SetStatus("预览正常，可以点击「使用此图标」。", false);
        }

        private void SaveCode()
        {
            _debounce.Stop();
            UpdatePreview();
            if (string.IsNullOrEmpty(_validSvg)) return;
            ResultSvg = _validSvg;
            string name = _nameBox.Text == null ? "" : _nameBox.Text.Trim();
            ResultName = name.Length == 0 ? "iconfont 图标" : name;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
