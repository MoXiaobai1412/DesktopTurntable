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
            RectangleF card = new RectangleF(1f, 1f, w - 2f, h - 2f);
            using (LinearGradientBrush brush = new LinearGradientBrush(card, Color.FromArgb(30, 64, 175), Color.FromArgb(8, 145, 178), 10f))
                using (GraphicsPath path = PanelTheme.RoundPath(card, 18f)) g.FillPath(brush, path);
            using (SolidBrush deco = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
            {
                g.FillEllipse(deco, w - 230f, -90f, 320f, 320f);
                g.FillEllipse(deco, w - 130f, 10f, 190f, 190f);
            }
            using (Pen ring = new Pen(Color.FromArgb(75, 255, 255, 255), 2f))
            {
                g.DrawEllipse(ring, w - 122f, 10f, 94f, 94f);
                g.DrawEllipse(ring, w - 108f, 24f, 66f, 66f);
                g.DrawEllipse(ring, w - 98f, 34f, 46f, 46f);
            }
            PanelTheme.DrawText(g, "自定义图标仓库", PanelTheme.GetFont(22f, FontStyle.Bold), Color.White, 28f, 18f, w - 190f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "查看桌面自定义图标，以及上传并收藏到常用项的 SVG 图标。", PanelTheme.GetFont(12.5f), Color.FromArgb(230, 255, 255, 255), 28f, 52f, w - 190f, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
            string stats = "全部 " + _total + " 个   ·   SVG 图标库 " + _library + " 个   ·   桌面自定义 " + _desktop + " 个";
            RectangleF statRect = new RectangleF(28f, 78f, Math.Min(w - 56f, 380f), 22f);
            PanelTheme.FillRound(g, statRect, 11f, Color.FromArgb(40, 255, 255, 255));
            PanelTheme.DrawText(g, stats, PanelTheme.GetFont(11.5f, FontStyle.Bold), Color.White, statRect.X, statRect.Y, statRect.Width, statRect.Height, StringAlignment.Center, StringAlignment.Center);
        }
    }

    internal sealed class IconGalleryBoard : Control
    {
        public event Action<IconRepositoryItem> RemoveRequested;
        public event Action<IconRepositoryItem> BindRequested;
        private List<IconRepositoryItem> _items = new List<IconRepositoryItem>();
        private List<Bitmap> _previews = new List<Bitmap>();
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
            for (int i = 0; i < _previews.Count; i++)
            {
                if (_previews[i] != null) { try { _previews[i].Dispose(); } catch { } }
            }
            _previews.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                Bitmap bmp = null;
                try { bmp = SvgRenderer.RenderFile(_items[i].SvgPath, 96); } catch { bmp = null; }
                _previews.Add(bmp);
            }
            _hoverIndex = -1;
            _hoverDelete = -1;
            _hoverBind = -1;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < _previews.Count; i++) { if (_previews[i] != null) { try { _previews[i].Dispose(); } catch { } } }
                _previews.Clear();
            }
            base.Dispose(disposing);
        }

        private int Columns { get { return Width >= PanelTheme.P(560) ? 2 : 1; } }

        public int PreferredHeightForWidth(int widthPx)
        {
            int cols = widthPx >= PanelTheme.P(560) ? 2 : 1;
            int rows = Math.Max(1, (_items.Count + cols - 1) / cols);
            float rowStep = 98f + 10f;
            return PanelTheme.P(Math.Max(110f, rows * rowStep));
        }

        private RectangleF CardRect(int index, float s)
        {
            float w = Width / s;
            int cols = Columns;
            float gap = 10f;
            float cw = (w - gap * (cols - 1)) / cols;
            int row = index / cols;
            int col = index % cols;
            return new RectangleF(col * (cw + gap), row * (98f + gap), cw, 98f);
        }

        private RectangleF DeleteRect(int index, float s)
        {
            RectangleF card = CardRect(index, s);
            return new RectangleF(card.Right - 58f, card.Y + 44f, 48f, 26f);
        }

        private RectangleF BindRect(int index, float s)
        {
            RectangleF card = CardRect(index, s);
            return new RectangleF(card.Right - 58f, card.Y + 12f, 48f, 26f);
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
                RectangleF empty = new RectangleF(0.5f, 0.5f, w - 1f, 98f);
                PanelTheme.FillRound(g, empty, 16f, PanelTheme.Card);
                PanelTheme.DrawRound(g, empty, 16f, PanelTheme.Border, 1f);
                PanelTheme.DrawText(g, "图标仓库还是空的", PanelTheme.GetFont(15f, FontStyle.Bold), PanelTheme.TextPrimary, 0f, 22f, w, 24f, StringAlignment.Center, StringAlignment.Center);
                PanelTheme.DrawText(g, "点右上角「导入 SVG 到仓库」，或在常用项「编辑」上传、用右键「更改图标」保存后，这里会自动收录。", PanelTheme.GetFont(12f), PanelTheme.TextSecondary, 0f, 52f, w, 22f, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            for (int i = 0; i < _items.Count; i++)
            {
                IconRepositoryItem item = _items[i];
                RectangleF card = CardRect(i, s);
                bool hover = i == _hoverIndex;
                PanelTheme.FillRound(g, card, 15f, hover ? PanelTheme.CardSoft : PanelTheme.Card);
                PanelTheme.DrawRound(g, card, 15f, hover ? PanelTheme.BorderStrong : PanelTheme.Border, 1f);

                RectangleF tile = new RectangleF(card.X + 14f, card.Y + 21f, 56f, 56f);
                using (LinearGradientBrush brush = new LinearGradientBrush(tile, Color.FromArgb(30, 41, 59), Color.FromArgb(51, 65, 85), 125f))
                using (GraphicsPath tilePath = PanelTheme.RoundPath(tile, 15f)) g.FillPath(brush, tilePath);
                if (i < _previews.Count && _previews[i] != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_previews[i], new RectangleF(tile.X + 7f, tile.Y + 7f, 42f, 42f));
                }

                float textX = tile.Right + 13f;
                float reserve = item.Removable ? 70f : 14f;
                float textW = Math.Max(40f, card.Right - reserve - textX);
                PanelTheme.DrawText(g, item.Name, PanelTheme.GetFont(14f, FontStyle.Bold), PanelTheme.TextPrimary, textX, card.Y + 18f, textW, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, item.Subtitle, PanelTheme.GetFont(11f), PanelTheme.TextSecondary, textX, card.Y + 44f, textW, 18f, StringAlignment.Near, StringAlignment.Center, false, true);
                string idText = item.Kind == "library" ? "SVG 图标库 · " + item.Id.Substring(0, Math.Min(10, item.Id.Length)) + "…" : (string.IsNullOrEmpty(item.SourcePath) ? "未关联桌面路径" : "已应用到桌面 · 可还原");
                PanelTheme.DrawText(g, idText, PanelTheme.GetFont(10.5f), PanelTheme.TextMuted, textX, card.Y + 64f, textW, 16f, StringAlignment.Near, StringAlignment.Center, false, true);
                if (item.Removable)
                {
                    RectangleF br = BindRect(i, s);
                    bool bh = _hoverBind == i;
                    PanelTheme.FillRound(g, br, 8f, bh ? Color.FromArgb(191, 219, 254) : PanelTheme.AccentSoft);
                    PanelTheme.DrawText(g, "绑定", PanelTheme.GetFont(11f, FontStyle.Bold), PanelTheme.Accent, br.X, br.Y, br.Width, br.Height, StringAlignment.Center, StringAlignment.Center);
                    RectangleF dr = DeleteRect(i, s);
                    bool dh = _hoverDelete == i;
                    PanelTheme.FillRound(g, dr, 8f, dh ? Color.FromArgb(254, 226, 226) : PanelTheme.DangerSoft);
                    PanelTheme.DrawText(g, "删除", PanelTheme.GetFont(11f, FontStyle.Bold), PanelTheme.Danger, dr.X, dr.Y, dr.Width, dr.Height, StringAlignment.Center, StringAlignment.Center);
                }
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
            PanelTheme.FillRound(g, card, 16f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 16f, PanelTheme.Border, 1f);
            PanelTheme.DrawText(g, "图标绑定教程", PanelTheme.GetFont(15f, FontStyle.Bold), PanelTheme.TextPrimary, 24f, 14f, 220f, 26f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "复制粘贴 SVG，三步把喜欢的图标绑定到常用项", PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary, 24f, 38f, w - 48f, 18f, StringAlignment.Near, StringAlignment.Center);

            string[] numbers = { "01", "02", "03" };
            string[] titles = { "找图标", "复制 SVG 代码", "粘贴或绑定到常用项" };
            string[] bodies =
            {
                "打开阿里巴巴矢量图标库 iconfont.cn，搜索图标并下载 SVG 文件；也可以在「自定义图标」页直接导入 SVG。",
                "用记事本或 VS Code 打开下载的 .svg 文件，全选复制 <svg …>…</svg> 代码；也可以直接保存 .svg 文件上传。",
                "右键文件夹或快捷方式 →「更改图标」，在左侧编辑框粘贴 SVG 代码；或在常用项「编辑」中点「从图标库选择」，也可以直接点仓库卡片的「绑定」。"
            };
            Color[] accents = { PanelTheme.Accent, Color.FromArgb(124, 58, 237), Color.FromArgb(13, 148, 136) };
            Color[] softs = { PanelTheme.AccentSoft, Color.FromArgb(245, 243, 255), Color.FromArgb(240, 253, 250) };
            float gap = 12f;
            float innerW = w - 48f;
            float colW = (innerW - gap * 2f) / 3f;
            float boxTop = 62f;
            float boxH = Math.Max(70f, h - boxTop - 14f);
            for (int i = 0; i < 3; i++)
            {
                float x = 24f + i * (colW + gap);
                RectangleF box = new RectangleF(x, boxTop, colW, boxH);
                PanelTheme.FillRound(g, box, 13f, PanelTheme.CardSoft);
                PanelTheme.DrawRound(g, box, 13f, PanelTheme.Border, 1f);
                PanelTheme.FillRound(g, new RectangleF(x + 12f, boxTop + 12f, 30f, 20f), 10f, softs[i]);
                PanelTheme.DrawText(g, numbers[i], PanelTheme.GetFont(10.5f, FontStyle.Bold), accents[i], x + 12f, boxTop + 12f, 30f, 20f, StringAlignment.Center, StringAlignment.Center);
                PanelTheme.DrawText(g, titles[i], PanelTheme.GetFont(13f, FontStyle.Bold), accents[i], x + 50f, boxTop + 9f, colW - 60f, 26f, StringAlignment.Near, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, bodies[i], PanelTheme.GetFont(11.2f), PanelTheme.TextSecondary, x + 13f, boxTop + 42f, colW - 26f, Math.Max(24f, boxH - 50f), StringAlignment.Near, StringAlignment.Near, true, true);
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
            RectangleF hero = new RectangleF(0, 0, w, 100f);
            using (LinearGradientBrush brush = new LinearGradientBrush(hero, Color.FromArgb(30, 64, 175), Color.FromArgb(8, 145, 178), 12f))
                g.FillRectangle(brush, hero);
            using (SolidBrush deco = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
            {
                g.FillEllipse(deco, w - 180f, -70f, 220f, 220f);
                g.FillEllipse(deco, w - 88f, 22f, 110f, 110f);
            }
            PanelTheme.DrawText(g, "绑定到常用项", PanelTheme.GetFont(21f, FontStyle.Bold), Color.White, 28f, 16f, w - 56f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "将图标「" + _iconName + "」绑定到哪个常用项？点击即可生效。", PanelTheme.GetFont(12f), Color.FromArgb(230, 255, 255, 255), 28f, 53f, w - 56f, 22f, StringAlignment.Near, StringAlignment.Center, false, true);

            if (_pins.Count == 0)
            {
                PanelTheme.DrawText(g, "转盘空间还没有常用项", PanelTheme.GetFont(14f, FontStyle.Bold), PanelTheme.TextPrimary, 24f, 122f, w - 48f, 26f, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            for (int i = 0; i < _pins.Count; i++)
            {
                RectangleF row = RowRect(i, s);
                bool hover = i == _hover;
                PanelTheme.FillRound(g, row, 13f, hover ? PanelTheme.AccentSoft : PanelTheme.Card);
                PanelTheme.DrawRound(g, row, 13f, hover ? PanelTheme.AccentBright : PanelTheme.Border, hover ? 1.4f : 1f);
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

    internal sealed class IconRepositoryPage : Panel
    {
        public event Action PinsChanged;
        private readonly Action<string, bool> _notify;
        private readonly IconRepositoryBanner _banner;
        private readonly IconGalleryBoard _board;
        private readonly IconGuideCard _guide;
        private readonly PillButton _importButton;
        private readonly PillButton _openButton;
        private readonly PillButton _iconfontButton;
        private bool _relayouting;

        public IconRepositoryPage(Action<string, bool> notify)
        {
            _notify = notify;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _banner = new IconRepositoryBanner();
            _board = new IconGalleryBoard();
            _guide = new IconGuideCard();
            _importButton = new PillButton("导入 SVG 到仓库", PillButtonStyle.Primary);
            _openButton = new PillButton("打开图标文件夹", PillButtonStyle.Secondary);
            _iconfontButton = new PillButton("阿里巴巴图标库 ↗", PillButtonStyle.Secondary);
            _importButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _openButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _iconfontButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _importButton.Click += OnImportSvg;
            _openButton.Click += OnOpenFolder;
            _iconfontButton.Click += OnOpenIconfont;
            _board.RemoveRequested += OnRemoveRequested;
            _board.BindRequested += OnBindRequested;
            Controls.Add(_banner);
            Controls.Add(_importButton);
            Controls.Add(_openButton);
            Controls.Add(_iconfontButton);
            Controls.Add(_board);
            Controls.Add(_guide);
        }

        public void RefreshState()
        {
            List<IconRepositoryItem> items = IconRepository.ListItems();
            int library = 0, desktop = 0;
            for (int i = 0; i < items.Count; i++) { if (items[i].Kind == "library") library++; else desktop++; }
            _banner.SetStats(items.Count, library, desktop);
            _board.SetItems(items);
            Relayout();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        private void Relayout()
        {
            if (_banner == null || _relayouting) return;
            _relayouting = true;
            try
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(300), Width - PanelTheme.P(48));
                _banner.SetBounds(x, PanelTheme.P(2), w, PanelTheme.P(114));
                int by = PanelTheme.P(128);
                int bw = PanelTheme.P(146);
                _iconfontButton.SetBounds(x + w - bw - PanelTheme.P(6) - bw - PanelTheme.P(6) - bw, by, bw, PanelTheme.P(34));
                _importButton.SetBounds(x + w - bw - PanelTheme.P(6) - bw, by, bw, PanelTheme.P(34));
                _openButton.SetBounds(x + w - bw, by, bw, PanelTheme.P(34));
                int top = PanelTheme.P(174);
                int bh = _board.PreferredHeightForWidth(w);
                _board.SetBounds(x, top, w, bh);
                int guideTop = top + bh + PanelTheme.P(18);
                int gh = PanelTheme.P(216);
                _guide.SetBounds(x, guideTop, w, gh);
                int bottom = guideTop + gh + PanelTheme.P(22);
                AutoScrollMinSize = Size.Empty;
                AutoScrollPosition = Point.Empty;
                PerformLayout();
                AutoScrollMinSize = new Size(0, bottom);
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

        private void OnOpenIconfont(object sender, EventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = IconRepository.IconfontUrl, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                if (_notify != null) _notify("无法打开浏览器，请手动访问 " + IconRepository.IconfontUrl + "（" + ex.Message + "）", false);
            }
        }

        private void OnBindRequested(IconRepositoryItem item)
        {
            if (item == null) return;
            string iconName = string.IsNullOrEmpty(item.Name) ? "选中的图标" : item.Name;
            List<string> pins = SpacePins.Load();
            if (pins.Count == 0)
            {
                if (_notify != null) _notify("转盘空间还没有常用项，请先到「转盘空间」添加文件夹、应用或网址。", false);
                return;
            }
            string targetPin;
            using (BindPinDialog picker = new BindPinDialog(pins, iconName))
            {
                if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
                targetPin = picker.SelectedPin;
            }
            if (string.IsNullOrEmpty(targetPin)) return;
            // Library cards already carry their content id. A desktop customization is
            // imported into the reusable library first, then the pin points at that copy.
            string error;
            string libraryId = IconRepository.EnsureLibraryIcon(item, out error);
            if (string.IsNullOrEmpty(libraryId))
            {
                if (_notify != null) _notify("绑定失败：" + (error ?? "无法读取这个图标。"), false);
                RefreshState();
                return;
            }
            SpacePinProfile oldProfile = SpacePinStore.Get(targetPin);
            if (!SpacePinStore.Set(targetPin, oldProfile.DisplayName, libraryId))
            {
                if (_notify != null) _notify("绑定失败：无法写入 " + SpacePinStore.MetadataFile + "，请检查权限。", false);
                RefreshState();
                return;
            }
            string targetName = SpacePinStore.EffectiveName(targetPin);
            if (PinsChanged != null) PinsChanged(); else RefreshState();
            if (_notify != null) _notify("已将图标「" + iconName + "」绑定到常用项「" + targetName + "」。", true);
        }

        private void OnRemoveRequested(IconRepositoryItem item)
        {
            if (item == null) return;
            string iconName = "「" + (string.IsNullOrEmpty(item.Name) ? "这个图标" : item.Name) + "」";
            if (string.Equals(item.Kind, "desktop", StringComparison.OrdinalIgnoreCase))
            {
                bool mapped = !string.IsNullOrEmpty(item.SourcePath);
                string desktopMessage = mapped
                    ? "要删除桌面自定义图标 " + iconName + " 吗？\r\n\r\n对应的桌面文件夹或快捷方式会恢复成原来的系统图标，并移除已保存的 SVG 图标。\r\n如果曾把该图标绑定到常用项，图标库中的副本会保留，绑定不受影响。\r\n\r\n确定删除吗？"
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
                message = iconName + " 正被 " + usedBy.Count + " 个常用项使用。\r\n\r\n删除会同时解除这些常用项的图标绑定（显示名称会保留，并恢复默认图标），然后从图标仓库移除这个 SVG。\r\n\r\n确定删除吗？";
            }
            else
            {
                message = "要从图标仓库删除 " + iconName + " 吗？\r\n\r\n此操作不会影响已应用到桌面的自定义图标。";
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
