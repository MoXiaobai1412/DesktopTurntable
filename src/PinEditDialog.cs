using System;
using System.Collections.Generic;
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
            PanelTheme.FillRound(g, tile, 6, Color.FromArgb(228, 232, 238));
            PanelTheme.DrawRound(g, tile, 6, PanelTheme.Border, 1);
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
            if (string.IsNullOrEmpty(badge)) return;
            float bw = _badgeOverride != null ? Math.Max(64f, g.MeasureString(badge, PanelTheme.GetFont(10.5f, FontStyle.Bold)).Width + 18f) : (_custom ? 78f : 64f);
            if (bw <= 0f) return;
            RectangleF pill = new RectangleF((w - bw) / 2f, h - 25f, bw, 18f);
            PanelTheme.FillRound(g, pill, 4f, _custom ? PanelTheme.Accent : PanelTheme.TextSecondary);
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
        private readonly PillButton _iconfontButton;
        private readonly PillButton _libraryButton;
        private readonly PillButton _pasteButton;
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
            ClientSize = PanelTheme.P(750, 516);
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

            _iconfontButton = new PillButton("从 Iconfont 选择…", PillButtonStyle.Secondary);
            _iconfontButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _iconfontButton.Click += delegate { OnPickIconfont(); };
            Controls.Add(_iconfontButton);

            _libraryButton = new PillButton("从图标库选择…", PillButtonStyle.Secondary);
            _libraryButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _libraryButton.Click += delegate { OnPickFromLibrary(); };
            Controls.Add(_libraryButton);

            _pasteButton = new PillButton("粘贴 SVG 代码…", PillButtonStyle.Secondary);
            _pasteButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _pasteButton.Click += delegate { OnPasteSvg(); };
            Controls.Add(_pasteButton);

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
                _status.Text = "当前使用自定义 SVG。可直接从 Iconfont 选用，或更换图标库中的图标、重新上传、粘贴代码。";
            else
                _status.Text = "当前使用默认图标。可从 Iconfont、本地图标库选用，或上传、粘贴 SVG。";

            ApplyLayout();
        }

        private void ApplyLayout()
        {
            int w = ClientSize.Width;
            _nameBox.SetBounds(PanelTheme.P(40), PanelTheme.P(176), PanelTheme.P(344), PanelTheme.P(34));
            _preview.SetBounds(PanelTheme.P(40), PanelTheme.P(272), PanelTheme.P(108), PanelTheme.P(108));
            _uploadButton.SetBounds(PanelTheme.P(164), PanelTheme.P(276), PanelTheme.P(128), PanelTheme.P(36));
            _iconfontButton.SetBounds(PanelTheme.P(300), PanelTheme.P(276), PanelTheme.P(148), PanelTheme.P(36));
            _libraryButton.SetBounds(PanelTheme.P(456), PanelTheme.P(276), PanelTheme.P(142), PanelTheme.P(36));
            _pasteButton.SetBounds(PanelTheme.P(164), PanelTheme.P(320), PanelTheme.P(128), PanelTheme.P(36));
            _defaultButton.SetBounds(PanelTheme.P(300), PanelTheme.P(320), PanelTheme.P(132), PanelTheme.P(36));
            _status.SetBounds(PanelTheme.P(165), PanelTheme.P(364), Math.Max(PanelTheme.P(120), w - PanelTheme.P(205)), PanelTheme.P(44));
            _saveButton.SetBounds(w - PanelTheme.P(40) - PanelTheme.P(124), PanelTheme.P(458), PanelTheme.P(124), PanelTheme.P(36));
            _cancelButton.SetBounds(_saveButton.Left - PanelTheme.P(8) - PanelTheme.P(96), PanelTheme.P(458), PanelTheme.P(96), PanelTheme.P(36));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = ClientSize.Width / s, h = ClientSize.Height / s;
            PanelTheme.DrawText(g, "自定义常用项", PanelTheme.GetFont(21f, FontStyle.Bold), PanelTheme.TextPrimary, 40f, 22f, w - 80f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "为转盘空间内环的常用项设置专属名称与 SVG 图标。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary, 40f, 58f, w - 80f, 22f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "自定义后第一层会显示新的名称与图标；随时可以恢复默认。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 40f, 82f, w - 80f, 18f, StringAlignment.Near, StringAlignment.Center);

            PanelTheme.DrawText(g, "常用项  ·  " + _pinPath, PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary, 40f, 122f, w - 80f, 20f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, "显示名称", PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextPrimary, 40f, 151f, 200f, 20f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "留空恢复默认「" + _defaultName + "」 · 最多 " + SpacePinStore.MaxDisplayNameLength + " 个字符", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 40f, 216f, w - 80f, 20f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, "图标", PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextPrimary, 40f, 244f, 120f, 20f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "可直接搜索 Iconfont 选用；保存前不会写入图标库，未绑定时沿用默认图标。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 40f, 424f, w - 80f, 18f, StringAlignment.Near, StringAlignment.Center, false, true);
            using (Pen sep = new Pen(PanelTheme.Border, 1f)) g.DrawLine(sep, 40f, 446f, w - 40f, 446f);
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
                    _pendingIconId = "";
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

        private void OnPasteSvg()
        {
            string initial = null;
            try
            {
                if (Clipboard.ContainsText())
                {
                    string clip = Clipboard.GetText();
                    if (!string.IsNullOrEmpty(clip) && clip.IndexOf("<svg", StringComparison.OrdinalIgnoreCase) >= 0) initial = clip;
                }
            }
            catch { }
            using (SvgCodeDialog editor = new SvgCodeDialog(initial))
            {
                if (editor.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(editor.ResultSvg)) return;
                string error;
                Bitmap test = SvgRenderer.Render(editor.ResultSvg, 128, out error);
                if (test == null)
                {
                    SetStatus("SVG 无法解析：" + (error ?? "格式不受支持"), true);
                    return;
                }
                _pendingSvg = editor.ResultSvg;
                _suggestedName = string.IsNullOrEmpty(editor.ResultName) ? "iconfont 图标" : editor.ResultName;
                _pendingIconId = "";
                _preview.SetImage(test, true);
                SetStatus("已选择粘贴的「" + _suggestedName + "」。保存后会加入图标仓库并作为该常用项的图标。", false);
            }
        }

        private void OnPickIconfont()
        {
            using (IconfontSearchDialog picker = new IconfontSearchDialog(true))
            {
                if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedIcon == null) return;
                ApplyIconfontIcon(picker.SelectedIcon);
            }
        }

        private void ApplyIconfontIcon(IconfontIcon icon)
        {
            if (icon == null) return;
            string error;
            Bitmap test = SvgRenderer.Render(icon.Svg, 128, out error);
            if (test == null)
            {
                SetStatus("所选 Iconfont 图标无法解析：" + (error ?? "格式不受支持"), true);
                return;
            }
            _pendingSvg = icon.Svg;
            _suggestedName = string.IsNullOrEmpty(icon.Name) ? "iconfont 图标" : icon.Name;
            _pendingIconId = "";
            _preview.SetImage(test, true);
            SetStatus("已从 Iconfont 选择「" + _suggestedName + "」。保存后会加入图标仓库并作为该常用项的图标。", false);
        }

        private void OnPickFromLibrary()
        {
            List<CustomIconEntry> entries = CustomIconLibrary.ListEntries();
            if (entries.Count == 0)
            {
                SetStatus("图标库里还没有可用的 SVG。请先点「上传 SVG 图标…」，或在「自定义图标」页导入图标。", true);
                return;
            }
            using (IconLibraryPickerDialog picker = new IconLibraryPickerDialog(entries, _pendingIconId ?? ""))
            {
                if (picker.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(picker.SelectedIconId)) return;
                Bitmap selected = CustomIconLibrary.Render(picker.SelectedIconId, 128);
                if (selected == null)
                {
                    SetStatus("无法读取选中的图标，它可能已经被删除。", true);
                    return;
                }
                _pendingSvg = null;
                _suggestedName = "";
                _pendingIconId = picker.SelectedIconId;
                _preview.SetImage(selected, true);
                SetStatus("已从图标库选择「" + picker.SelectedName + "」，保存后绑定到该常用项。", false);
            }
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

    /// <summary>Selectable grid of reusable SVG icons from the local custom icon library.</summary>
    internal sealed class IconLibraryPickerBoard : Control
    {
        private List<CustomIconEntry> _entries = new List<CustomIconEntry>();
        private readonly IconPreviewCache _previews = new IconPreviewCache();
        private readonly Dictionary<string, int> _usage = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private string _selectedId = "";
        private int _hoverIndex = -1;

        public event Action<string> IconChosen;

        public IconLibraryPickerBoard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            TabStop = false;
        }

        public void SetEntries(List<CustomIconEntry> entries, string selectedId)
        {
            _entries = entries ?? new List<CustomIconEntry>();
            _selectedId = selectedId ?? "";
            _previews.Clear();
            _usage.Clear();
            foreach (string pin in SpacePins.Load())
            {
                SpacePinProfile profile = SpacePinStore.Get(pin);
                if (profile == null || string.IsNullOrEmpty(profile.IconId)) continue;
                int count;
                _usage.TryGetValue(profile.IconId, out count);
                _usage[profile.IconId] = count + 1;
            }
            // A double buffer as tall as the entire library can exceed the bitmap size limit.
            DoubleBuffered = _entries.Count <= 12;
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _previews.Clear();
            base.Dispose(disposing);
        }

        public int PreferredHeightForWidth(int widthPx)
        {
            int cols = widthPx >= PanelTheme.P(480) ? 2 : 1;
            int rows = Math.Max(1, (_entries.Count + cols - 1) / cols);
            return PanelTheme.P(Math.Max(112f, rows * 112f));
        }

        private int Columns { get { return Width >= PanelTheme.P(480) ? 2 : 1; } }

        private RectangleF CardRect(int index, float s)
        {
            float w = Width / s;
            int cols = Columns;
            float gap = 10f;
            float cw = (w - gap * (cols - 1)) / cols;
            int row = index / cols;
            int col = index % cols;
            return new RectangleF(col * (cw + gap), row * 112f, cw, 102f);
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
            float w = Width / s;
            if (_entries.Count == 0)
            {
                RectangleF empty = new RectangleF(0.5f, 0.5f, Math.Max(10f, w - 1f), 98f);
                PanelTheme.FillRound(g, empty, 6f, PanelTheme.Card);
                PanelTheme.DrawRound(g, empty, 6f, PanelTheme.Border, 1f);
                PanelTheme.DrawText(g, "图标库里还没有 SVG 图标", PanelTheme.GetFont(15f, FontStyle.Bold), PanelTheme.TextPrimary, 0f, 24f, w, 24f, StringAlignment.Center, StringAlignment.Center);
                PanelTheme.DrawText(g, "请返回常用项窗口上传，或在「自定义图标」页导入 SVG。", PanelTheme.GetFont(12f), PanelTheme.TextSecondary, 0f, 56f, w, 22f, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            int first = Math.Max(0, (int)(e.ClipRectangle.Top / (112f * s))) * Columns;
            int end = Math.Min(_entries.Count, (int)Math.Ceiling(e.ClipRectangle.Bottom / (112f * s)) * Columns);
            for (int i = first; i < end; i++)
            {
                CustomIconEntry entry = _entries[i];
                RectangleF card = CardRect(i, s);
                bool selected = string.Equals(entry.Id, _selectedId, StringComparison.OrdinalIgnoreCase);
                bool hover = i == _hoverIndex;
                Color fill = hover ? PanelTheme.AccentSoft : (selected ? Color.FromArgb(248, 250, 255) : PanelTheme.Card);
                PanelTheme.FillRound(g, card, 6f, fill);
                PanelTheme.DrawRound(g, card, 6f, selected ? PanelTheme.Accent : (hover ? PanelTheme.BorderStrong : PanelTheme.Border), selected ? 1.8f : 1f);

                RectangleF tile = new RectangleF(card.X + 14f, card.Y + 23f, 56f, 56f);
                PanelTheme.FillRound(g, tile, 5, Color.FromArgb(231, 235, 240));
                Bitmap image = _previews.Get(i, entry.FilePath);
                if (image != null) g.DrawImage(image, new RectangleF(tile.X + 7, tile.Y + 7, 42, 42));

                float textX = tile.Right + 13f;
                float textW = Math.Max(40f, card.Right - textX - 14f);
                PanelTheme.DrawText(g, entry.Name, PanelTheme.GetFont(14f, FontStyle.Bold), PanelTheme.TextPrimary, textX, card.Y + 18f, textW, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
                int used;
                _usage.TryGetValue(entry.Id, out used);
                string hint = selected ? "当前图标 · 点击仍可选它" : (used > 0 ? "已绑定 " + used + " 个常用项 · 点击选用" : "尚未绑定 · 点击选用");
                PanelTheme.DrawText(g, hint, PanelTheme.GetFont(11f), selected ? PanelTheme.Accent : PanelTheme.TextSecondary, textX, card.Y + 44f, textW, 18f, StringAlignment.Near, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, "SVG 图标库 · " + entry.Id.Substring(0, Math.Min(10, entry.Id.Length)) + "…", PanelTheme.GetFont(10.5f), PanelTheme.TextMuted, textX, card.Y + 66f, textW, 16f, StringAlignment.Near, StringAlignment.Center, false, true);
            }
        }

        private int HitIndex(int x, int y)
        {
            float s = PanelTheme.UiScale;
            PointF p = new PointF(x / s, y / s);
            int first = Math.Max(0, (int)(p.Y / 112)) * Columns;
            for (int i = first; i < Math.Min(first + Columns, _entries.Count); i++)
                if (CardRect(i, s).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitIndex(e.X, e.Y);
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1) { _hoverIndex = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitIndex(e.X, e.Y);
            if (idx >= 0 && IconChosen != null) IconChosen(_entries[idx].Id);
        }
    }

    /// <summary>Modal picker that returns an existing library icon id without uploading a new SVG.</summary>
    internal sealed class IconLibraryPickerDialog : Form
    {
        private readonly List<CustomIconEntry> _entries;
        private readonly IconLibraryPickerBoard _board;
        private readonly Panel _scroll;
        private readonly PillButton _cancelButton;

        public string SelectedIconId { get; private set; }
        public string SelectedName { get; private set; }

        public IconLibraryPickerDialog(List<CustomIconEntry> entries, string selectedId)
        {
            _entries = entries ?? new List<CustomIconEntry>();
            SelectedIconId = "";
            SelectedName = "";
            Text = "从图标库选择";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = PanelTheme.P(660, 552);
            DoubleBuffered = true;
            KeyPreview = true;

            _scroll = new Panel();
            _scroll.BackColor = PanelTheme.PageBg;
            _scroll.AutoScroll = true;
            _scroll.TabStop = false;
            Controls.Add(_scroll);

            _board = new IconLibraryPickerBoard();
            _board.IconChosen += OnChosen;
            _scroll.Controls.Add(_board);
            _board.SetEntries(_entries, selectedId ?? "");

            _cancelButton = new PillButton("取消", PillButtonStyle.Secondary);
            _cancelButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancelButton);
            ApplyLayout();
        }

        private void ApplyLayout()
        {
            int margin = PanelTheme.P(28);
            int top = PanelTheme.P(124);
            int bottomY = ClientSize.Height - PanelTheme.P(22) - PanelTheme.P(38);
            _scroll.SetBounds(margin, top, Math.Max(PanelTheme.P(280), ClientSize.Width - margin * 2), Math.Max(PanelTheme.P(140), bottomY - PanelTheme.P(14) - top));
            int boardW = Math.Max(PanelTheme.P(260), _scroll.ClientSize.Width - PanelTheme.P(20));
            _board.SetBounds(0, 0, boardW, _board.PreferredHeightForWidth(boardW));
            _cancelButton.SetBounds(ClientSize.Width - margin - PanelTheme.P(96), bottomY, PanelTheme.P(96), PanelTheme.P(38));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_board != null) ApplyLayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = ClientSize.Width / s;
            PanelTheme.DrawText(g, "从图标库选择图标", PanelTheme.GetFont(21f, FontStyle.Bold), PanelTheme.TextPrimary, 32f, 18f, w - 64f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "点选一个已收藏的 SVG，立即预览；保存修改后即可绑定到当前常用项。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary, 32f, 54f, w - 64f, 22f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "素材不够？到「自定义图标」页搜索 Iconfont，或粘贴 SVG 代码并保存。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 32f, 80f, w - 64f, 18f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "共 " + _entries.Count + " 个可复用图标 · 单击即可选择 · Esc 取消", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 28f, ClientSize.Height / s - 44f, 420f, 24f, StringAlignment.Near, StringAlignment.Center);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnChosen(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            SelectedIconId = id;
            SelectedName = "选中的图标";
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) { SelectedName = _entries[i].Name; break; }
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
