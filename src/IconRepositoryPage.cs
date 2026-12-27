using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    internal sealed class IconRepositoryBanner : Control
    {
        private int _total, _library, _desktop;

        public IconRepositoryBanner()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
        }

        public void SetStats(int total, int library, int desktop)
        {
            _total = total; _library = library; _desktop = desktop;
            Invalidate();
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
            PanelTheme.DrawText(g, "图标库", PanelTheme.GetFont(16, FontStyle.Bold), PanelTheme.TextPrimary,
                0, 2, w, 24, StringAlignment.Near, StringAlignment.Center);
            string stats = "共 " + _total + " 个    ·    已导入 " + _library + " 个    ·    桌面图标 " + _desktop + " 个";
            PanelTheme.DrawText(g, stats, PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                0, 28, w, 20, StringAlignment.Near, StringAlignment.Center);
        }
    }

    // The gallery and picker each own their bitmaps. Indices are valid only until the list changes.
    internal sealed class IconPreviewCache
    {
        private const int Limit = 12;
        private readonly Dictionary<int, Bitmap> _images = new Dictionary<int, Bitmap>();
        private readonly LinkedList<int> _recent = new LinkedList<int>();

        public Bitmap Get(int index, string path)
        {
            Bitmap image;
            if (_images.TryGetValue(index, out image))
            {
                LinkedListNode<int> node = _recent.Find(index);
                _recent.Remove(node);
                _recent.AddLast(node);
                return image;
            }
            if (_images.Count == Limit)
            {
                int oldest = _recent.First.Value;
                _recent.RemoveFirst();
                Bitmap expired = _images[oldest];
                if (expired != null) expired.Dispose();
                _images.Remove(oldest);
            }
            int pixels = Math.Min(96, Math.Max(32, PanelTheme.P(42)));
            try { image = SvgRenderer.RenderFile(path, pixels); }
            catch { image = null; }
            _images[index] = image;
            _recent.AddLast(index);
            return image;
        }

        public void Clear()
        {
            foreach (Bitmap image in _images.Values)
                if (image != null) image.Dispose();
            _images.Clear();
            _recent.Clear();
        }
    }

    internal sealed class IconGalleryBoard : Control
    {
        public event Action<IconRepositoryItem> RemoveRequested;
        public event Action<IconRepositoryItem> BindRequested;
        private List<IconRepositoryItem> _items = new List<IconRepositoryItem>();
        private readonly IconPreviewCache _previews = new IconPreviewCache();
        private int _hoverIndex = -1;
        private int _hoverDelete = -1;
        private int _hoverBind = -1;

        public IconGalleryBoard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
        }

        public void SetItems(List<IconRepositoryItem> items)
        {
            _items = items ?? new List<IconRepositoryItem>();
            _previews.Clear();
            _hoverIndex = -1;
            _hoverDelete = -1;
            _hoverBind = -1;
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) _previews.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _previews.Clear();
            base.Dispose(disposing);
        }

        private int Columns { get { return Width >= PanelTheme.P(560) ? 2 : 1; } }

        public int PreferredHeightForWidth(int widthPx)
        {
            int cols = widthPx >= PanelTheme.P(560) ? 2 : 1;
            int rows = Math.Max(1, (_items.Count + cols - 1) / cols);
            return PanelTheme.P(_items.Count == 0 ? 132 : rows * 88);
        }

        private RectangleF CardRect(int index, float s)
        {
            float w = Width / s;
            int cols = Columns;
            float gap = 8f;
            float cw = (w - gap * (cols - 1)) / cols;
            int row = index / cols;
            int col = index % cols;
            return new RectangleF(1 + col * (cw + gap), 1 + row * (80f + gap), cw - 2, 78f);
        }

        private RectangleF DeleteRect(int index, float s)
        {
            RectangleF card = CardRect(index, s);
            return new RectangleF(card.Right - 63, card.Y + 41, 51, 27);
        }

        private RectangleF BindRect(int index, float s)
        {
            RectangleF card = CardRect(index, s);
            return new RectangleF(card.Right - 63, card.Y + 10, 51, 27);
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
            if (_items.Count == 0)
            {
                RectangleF empty = new RectangleF(1, 1, w - 2, 124);
                PanelTheme.FillRound(g, empty, 6, PanelTheme.Card);
                PanelTheme.DrawRound(g, empty, 6, PanelTheme.Border, 1);
                UiGlyphs.Draw(g, GlyphKind.Folder, new RectangleF(w / 2 - 14, 18, 28, 28), PanelTheme.Accent);
                PanelTheme.DrawText(g, "还没有自定义图标", PanelTheme.GetFont(15, FontStyle.Bold), PanelTheme.TextPrimary,
                    0, 52, w, 24, StringAlignment.Center, StringAlignment.Center);
                PanelTheme.DrawText(g, "选择“导入 SVG”添加图标，或在桌面上右键选择“更改图标”。", PanelTheme.GetFont(13), PanelTheme.TextSecondary,
                    0, 80, w, 22, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            RectangleF clip = new RectangleF(e.ClipRectangle.X / s, e.ClipRectangle.Y / s,
                e.ClipRectangle.Width / s, e.ClipRectangle.Height / s);
            for (int i = 0; i < _items.Count; i++)
            {
                RectangleF card = CardRect(i, s);
                if (!card.IntersectsWith(clip)) continue;
                IconRepositoryItem item = _items[i];
                PanelTheme.FillRound(g, card, 6, i == _hoverIndex ? PanelTheme.CardSoft : PanelTheme.Card);
                PanelTheme.DrawRound(g, card, 6, PanelTheme.Border, 1);
                RectangleF tile = new RectangleF(card.X + 12, card.Y + 15, 48, 48);
                PanelTheme.FillRound(g, tile, 5, Color.FromArgb(231, 235, 240));
                Bitmap image = _previews.Get(i, item.SvgPath);
                if (image != null) g.DrawImage(image, new RectangleF(tile.X + 4, tile.Y + 4, 40, 40));
                else UiGlyphs.Draw(g, GlyphKind.Help, tile, PanelTheme.TextSecondary);
                float tx = tile.Right + 12;
                float tw = card.Right - tx - (item.Removable ? 71 : 14);
                PanelTheme.DrawText(g, item.Name, PanelTheme.GetFont(14), PanelTheme.TextPrimary,
                    tx, card.Y + 16, tw, 22, StringAlignment.Near, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, item.Subtitle, PanelTheme.GetFont(12), PanelTheme.TextSecondary,
                    tx, card.Y + 40, tw, 22, StringAlignment.Near, StringAlignment.Center, false, true);
                if (!item.Removable) continue;
                RectangleF br = BindRect(i, s);
                PanelTheme.FillRound(g, br, 4, i == _hoverBind ? PanelTheme.AccentSoft : Color.White);
                PanelTheme.DrawRound(g, br, 4, PanelTheme.BorderStrong, 1);
                PanelTheme.DrawText(g, "绑定", PanelTheme.GetFont(12.5f), PanelTheme.TextPrimary,
                    br.X, br.Y, br.Width, br.Height, StringAlignment.Center, StringAlignment.Center);
                RectangleF dr = DeleteRect(i, s);
                if (i == _hoverDelete) PanelTheme.FillRound(g, dr, 4, PanelTheme.DangerSoft);
                PanelTheme.DrawText(g, "删除", PanelTheme.GetFont(12.5f), i == _hoverDelete ? PanelTheme.Danger : PanelTheme.TextSecondary,
                    dr.X, dr.Y, dr.Width, dr.Height, StringAlignment.Center, StringAlignment.Center);
            }
        }

        private int HitIndex(int x, int y)
        {
            float s = PanelTheme.UiScale;
            PointF p = new PointF(x / s, y / s);
            for (int i = 0; i < _items.Count; i++)
                if (CardRect(i, s).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitIndex(e.X, e.Y);
            int del = -1;
            int bind = -1;
            if (idx >= 0 && _items[idx].Removable && DeleteRect(idx, PanelTheme.UiScale).Contains(new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale))) del = idx;
            if (idx >= 0 && _items[idx].Removable && BindRect(idx, PanelTheme.UiScale).Contains(new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale))) bind = idx;
            if (idx != _hoverIndex || del != _hoverDelete || bind != _hoverBind) { _hoverIndex = idx; _hoverDelete = del; _hoverBind = bind; Invalidate(); }
            Cursor = (del >= 0 || bind >= 0) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1 || _hoverDelete != -1 || _hoverBind != -1) { _hoverIndex = -1; _hoverDelete = -1; _hoverBind = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitIndex(e.X, e.Y);
            if (idx >= 0 && _items[idx].Removable && DeleteRect(idx, PanelTheme.UiScale).Contains(new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale)))
            {
                if (RemoveRequested != null) RemoveRequested(_items[idx]);
                return;
            }
            if (idx >= 0 && _items[idx].Removable && BindRect(idx, PanelTheme.UiScale).Contains(new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale)))
            {
                if (BindRequested != null) BindRequested(_items[idx]);
            }
        }
    }

    /// <summary>Always-visible three-step tutorial shown under the icon gallery.</summary>
    internal sealed class IconGuideCard : Control
    {
        public IconGuideCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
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
            RectangleF card = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            PanelTheme.DrawText(g, "使用说明", PanelTheme.GetFont(14, FontStyle.Bold), PanelTheme.TextPrimary,
                0, 0, w, 24, StringAlignment.Near, StringAlignment.Center);
            card.Y = 32;
            card.Height = h - 33;
            PanelTheme.FillRound(g, card, 6, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6, PanelTheme.Border, 1);
            string[] titles = { "添加图标", "应用图标", "恢复默认" };
            string[] tips = {
                "在软件内搜索 Iconfont、粘贴 SVG 代码，或导入本地 SVG 文件。",
                "点击“绑定”，选择文件夹或快捷方式。普通文件可先创建桌面快捷方式。",
                "右键点击已更改的对象，选择“更改图标”，再点击“恢复默认图标”。"
            };
            for (int i = 0; i < titles.Length; i++)
            {
                float y = 32 + i * 48;
                if (i > 0) using (Pen line = new Pen(PanelTheme.Border)) g.DrawLine(line, 16, y, w - 16, y);
                PanelTheme.DrawText(g, titles[i], PanelTheme.GetFont(13.5f), PanelTheme.TextPrimary,
                    18, y, 83, 48, StringAlignment.Near, StringAlignment.Center);
                PanelTheme.DrawText(g, tips[i], PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                    106, y, w - 122, 48, StringAlignment.Near, StringAlignment.Center, true, true);
            }
        }
    }

    /// <summary>Small owner-drawn dialog for choosing which space pin should receive a library icon.</summary>
    internal sealed class BindPinDialog : Form
    {
        private readonly List<string> _pins;
        private readonly string[] _names;
        private readonly Bitmap[] _icons;
        private readonly string _iconName;
        private int _hover = -1;
        public string SelectedPin { get; private set; }

        public BindPinDialog(List<string> pins, string iconName)
        {
            _pins = pins ?? new List<string>();
            _iconName = string.IsNullOrEmpty(iconName) ? "选中的图标" : iconName;
            _names = new string[_pins.Count];
            _icons = new Bitmap[_pins.Count];
            for (int i = 0; i < _pins.Count; i++)
            {
                _names[i] = SpacePinStore.EffectiveName(_pins[i]);
                try
                {
                    SpacePinProfile profile = SpacePinStore.Get(_pins[i]);
                    if (!string.IsNullOrEmpty(profile.IconId)) _icons[i] = CustomIconLibrary.Render(profile.IconId, 36);
                    if (_icons[i] == null && SpacePins.IsWebUrl(_pins[i])) _icons[i] = SpacePins.CreateUrlIcon(36, _pins[i]);
                    if (_icons[i] == null) _icons[i] = IconExtractor.ExtractIconForPath(_pins[i], 36);
                }
                catch { _icons[i] = null; }
            }
            Text = "绑定图标到常用项";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = PanelTheme.P(580, 164 + Math.Max(1, _pins.Count) * 56);
            DoubleBuffered = true;
            KeyPreview = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < _icons.Length; i++) { if (_icons[i] != null) { try { _icons[i].Dispose(); } catch { } } }
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = ClientSize.Width / s, h = ClientSize.Height / s;
            PanelTheme.DrawText(g, "绑定到常用项", PanelTheme.GetFont(21f, FontStyle.Bold), PanelTheme.TextPrimary, 28f, 16f, w - 56f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "将图标「" + _iconName + "」绑定到哪个常用项？点击即可生效。", PanelTheme.GetFont(12f), PanelTheme.TextSecondary, 28f, 53f, w - 56f, 22f, StringAlignment.Near, StringAlignment.Center, false, true);

            if (_pins.Count == 0)
            {
                PanelTheme.DrawText(g, "转盘空间还没有常用项", PanelTheme.GetFont(14f, FontStyle.Bold), PanelTheme.TextPrimary, 24f, 122f, w - 48f, 26f, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            for (int i = 0; i < _pins.Count; i++)
            {
                RectangleF row = RowRect(i, s);
                bool hover = i == _hover;
                PanelTheme.FillRound(g, row, 6f, hover ? PanelTheme.AccentSoft : PanelTheme.Card);
                PanelTheme.DrawRound(g, row, 6f, hover ? PanelTheme.AccentBright : PanelTheme.Border, hover ? 1.4f : 1f);
                if (_icons[i] != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_icons[i], new RectangleF(row.X + 14f, row.Y + 8f, 32f, 32f));
                }
                float textX = row.X + 60f;
                float textW = Math.Max(40f, row.Width - 86f);
                PanelTheme.DrawText(g, _names[i], PanelTheme.GetFont(13f, FontStyle.Bold), PanelTheme.TextPrimary, textX, row.Y + 4f, textW, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, _pins[i], PanelTheme.GetFont(10.5f), PanelTheme.TextSecondary, textX, row.Y + 24f, textW, 18f, StringAlignment.Near, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, "绑定 →", PanelTheme.GetFont(11f, FontStyle.Bold), hover ? PanelTheme.Accent : PanelTheme.TextMuted, row.Right - 68f, row.Y + 12f, 56f, 24f, StringAlignment.Far, StringAlignment.Center);
            }
            PanelTheme.DrawText(g, "点击一项即可绑定 · 原显示名称会保留 · Esc 取消", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 28f, h - 36f, w - 56f, 22f, StringAlignment.Near, StringAlignment.Center);
        }

        private RectangleF RowRect(int index, float s)
        {
            float w = ClientSize.Width / s;
            return new RectangleF(24f, 114f + index * 56f, w - 48f, 48f);
        }

        private int HitIndex(int x, int y)
        {
            float s = PanelTheme.UiScale;
            PointF p = new PointF(x / s, y / s);
            for (int i = 0; i < _pins.Count; i++) if (RowRect(i, s).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitIndex(e.X, e.Y);
            if (idx != _hover) { _hover = idx; Invalidate(); }
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitIndex(e.X, e.Y);
            if (idx < 0) return;
            SelectedPin = _pins[idx];
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>Owner-drawn chooser for the real file, shortcut or folder that receives a library icon.</summary>
    internal sealed class BindTargetDialog : Form
    {
        private readonly string _iconName;
        private readonly Bitmap _preview;
        private int _hover = -1;
        public string SelectedPath { get; private set; }

        public BindTargetDialog(string iconName, string svgText)
        {
            _iconName = string.IsNullOrEmpty(iconName) ? "选中的图标" : iconName;
            try { string renderError; _preview = SvgRenderer.Render(svgText ?? "", 96, out renderError); }
            catch { _preview = null; }
            Text = "绑定图标到文件";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = PanelTheme.P(680, 444);
            DoubleBuffered = true;
            KeyPreview = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _preview != null) { try { _preview.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        private RectangleF FileRect(float s) { return new RectangleF(28f, 336f, 258f, 46f); }
        private RectangleF FolderRect(float s) { return new RectangleF(298f, 336f, 184f, 46f); }
        private RectangleF CancelRect(float s) { return new RectangleF(ClientSize.Width / s - 118f, 336f, 90f, 46f); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = ClientSize.Width / s, h = ClientSize.Height / s;
            PanelTheme.DrawText(g, "绑定图标", PanelTheme.GetFont(22f, FontStyle.Bold), PanelTheme.TextPrimary, 28f, 18f, w - 56f, 36f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "为「" + _iconName + "」选择一个要更改图标的文件、快捷方式或文件夹，应用后立即生效。", PanelTheme.GetFont(12f), PanelTheme.TextSecondary, 28f, 62f, w - 56f, 24f, StringAlignment.Near, StringAlignment.Center, false, true);

            RectangleF tile = new RectangleF(30f, 140f, 112f, 112f);
            PanelTheme.FillRound(g, tile, 6, Color.FromArgb(228, 232, 238));
            if (_preview != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_preview, new RectangleF(tile.X + 18f, tile.Y + 18f, 76f, 76f));
            }
            PanelTheme.DrawText(g, "即将应用的图标", PanelTheme.GetFont(11f, FontStyle.Bold), PanelTheme.TextSecondary, 30f, 260f, 112f, 22f, StringAlignment.Center, StringAlignment.Center);

            float tx = 168f;
            float tw = w - tx - 28f;
            PanelTheme.DrawText(g, "选择要绑定图标的对象", PanelTheme.GetFont(14.5f, FontStyle.Bold), PanelTheme.TextPrimary, tx, 136f, tw, 26f, StringAlignment.Near, StringAlignment.Center);
            string[] lines =
            {
                "文件夹 · 写入 desktop.ini，可随时恢复默认图标",
                ".lnk 快捷方式 · 指向程序、文档或文件夹的快捷方式均可绑定",
                ".url 网页快捷方式 · 写入 IconFile / IconIndex",
                "其他普通文件 · Windows 没有独立图标位，可创建桌面快捷方式后绑定"
            };
            Color[] dots = { PanelTheme.Accent, Color.FromArgb(13, 148, 136), Color.FromArgb(124, 58, 237), Color.FromArgb(217, 119, 6) };
            for (int i = 0; i < lines.Length; i++)
            {
                float y = 168f + i * 28f;
                using (SolidBrush b = new SolidBrush(dots[i])) g.FillEllipse(b, tx, y + 8f, 7f, 7f);
                PanelTheme.DrawText(g, lines[i], PanelTheme.GetFont(11.8f), PanelTheme.TextSecondary, tx + 16f, y, tw - 16f, 24f, StringAlignment.Near, StringAlignment.Center, false, true);
            }
            PanelTheme.DrawText(g, "不会移动或修改文件内容；快捷方式只改图标，可随时点「删除」或右键「更改图标」恢复。", PanelTheme.GetFont(11f), PanelTheme.TextMuted, tx, 286f, tw, 22f, StringAlignment.Near, StringAlignment.Center, false, true);

            RectangleF fr = FileRect(s);
            bool fh = _hover == 0;
            PanelTheme.FillRound(g, fr, 4f, fh ? PanelTheme.AccentDark : PanelTheme.Accent);
            PanelTheme.DrawText(g, "选择文件或快捷方式…", PanelTheme.GetFont(13f, FontStyle.Bold), Color.White, fr.X, fr.Y, fr.Width, fr.Height, StringAlignment.Center, StringAlignment.Center);
            RectangleF dir = FolderRect(s);
            bool dh = _hover == 1;
            PanelTheme.FillRound(g, dir, 4f, dh ? PanelTheme.AccentSoft : PanelTheme.Card);
            PanelTheme.DrawRound(g, dir, 4f, dh ? PanelTheme.AccentBright : PanelTheme.Border, 1f);
            PanelTheme.DrawText(g, "选择文件夹…", PanelTheme.GetFont(13f, FontStyle.Bold), PanelTheme.Accent, dir.X, dir.Y, dir.Width, dir.Height, StringAlignment.Center, StringAlignment.Center);
            RectangleF cr = CancelRect(s);
            bool ch = _hover == 2;
            PanelTheme.FillRound(g, cr, 4f, ch ? PanelTheme.CardSoft : PanelTheme.Card);
            PanelTheme.DrawRound(g, cr, 4f, PanelTheme.Border, 1f);
            PanelTheme.DrawText(g, "取消", PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextSecondary, cr.X, cr.Y, cr.Width, cr.Height, StringAlignment.Center, StringAlignment.Center);
            PanelTheme.DrawText(g, "绑定后可随时在右键「更改图标」或本页点「删除」还原 · Esc 取消", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 28f, h - 38f, w - 56f, 22f, StringAlignment.Near, StringAlignment.Center);
        }

        private int HitTest(Point p)
        {
            float s = PanelTheme.UiScale;
            PointF q = new PointF(p.X / s, p.Y / s);
            if (FileRect(s).Contains(q)) return 0;
            if (FolderRect(s).Contains(q)) return 1;
            if (CancelRect(s).Contains(q)) return 2;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitTest(e.Location);
            if (hit != _hover) { _hover = hit; Invalidate(); }
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (hit == 0) PickFile();
            else if (hit == 1) PickFolder();
            else if (hit == 2) { DialogResult = DialogResult.Cancel; Close(); }
        }

        private void PickFile()
        {
            using (OpenFileDialog od = new OpenFileDialog())
            {
                od.Title = "选择要绑定图标的文件或快捷方式";
                od.Filter = "所有文件 (*.*)|*.*|快捷方式 (*.lnk;*.url)|*.lnk;*.url|程序 (*.exe)|*.exe|网页快捷方式 (*.url)|*.url";
                od.CheckFileExists = true;
                od.Multiselect = false;
                if (od.ShowDialog(this) != DialogResult.OK) return;
                SelectedPath = od.FileName;
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void PickFolder()
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog())
            {
                fb.Description = "选择要绑定图标的文件夹";
                fb.ShowNewFolderButton = false;
                if (fb.ShowDialog(this) != DialogResult.OK) return;
                SelectedPath = fb.SelectedPath;
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    internal sealed class IconRepositoryPage : Panel
    {
        public event Action PinsChanged;
        public event Action GuideRequested;
        private readonly Action<string, bool> _notify;
        private readonly IconRepositoryBanner _banner;
        private readonly IconGalleryBoard _board;
        private readonly PillButton _importButton;
        private readonly PillButton _openButton;
        private readonly PillButton _helpButton;
        private readonly PillButton _iconfontButton;
        private readonly PillButton _codeButton;
        private readonly PanelSearchBox _search;
        private readonly PanelPager _pager;
        private bool _relayouting;
        private int _pageSize = 10;
        private List<IconRepositoryItem> _items = new List<IconRepositoryItem>();
        private List<IconRepositoryItem> _viewItems = new List<IconRepositoryItem>();
        private int _pageIndex;
        private string _query = "";

        public IconRepositoryPage(Action<string, bool> notify)
        {
            _notify = notify;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _banner = new IconRepositoryBanner();
            _board = new IconGalleryBoard();
            _search = new PanelSearchBox("搜索图标名称或类型…", "搜索自定义图标");
            _pager = new PanelPager(true, new int[] { 10, 20, 50, 100 });
            _iconfontButton = new PillButton("搜索 Iconfont", PillButtonStyle.Primary);
            _codeButton = new PillButton("粘贴 SVG 代码", PillButtonStyle.Secondary);
            _importButton = new PillButton("导入 SVG", PillButtonStyle.Secondary);
            _openButton = new PillButton("打开文件夹", PillButtonStyle.Secondary);
            _helpButton = new PillButton("使用说明", PillButtonStyle.Secondary);
            _search.QueryChanged += OnQueryChanged;
            _pager.PageRequested += delegate(int index)
            {
                PanelScrollLayout.ResetToTop(this);
                ShowPage(index);
            };
            _pager.PageSizeRequested += OnPageSizeRequested;
            _helpButton.Click += delegate { if (GuideRequested != null) GuideRequested(); };
            _importButton.Click += OnImportSvg;
            _openButton.Click += OnOpenFolder;
            _iconfontButton.Click += OnSearchIconfont;
            _codeButton.Click += OnPasteSvg;
            _board.RemoveRequested += OnRemoveRequested;
            _board.BindRequested += OnBindRequested;
            Controls.Add(_banner);
            Controls.Add(_importButton);
            Controls.Add(_openButton);
            Controls.Add(_iconfontButton);
            Controls.Add(_codeButton);
            Controls.Add(_helpButton);
            Controls.Add(_search);
            Controls.Add(_board);
            Controls.Add(_pager);
        }

        public void ReleaseGallery()
        {
            _items = new List<IconRepositoryItem>();
            _viewItems = new List<IconRepositoryItem>();
            _board.SetItems(_viewItems);
            _pageIndex = 0;
        }

        public void RefreshState()
        {
            using (PanelScrollLayout.Begin(this))
            {
                List<IconRepositoryItem> items = IconRepository.ListItems();
                int library = 0, desktop = 0;
                for (int i = 0; i < items.Count; i++) { if (items[i].Kind == "library") library++; else desktop++; }
                _banner.SetStats(items.Count, library, desktop);
                _items = items;
                _viewItems = FilterItems(items);
                ShowPage(_pageIndex);
            }
        }

        private void OnQueryChanged(object sender, EventArgs e)
        {
            string query = _search.Query;
            if (string.Equals(query, _query, StringComparison.Ordinal)) return;
            _query = query;
            _pageIndex = 0;
            PanelScrollLayout.ResetToTop(this);
            using (PanelScrollLayout.Begin(this))
            {
                _viewItems = FilterItems(_items);
                ShowPage(0);
            }
        }

        private void OnPageSizeRequested(int size)
        {
            if (size <= 0 || size == _pageSize) return;
            _pageSize = size;
            PanelScrollLayout.ResetToTop(this);
            ShowPage(0);
        }

        internal static bool ContainsQuery(string value, string query)
        {
            return !string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(query) &&
                value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private List<IconRepositoryItem> FilterItems(List<IconRepositoryItem> items)
        {
            List<IconRepositoryItem> result = new List<IconRepositoryItem>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
            {
                IconRepositoryItem item = items[i];
                if (item == null) continue;
                if (string.IsNullOrEmpty(_query) ||
                    ContainsQuery(item.Name, _query) ||
                    ContainsQuery(item.Subtitle, _query) ||
                    ContainsQuery(item.Id, _query) ||
                    ContainsQuery(item.SourcePath, _query) ||
                    ContainsQuery(item.Kind == "library" ? "SVG 图标库 自定义图标" : "桌面图标 桌面自定义图标", _query))
                    result.Add(item);
            }
            return result;
        }

        private void ShowPage(int index)
        {
            using (PanelScrollLayout.Begin(this))
            {
                List<IconRepositoryItem> source = string.IsNullOrEmpty(_query) ? _items : _viewItems;
                int count = source.Count;
                int last = Math.Max(0, (count - 1) / _pageSize);
                _pageIndex = Math.Max(0, Math.Min(last, index));
                int start = _pageIndex * _pageSize;
                int take = Math.Max(0, Math.Min(_pageSize, count - start));
                _board.SetItems(take == 0 ? new List<IconRepositoryItem>() : source.GetRange(start, take));
                _pager.Visible = count > 0;
                _pager.UpdateState(_pageIndex, last + 1, _pageSize, count);
                Relayout();
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        private void Relayout()
        {
            if (_banner == null || _relayouting) return;
            _relayouting = true;
            try
            {
                using (PanelScrollLayout.Begin(this))
                {
                    int x = PanelTheme.P(24);
                    int w = Math.Max(PanelTheme.P(300), ClientSize.Width - PanelTheme.P(48));
                    int gap = PanelTheme.P(8);
                    int height = PanelTheme.P(32);
                    _banner.SetBounds(x, 0, w, PanelTheme.P(50));
                    int top = PanelTheme.P(60);
                    int bx = x;
                    _iconfontButton.SetBounds(bx, top, PanelTheme.P(140), height);
                    bx += PanelTheme.P(140) + gap;
                    _codeButton.SetBounds(bx, top, PanelTheme.P(132), height);
                    bx += PanelTheme.P(132) + gap;
                    _importButton.SetBounds(bx, top, PanelTheme.P(106), height);
                    bx += PanelTheme.P(106) + gap;
                    _openButton.SetBounds(bx, top, PanelTheme.P(106), height);
                    bx += PanelTheme.P(106) + gap;
                    _helpButton.SetBounds(bx, top, PanelTheme.P(106), height);
                    top += height + gap;
                    _search.SetBounds(x, top, w, PanelTheme.P(36));
                    top += PanelTheme.P(36) + gap;
                    int pagerHeight = PanelTheme.P(34);
                    _pager.SetBounds(x, top, w, pagerHeight);
                    top += pagerHeight + gap;
                    int bh = _board.PreferredHeightForWidth(w);
                    _board.SetBounds(x, top, w, bh);
                    int bottom = top + bh + PanelTheme.P(22);
                    AutoScrollMinSize = new Size(0, bottom);
                }
            }
            finally { _relayouting = false; }
        }

        private void OnImportSvg(object sender, EventArgs e)
        {
            using (OpenFileDialog od = new OpenFileDialog())
            {
                od.Title = "导入 SVG 到自定义图标仓库";
                od.Filter = "SVG 图片 (*.svg)|*.svg|所有文件 (*.*)|*.*";
                od.CheckFileExists = true;
                od.Multiselect = true;
                if (od.ShowDialog(FindForm()) != DialogResult.OK) return;
                int imported = 0;
                string lastError = null;
                for (int i = 0; i < od.FileNames.Length; i++)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(od.FileNames[i]);
                        if (fi.Length > CustomIconLibrary.MaxSvgBytes) { lastError = "「" + fi.Name + "」过大（上限约 800 KB）"; continue; }
                        string text = File.ReadAllText(od.FileNames[i], Encoding.UTF8);
                        string error;
                        string id = CustomIconLibrary.ImportSvg(text, Path.GetFileNameWithoutExtension(od.FileNames[i]), out error);
                        if (string.IsNullOrEmpty(id)) lastError = "「" + fi.Name + "」：" + (error ?? "无法导入");
                        else imported++;
                    }
                    catch (Exception ex) { lastError = ex.Message; }
                }
                RefreshState();
                if (_notify != null)
                {
                    if (imported > 0) _notify("已导入 " + imported + " 个 SVG 图标到自定义图标仓库。", true);
                    else _notify(lastError ?? "没有导入任何图标。", false);
                }
            }
        }

        private void OnOpenFolder(object sender, EventArgs e)
        {
            try
            {
                string dir = CustomIcons.IconsDirectory;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                if (_notify != null) _notify("无法打开图标文件夹：" + ex.Message, false);
            }
        }

        private void OnSearchIconfont(object sender, EventArgs e)
        {
            using (IconfontSearchDialog dialog = new IconfontSearchDialog())
            {
                dialog.ShowDialog(FindForm());
                int imported = dialog.ImportedCount;
                if (imported > 0)
                {
                    RefreshState();
                    if (_notify != null) _notify("已从 Iconfont 导入 " + imported + " 个图标到自定义图标仓库。", true);
                }
            }
        }

        private void OnPasteSvg(object sender, EventArgs e)
        {
            using (SvgCodeDialog dialog = new SvgCodeDialog())
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK || string.IsNullOrEmpty(dialog.ResultSvg)) return;
                string error;
                string id = CustomIconLibrary.ImportSvg(dialog.ResultSvg, dialog.ResultName, out error);
                if (string.IsNullOrEmpty(id))
                {
                    if (_notify != null) _notify("导入粘贴的 SVG 失败：" + (error ?? "无法保存图标。"), false);
                    return;
                }
                RefreshState();
                if (_notify != null) _notify("已导入「" + dialog.ResultName + "」到自定义图标仓库。", true);
            }
        }

        private void OnBindRequested(IconRepositoryItem item)
        {
            if (item == null) return;
            string iconName = string.IsNullOrEmpty(item.Name) ? "选中的图标" : item.Name;
            string svgPreview = null;
            try
            {
                if (string.Equals(item.Kind, "library", StringComparison.OrdinalIgnoreCase)) svgPreview = CustomIconLibrary.ReadSvg(item.Id);
                else if (!string.IsNullOrEmpty(item.SvgPath) && File.Exists(item.SvgPath)) svgPreview = File.ReadAllText(item.SvgPath, Encoding.UTF8);
            }
            catch { }
            if (string.IsNullOrEmpty(svgPreview))
            {
                if (_notify != null) _notify("绑定失败：这个图标对应的 SVG 文件已不存在，请刷新后重试。", false);
                RefreshState();
                return;
            }
            string targetPath;
            using (BindTargetDialog picker = new BindTargetDialog(iconName, svgPreview))
            {
                if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
                targetPath = picker.SelectedPath;
            }
            if (string.IsNullOrEmpty(targetPath)) return;
            bool createShortcut = !IconRepository.CanApplyInPlace(targetPath);
            if (createShortcut)
            {
                string ask = "Windows 不支持给普通文件直接设置独立图标。\r\n\r\n要创建一个指向该文件的桌面快捷方式，并把图标「" + iconName + "」绑定到这个快捷方式吗？\r\n\r\n原文件不会被移动或修改。";
                if (MessageBox.Show(FindForm(), ask, "创建带图标的快捷方式", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            string appliedPath;
            bool createdShortcut;
            string error;
            if (!IconRepository.ApplyIconToTarget(item, targetPath, createShortcut, out appliedPath, out createdShortcut, out error))
            {
                if (_notify != null) _notify("绑定失败：" + (error ?? "无法应用这个图标。"), false);
                RefreshState();
                return;
            }
            if (PinsChanged != null) PinsChanged(); else RefreshState();
            bool isFolder = Directory.Exists(appliedPath);
            string label;
            try { label = isFolder ? Path.GetFileName(appliedPath.TrimEnd('\\', '/')) : Path.GetFileName(appliedPath); }
            catch { label = appliedPath; }
            if (string.IsNullOrEmpty(label)) label = appliedPath;
            string success = createdShortcut
                ? "此文件不支持直接改图标，已创建桌面快捷方式「" + label + "」并绑定图标「" + iconName + "」。"
                : "已将图标「" + iconName + "」绑定到「" + label + "」。";
            if (_notify != null) _notify(success, true);
            if (isFolder)
            {
                DialogResult refresh = MessageBox.Show(FindForm(),
                    "图标已应用。\r\nWindows 可能不会立刻刷新文件夹图标，需要重启“资源管理器”。\r\n是否现在重启资源管理器？（会关闭已打开的文件资源管理器窗口）",
                    "图标绑定成功", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (refresh == DialogResult.Yes)
                {
                    string restartError;
                    if (!DesktopIconApplier.RestartExplorer(out restartError) && _notify != null) _notify(restartError ?? "重启资源管理器失败。", false);
                }
            }
        }

        private void OnRemoveRequested(IconRepositoryItem item)
        {
            if (item == null) return;
            string iconName = "「" + (string.IsNullOrEmpty(item.Name) ? "这个图标" : item.Name) + "」";
            if (string.Equals(item.Kind, "desktop", StringComparison.OrdinalIgnoreCase))
            {
                bool mapped = !string.IsNullOrEmpty(item.SourcePath);
                string desktopMessage = mapped
                    ? "要删除桌面自定义图标 " + iconName + " 吗？\r\n\r\n对应的文件夹或快捷方式会恢复成原来的系统图标，并移除已保存的 SVG 图标。\r\n已经绑定到其他文件或转盘常用项的图标副本会保留。\r\n\r\n确定删除吗？"
                    : "要从图标仓库删除桌面自定义图标 " + iconName + " 吗？\r\n\r\n这会移除残留的 SVG 文件。\r\n\r\n确定删除吗？";
                if (MessageBox.Show(FindForm(), desktopMessage, "删除自定义图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                string removeError;
                bool removed = IconRepository.DeleteDesktopIcon(item, out removeError);
                if (PinsChanged != null) PinsChanged(); else RefreshState();
                string removeResult = removed
                    ? (mapped ? "已删除桌面自定义图标 " + iconName + "，桌面图标已恢复默认。" : "已删除桌面自定义图标 " + iconName + "。")
                    : (removeError ?? "删除失败。");
                if (_notify != null) _notify(removeResult, removed);
                return;
            }
            string id = item.Id;
            List<string> usedBy = IconRepository.PinsUsing(id);
            string message;
            if (usedBy.Count > 0)
            {
                message = iconName + " 还被转盘空间的 " + usedBy.Count + " 个常用项引用。\r\n\r\n删除会从图标库移除这个 SVG，并解除这些常用项的图标绑定（显示名称会保留，常用项恢复默认图标）。\r\n已经绑定到文件或快捷方式的图标副本不受影响。\r\n\r\n确定删除吗？";
            }
            else
            {
                message = "要从图标仓库删除 " + iconName + " 吗？\r\n\r\n此操作不会影响已经绑定到文件或快捷方式的图标副本，也不会删除桌面上的自定义图标。";
            }
            if (MessageBox.Show(FindForm(), message, "删除自定义图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string error;
            int unbound;
            bool ok = CustomIconLibrary.RemoveAndUnbind(id, out error, out unbound);
            if (PinsChanged != null) PinsChanged(); else RefreshState();
            string result = ok
                ? (unbound > 0 ? "已删除图标 " + iconName + "，并解除 " + unbound + " 个常用项的绑定。" : "已从 SVG 图标仓库删除 " + iconName + "。")
                : (error ?? "删除失败。");
            if (_notify != null) _notify(result, ok);
        }
    }
}
