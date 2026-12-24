using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Rounded preview tile shared by the modern icon editors.</summary>
    internal sealed class IconPreviewPanel : Control
    {
        private Bitmap _image;
        private bool _custom;
        private string _badgeOverride;

        public IconPreviewPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            TabStop = false;
        }

        public bool IsCustom { get { return _custom; } }
        public bool ImageMissing { get { return _image == null; } }

        public void SetBadgeText(string text)
        {
            _badgeOverride = text;
            Invalidate();
        }

        public void SetImage(Bitmap image, bool custom)
        {
            Bitmap old = _image;
            _image = image;
            _custom = custom;
            if (old != null && !ReferenceEquals(old, image)) { try { old.Dispose(); } catch { } }
            Invalidate();
        }

        public void ClearImage()
        {
            SetImage(null, false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _image != null) { try { _image.Dispose(); } catch { } _image = null; }
            base.Dispose(disposing);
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
            RectangleF tile = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            using (LinearGradientBrush brush = new LinearGradientBrush(tile, Color.FromArgb(30, 41, 59), Color.FromArgb(39, 52, 84), 125f))
                using (GraphicsPath path = PanelTheme.RoundPath(tile, 20f)) g.FillPath(brush, path);
            using (Pen glow = new Pen(Color.FromArgb(50, 96, 165, 250), 1.5f))
                using (GraphicsPath path = PanelTheme.RoundPath(new RectangleF(3f, 3f, w - 6f, h - 6f), 17f)) g.DrawPath(glow, path);
            if (_image != null)
            {
                float side = Math.Min(w, h) * 0.56f;
                RectangleF ir = new RectangleF((w - side) / 2f, (h - side) / 2f - 3f, side, side);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_image, ir);
            }
            else
            {
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(130, 148, 163, 184)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("SVG", PanelTheme.GetFont(15f, FontStyle.Bold), dim, new RectangleF(0, 0, w, h - 16f), sf);
            }
            string badge = _badgeOverride ?? (_custom ? "自定义 SVG" : "默认图标");
            if (string.IsNullOrEmpty(badge)) { badge = ""; }
            float bw = _badgeOverride != null ? Math.Max(64f, g.MeasureString(badge, PanelTheme.GetFont(10.5f, FontStyle.Bold)).Width + 18f) : (_custom ? 78f : 64f);
            if (bw <= 0f) return;
            RectangleF pill = new RectangleF((w - bw) / 2f, h - 25f, bw, 18f);
            PanelTheme.FillRound(g, pill, 9f, _custom ? Color.FromArgb(245, 37, 99, 235) : Color.FromArgb(50, 148, 163, 184));
            PanelTheme.DrawText(g, badge, PanelTheme.GetFont(10.5f, FontStyle.Bold), Color.White, pill.X, pill.Y + 0.5f, pill.Width, pill.Height, StringAlignment.Center, StringAlignment.Center);
        }
    }

    /// <summary>Modern editor for a space pin's custom display name and optional uploaded SVG icon.</summary>
    internal sealed class PinEditDialog : Form
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private readonly string _pinPath;
        private readonly string _defaultName;
        private readonly string _initialName;
        private readonly string _initialIconId;
        private readonly TextBox _nameBox;
        private readonly IconPreviewPanel _preview;
        private readonly Label _status;
        private readonly PillButton _uploadButton;
        private readonly PillButton _defaultButton;
        private readonly PillButton _saveButton;
        private readonly PillButton _cancelButton;
        private string _pendingSvg;
        private string _suggestedName;
        private string _pendingIconId;
        public string ResultMessage { get; private set; }

        public PinEditDialog(string pinPath)
        {
            _pinPath = pinPath;
            _defaultName = SpacePins.DisplayNameOf(pinPath);
            SpacePinProfile profile = SpacePinStore.Get(pinPath);
            _initialName = profile.DisplayName;
            _initialIconId = profile.IconId;
            _pendingIconId = _initialIconId;
            ResultMessage = "已更新常用项。";

            Text = "自定义常用项";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = PanelTheme.P(620, 464);
            DoubleBuffered = true;
            KeyPreview = true;

            _nameBox = new TextBox();
            _nameBox.AutoSize = false;
            _nameBox.BorderStyle = BorderStyle.FixedSingle;
            _nameBox.Font = PanelTheme.GetFont(14f);
            _nameBox.BackColor = Color.White;
            _nameBox.ForeColor = PanelTheme.TextPrimary;
            _nameBox.MaxLength = SpacePinStore.MaxDisplayNameLength;
            _nameBox.Text = _initialName;
            _nameBox.AccessibleName = "常用项显示名称";
            Controls.Add(_nameBox);

            _preview = new IconPreviewPanel();
            Controls.Add(_preview);

            _uploadButton = new PillButton("上传 SVG 图标…", PillButtonStyle.Primary);
            _uploadButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _uploadButton.Click += delegate { OnUploadSvg(); };
            Controls.Add(_uploadButton);

            _defaultButton = new PillButton("恢复默认图标", PillButtonStyle.Secondary);
            _defaultButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _defaultButton.Click += delegate { OnResetIcon(); };
            Controls.Add(_defaultButton);

            _status = new Label();
            _status.AutoSize = false;
            _status.BackColor = Color.Transparent;
            _status.ForeColor = PanelTheme.TextSecondary;
            _status.Font = PanelTheme.GetFont(11.5f);
            _status.Text = "";
            Controls.Add(_status);

            _cancelButton = new PillButton("取消", PillButtonStyle.Secondary);
            _cancelButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancelButton);

            _saveButton = new PillButton("保存修改", PillButtonStyle.Primary);
            _saveButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _saveButton.Click += delegate { SaveChanges(); };
            Controls.Add(_saveButton);
            _nameBox.KeyDown += delegate(object sender, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter) { ke.Handled = true; ke.SuppressKeyPress = true; SaveChanges(); }
                else if (ke.KeyCode == Keys.Escape) { ke.Handled = true; ke.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };

            if (!string.IsNullOrEmpty(_initialIconId))
            {
                Bitmap custom = CustomIconLibrary.Render(_initialIconId, 128);
                if (custom != null) _preview.SetImage(custom, true);
                else _pendingIconId = "";
            }
            if (_preview.ImageMissing) SetDefaultPreview();
            if (_preview.IsCustom)
                _status.Text = "当前使用图标仓库中的 SVG 图标。可重新上传，或恢复为默认图标。";
            else
                _status.Text = "当前使用默认图标。上传 SVG 后将立即替换转盘空间内环里的图标。";

            ApplyLayout();
        }

        private void ApplyLayout()
        {
            int w = ClientSize.Width;
            _nameBox.SetBounds(PanelTheme.P(40), PanelTheme.P(176), PanelTheme.P(344), PanelTheme.P(34));
            _preview.SetBounds(PanelTheme.P(40), PanelTheme.P(272), PanelTheme.P(108), PanelTheme.P(108));
            _uploadButton.SetBounds(PanelTheme.P(164), PanelTheme.P(276), PanelTheme.P(154), PanelTheme.P(36));
            _defaultButton.SetBounds(PanelTheme.P(326), PanelTheme.P(276), PanelTheme.P(142), PanelTheme.P(36));
            _status.SetBounds(PanelTheme.P(165), PanelTheme.P(322), Math.Max(PanelTheme.P(120), w - PanelTheme.P(205)), PanelTheme.P(44));
            _saveButton.SetBounds(w - PanelTheme.P(40) - PanelTheme.P(124), PanelTheme.P(406), PanelTheme.P(124), PanelTheme.P(36));
            _cancelButton.SetBounds(_saveButton.Left - PanelTheme.P(8) - PanelTheme.P(96), PanelTheme.P(406), PanelTheme.P(96), PanelTheme.P(36));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = ClientSize.Width / s, h = ClientSize.Height / s;
            RectangleF hero = new RectangleF(0, 0, w, 112f);
            using (LinearGradientBrush brush = new LinearGradientBrush(hero, Color.FromArgb(29, 78, 216), Color.FromArgb(6, 182, 212), 15f))
                g.FillRectangle(brush, new RectangleF(0, 0, w, 112f));
            using (SolidBrush deco = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
            {
                g.FillEllipse(deco, w - 190f, -64f, 230f, 230f);
                g.FillEllipse(deco, w - 92f, 24f, 120f, 120f);
            }
            PanelTheme.DrawText(g, "自定义常用项", PanelTheme.GetFont(21f, FontStyle.Bold), Color.White, 40f, 22f, w - 80f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "为转盘空间内环的常用项设置专属名称与 SVG 图标。", PanelTheme.GetFont(12.5f), Color.FromArgb(225, 255, 255, 255), 40f, 58f, w - 80f, 22f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "自定义后第一层会显示新的名称与图标；随时可以恢复默认。", PanelTheme.GetFont(11f), Color.FromArgb(190, 255, 255, 255), 40f, 82f, w - 80f, 18f, StringAlignment.Near, StringAlignment.Center);

            PanelTheme.DrawText(g, "常用项  ·  " + _pinPath, PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary, 40f, 122f, w - 80f, 20f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, "显示名称", PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextPrimary, 40f, 151f, 200f, 20f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "留空恢复默认「" + _defaultName + "」 · 最多 " + SpacePinStore.MaxDisplayNameLength + " 个字符", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 40f, 216f, w - 80f, 20f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, "图标", PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextPrimary, 40f, 244f, 120f, 20f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "未上传时沿用系统图标；上传后以 SVG 为准。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 40f, 384f, w - 80f, 18f, StringAlignment.Near, StringAlignment.Center);
            using (Pen sep = new Pen(PanelTheme.Border, 1f)) g.DrawLine(sep, 40f, 398f, w - 40f, 398f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { SendMessage(_nameBox.Handle, 0x1501, new IntPtr(1), _defaultName); } catch { }
            _nameBox.Focus();
            _nameBox.SelectAll();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SetDefaultPreview()
        {
            _preview.SetImage(LoadDefaultIcon(), false);
        }

        private Bitmap LoadDefaultIcon()
        {
            try
            {
                if (SpacePins.IsWebUrl(_pinPath)) return SpacePins.CreateUrlIcon(128, _pinPath);
                return IconExtractor.ExtractIconForPath(_pinPath, 128);
            }
            catch { return null; }
        }

        private void SetStatus(string text, bool error)
        {
            _status.ForeColor = error ? PanelTheme.Danger : PanelTheme.TextSecondary;
            _status.Text = text;
        }

        private void OnUploadSvg()
        {
            using (OpenFileDialog od = new OpenFileDialog())
            {
                od.Title = "选择常用项图标（SVG）";
                od.Filter = "SVG 图片 (*.svg)|*.svg|所有文件 (*.*)|*.*";
                od.CheckFileExists = true;
                if (od.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    FileInfo fi = new FileInfo(od.FileName);
                    if (fi.Length > CustomIconLibrary.MaxSvgBytes)
                    {
                        SetStatus("SVG 文件过大（上限约 800 KB），请换一个更小的 SVG。", true);
                        return;
                    }
                    string text = File.ReadAllText(od.FileName, Encoding.UTF8);
                    if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) { SetStatus("SVG 文件内容为空。", true); return; }
                    string error;
                    Bitmap test = SvgRenderer.Render(text, 128, out error);
                    if (test == null)
                    {
                        SetStatus("SVG 无法解析：" + (error ?? "格式不受支持"), true);
                        return;
                    }
                    _pendingSvg = text.Trim();
                    _suggestedName = Path.GetFileNameWithoutExtension(od.FileName);
                    _preview.SetImage(test, true);
                    SetStatus("已选择「" + _suggestedName + "」。保存后会加入图标仓库并作为该常用项的图标。", false);
                }
                catch (Exception ex)
                {
                    SetStatus("读取 SVG 文件失败：" + ex.Message, true);
                }
            }
        }

        private void OnResetIcon()
        {
            _pendingSvg = null;
            _suggestedName = "";
            _pendingIconId = "";
            SetDefaultPreview();
            SetStatus("保存后将恢复为默认图标。", false);
        }

        private void SaveChanges()
        {
            string iconId = _pendingIconId ?? "";
            if (_pendingSvg != null)
            {
                string error;
                string imported = CustomIconLibrary.ImportSvg(_pendingSvg, _suggestedName, out error);
                if (string.IsNullOrEmpty(imported))
                {
                    SetStatus(error ?? "保存 SVG 图标失败。", true);
                    return;
                }
                iconId = imported;
            }
            string name = _nameBox.Text == null ? "" : _nameBox.Text.Trim();
            if (!SpacePinStore.Set(_pinPath, name, iconId))
            {
                SetStatus("保存失败，请检查 " + SpacePinStore.MetadataFile + " 是否可写。", true);
                return;
            }
            bool defaultName = string.IsNullOrEmpty(name) || string.Equals(name, _defaultName, StringComparison.OrdinalIgnoreCase);
            bool defaultIcon = string.IsNullOrEmpty(iconId);
            string effective = defaultName ? _defaultName : name;
            if (defaultName && defaultIcon) ResultMessage = "已恢复「" + effective + "」的默认名称和图标。";
            else ResultMessage = "已更新常用项「" + effective + "」的名称和图标。";
            _pendingSvg = null;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
