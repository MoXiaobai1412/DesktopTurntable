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
        public event Action<string> RemoveRequested;
        private List<IconRepositoryItem> _items = new List<IconRepositoryItem>();
        private List<Bitmap> _previews = new List<Bitmap>();
        private int _hoverIndex = -1;
        private int _hoverDelete = -1;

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
                PanelTheme.DrawText(g, "在常用项行点「编辑」上传 SVG，或用右键「更改图标」设置桌面图标后，这里会自动收录。", PanelTheme.GetFont(12f), PanelTheme.TextSecondary, 0f, 52f, w, 22f, StringAlignment.Center, StringAlignment.Center);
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
                string idText = item.Kind == "library" ? "SVG 图标库 · " + item.Id.Substring(0, Math.Min(10, item.Id.Length)) + "…" : "已应用到桌面";
                PanelTheme.DrawText(g, idText, PanelTheme.GetFont(10.5f), PanelTheme.TextMuted, textX, card.Y + 64f, textW, 16f, StringAlignment.Near, StringAlignment.Center, false, true);
                if (item.Removable)
                {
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
            if (idx >= 0 && _items[idx].Removable && DeleteRect(idx, PanelTheme.UiScale).Contains(new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale))) del = idx;
            if (idx != _hoverIndex || del != _hoverDelete) { _hoverIndex = idx; _hoverDelete = del; Invalidate(); }
            Cursor = del >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1 || _hoverDelete != -1) { _hoverIndex = -1; _hoverDelete = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitIndex(e.X, e.Y);
            if (idx >= 0 && _items[idx].Removable && DeleteRect(idx, PanelTheme.UiScale).Contains(new PointF(e.X / PanelTheme.UiScale, e.Y / PanelTheme.UiScale)))
            {
                if (RemoveRequested != null) RemoveRequested(_items[idx].Id);
            }
        }
    }

    internal sealed class IconRepositoryPage : Panel
    {
        private readonly Action<string, bool> _notify;
        private readonly IconRepositoryBanner _banner;
        private readonly IconGalleryBoard _board;
        private readonly PillButton _importButton;
        private readonly PillButton _openButton;
        private bool _relayouting;

        public IconRepositoryPage(Action<string, bool> notify)
        {
            _notify = notify;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _banner = new IconRepositoryBanner();
            _board = new IconGalleryBoard();
            _importButton = new PillButton("导入 SVG 到仓库", PillButtonStyle.Primary);
            _openButton = new PillButton("打开图标文件夹", PillButtonStyle.Secondary);
            _importButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _openButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _importButton.Click += OnImportSvg;
            _openButton.Click += OnOpenFolder;
            _board.RemoveRequested += OnRemoveRequested;
            Controls.Add(_banner);
            Controls.Add(_importButton);
            Controls.Add(_openButton);
            Controls.Add(_board);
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
                _importButton.SetBounds(x + w - bw - PanelTheme.P(6) - bw, by, bw, PanelTheme.P(34));
                _openButton.SetBounds(x + w - bw, by, bw, PanelTheme.P(34));
                int top = PanelTheme.P(174);
                int bh = _board.PreferredHeightForWidth(w);
                _board.SetBounds(x, top, w, bh);
                int bottom = top + bh + PanelTheme.P(20);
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

        private void OnRemoveRequested(string id)
        {
            bool used = false;
            List<string> pins = SpacePins.Load();
            for (int i = 0; i < pins.Count; i++)
            {
                SpacePinProfile profile = SpacePinStore.Get(pins[i]);
                if (string.Equals(profile.IconId, id, StringComparison.OrdinalIgnoreCase)) used = true;
            }
            if (used)
            {
                if (_notify != null) _notify("该图标正被常用项使用，请先在常用项编辑中恢复默认图标。", false);
                return;
            }
            if (MessageBox.Show(FindForm(), "要从图标仓库删除这个 SVG 图标吗？\r\n此操作不会影响已上传到桌面文件夹的图标。", "删除自定义图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string error;
            bool ok = CustomIconLibrary.Remove(id, out error);
            RefreshState();
            if (_notify != null) _notify(ok ? "已从 SVG 图标仓库删除该图标。" : (error ?? "删除失败。"), ok);
        }
    }
}
