using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    internal enum ScreenCaptureSelectionKind
    {
        Rectangle,
        Window
    }

    /// <summary>
    /// Own click-through-free selection overlay: a frozen full-desktop screenshot is dimmed and
    /// the chosen region / window stays bright. Rectangle mode supports drag-to-select; window
    /// mode highlights the topmost real window under the pointer and selects it on click.
    /// </summary>
    internal sealed class ScreenCaptureOverlayForm : Form
    {
        private readonly ScreenCaptureSelectionKind _kind;
        private readonly Rectangle _virtualBounds;
        private readonly Bitmap _snapshot;
        private readonly Bitmap _dimmed;
        private readonly Font _hintFont;
        private readonly Font _labelFont;
        private readonly Font _smallFont;

        private bool _dragging;
        private Point _dragStart;
        private Point _dragCurrent;
        private Rectangle _selectedRectangle;
        private IntPtr _hoverHandle = IntPtr.Zero;
        private Rectangle _hoverRect = Rectangle.Empty;
        private string _hoverTitle = "";
        private IntPtr _selectedWindow = IntPtr.Zero;
        private string _selectedTitle = "";
        private bool _finished;

        private static readonly Color Accent = Color.FromArgb(56, 189, 248);
        private static readonly Color HintBack = Color.FromArgb(222, 15, 23, 42);

        public ScreenCaptureOverlayForm(ScreenCaptureSelectionKind kind)
        {
            _kind = kind;
            _virtualBounds = SystemInformation.VirtualScreen;
            _snapshot = ScreenCaptureEngine.CaptureVirtualScreen();
            _dimmed = BuildDimmed(_snapshot);
            _hintFont = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel);
            _labelFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            _smallFont = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel);

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = _virtualBounds;
            BackColor = Color.Black;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "桌面转盘 · 屏幕选取";
            Cursor = kind == ScreenCaptureSelectionKind.Rectangle ? Cursors.Cross : Cursors.Hand;
        }

        public Rectangle SelectedRectangle { get { return _selectedRectangle; } }
        public IntPtr SelectedWindow { get { return _selectedWindow; } }
        public string SelectedWindowTitle { get { return _selectedTitle; } }

        /// <summary>Returns a detached bitmap cropped from the frozen desktop snapshot.</summary>
        public Bitmap CreateSelectedBitmap()
        {
            Rectangle local = new Rectangle(_selectedRectangle.X - _virtualBounds.X,
                                            _selectedRectangle.Y - _virtualBounds.Y,
                                            _selectedRectangle.Width, _selectedRectangle.Height);
            local.Intersect(new Rectangle(0, 0, _snapshot.Width, _snapshot.Height));
            if (local.Width <= 0 || local.Height <= 0) throw new InvalidOperationException("选择的截图区域无效。");
            return _snapshot.Clone(local, PixelFormat.Format24bppRgb);
        }

        private static Bitmap BuildDimmed(Bitmap source)
        {
            Bitmap bmp = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.DrawImageUnscaled(source, 0, 0);
                using (SolidBrush veil = new SolidBrush(Color.FromArgb(118, 5, 10, 20)))
                    g.FillRectangle(veil, 0, 0, bmp.Width, bmp.Height);
            }
            return bmp;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            BringToFront();
            if (_kind == ScreenCaptureSelectionKind.Window)
                UpdateHover(Cursor.Position);
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                CancelSelection();
            }
            else if (e.KeyCode == Keys.Enter && _kind == ScreenCaptureSelectionKind.Window && _hoverHandle != IntPtr.Zero)
            {
                e.Handled = true;
                ChooseWindow();
            }
        }

        private void CancelSelection()
        {
            if (_finished) return;
            _finished = true;
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void ChooseWindow()
        {
            if (_finished || _hoverHandle == IntPtr.Zero) return;
            _finished = true;
            _selectedWindow = _hoverHandle;
            _selectedTitle = _hoverTitle;
            DialogResult = DialogResult.OK;
            Close();
        }

        private Point ClampToClient(Point p)
        {
            return new Point(Math.Max(0, Math.Min(ClientSize.Width - 1, p.X)),
                             Math.Max(0, Math.Min(ClientSize.Height - 1, p.Y)));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_finished) return;
            if (e.Button == MouseButtons.Right) { CancelSelection(); return; }
            if (e.Button != MouseButtons.Left) return;
            if (_kind == ScreenCaptureSelectionKind.Rectangle)
            {
                _dragStart = ClampToClient(e.Location);
                _dragCurrent = _dragStart;
                _dragging = true;
                Invalidate();
            }
            else
            {
                UpdateHover(PointToScreen(e.Location));
                ChooseWindow();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_finished) return;
            if (_kind == ScreenCaptureSelectionKind.Rectangle)
            {
                if (_dragging)
                {
                    Point p = ClampToClient(e.Location);
                    if (p != _dragCurrent) { _dragCurrent = p; Invalidate(); }
                }
            }
            else
            {
                UpdateHover(PointToScreen(e.Location));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_finished || _kind != ScreenCaptureSelectionKind.Rectangle || !_dragging || e.Button != MouseButtons.Left) return;
            _dragging = false;
            Point end = ClampToClient(e.Location);
            Rectangle clientRect = Rectangle.FromLTRB(Math.Min(_dragStart.X, end.X), Math.Min(_dragStart.Y, end.Y),
                                                      Math.Max(_dragStart.X, end.X) + 1, Math.Max(_dragStart.Y, end.Y) + 1);
            if (clientRect.Width < 3 || clientRect.Height < 3)
            {
                Invalidate();
                return;
            }
            _selectedRectangle = new Rectangle(clientRect.X + _virtualBounds.X, clientRect.Y + _virtualBounds.Y, clientRect.Width, clientRect.Height);
            _finished = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void UpdateHover(Point screenPoint)
        {
            IntPtr h = ScreenCaptureNative.FindWindowAt(screenPoint);
            if (h == _hoverHandle) return;
            _hoverHandle = h;
            if (h == IntPtr.Zero)
            {
                _hoverRect = Rectangle.Empty;
                _hoverTitle = "";
            }
            else
            {
                _hoverRect = ScreenCaptureNative.GetWindowBounds(h);
                _hoverTitle = ScreenCaptureNative.GetWindowTitle(h);
            }
            Invalidate();
        }

        private Rectangle ScreenToClientRect(Rectangle screenRect)
        {
            return new Rectangle(screenRect.X - _virtualBounds.X, screenRect.Y - _virtualBounds.Y, screenRect.Width, screenRect.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(_dimmed, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            if (_kind == ScreenCaptureSelectionKind.Window)
            {
                if (_hoverHandle != IntPtr.Zero && !_hoverRect.IsEmpty)
                {
                    Rectangle r = ScreenToClientRect(_hoverRect);
                    Rectangle visible = Rectangle.Intersect(r, new Rectangle(0, 0, _snapshot.Width, _snapshot.Height));
                    if (visible.Width > 0 && visible.Height > 0)
                    {
                        GraphicsState state = g.Save();
                        g.SetClip(visible, CombineMode.Intersect);
                        g.DrawImageUnscaled(_snapshot, 0, 0);
                        g.Restore(state);
                        using (Pen border = new Pen(Accent, 3f)) g.DrawRectangle(border, visible.X, visible.Y, Math.Max(1, visible.Width - 1), Math.Max(1, visible.Height - 1));
                        string label = TrimTitle(_hoverTitle) + "    " + _hoverRect.Width + " × " + _hoverRect.Height;
                        DrawPill(g, label, _labelFont, visible.Left + 8, visible.Top + 8, Color.FromArgb(225, 15, 23, 42), Color.White, visible.Width - 16);
                    }
                }
                DrawHint(g, "单击选择要截图的窗口   ·   右键或 Esc 取消");
            }
            else
            {
                if (_dragging)
                {
                    Rectangle r = Rectangle.FromLTRB(Math.Min(_dragStart.X, _dragCurrent.X), Math.Min(_dragStart.Y, _dragCurrent.Y),
                                                     Math.Max(_dragStart.X, _dragCurrent.X) + 1, Math.Max(_dragStart.Y, _dragCurrent.Y) + 1);
                    Rectangle visible = Rectangle.Intersect(r, new Rectangle(0, 0, _snapshot.Width, _snapshot.Height));
                    if (visible.Width > 0 && visible.Height > 0)
                    {
                        GraphicsState state = g.Save();
                        g.SetClip(visible, CombineMode.Intersect);
                        g.DrawImageUnscaled(_snapshot, 0, 0);
                        g.Restore(state);
                        using (Pen border = new Pen(Accent, 2.5f)) g.DrawRectangle(border, visible.X, visible.Y, Math.Max(1, visible.Width - 1), Math.Max(1, visible.Height - 1));
                        string size = visible.Width + " × " + visible.Height;
                        SizeF sz = g.MeasureString(size, _smallFont);
                        int lx = visible.Right - (int)sz.Width - 20;
                        int ly = visible.Bottom + 8;
                        if (ly + (int)sz.Height + 16 > ClientSize.Height) ly = visible.Bottom - (int)sz.Height - 20;
                        if (lx < 8) lx = visible.Left + 8;
                        DrawPill(g, size, _smallFont, lx, ly, Color.FromArgb(230, 15, 23, 42), Color.White, 400);
                    }
                }
                else
                {
                    DrawHint(g, "拖动鼠标选择截图区域   ·   右键或 Esc 取消");
                }
            }
        }

        private static string TrimTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return "窗口";
            title = title.Trim();
            return title.Length > 46 ? title.Substring(0, 45) + "…" : title;
        }

        private void DrawHint(Graphics g, string text)
        {
            SizeF sz = g.MeasureString(text, _hintFont);
            int w = (int)Math.Ceiling(sz.Width) + 40;
            int h = (int)Math.Ceiling(sz.Height) + 22;
            int x = (ClientSize.Width - w) / 2;
            int y = 34;
            using (GraphicsPath path = RoundRect(new Rectangle(x, y, w, h), 12))
            using (SolidBrush brush = new SolidBrush(HintBack))
            using (Pen edge = new Pen(Color.FromArgb(110, 148, 163, 184), 1f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(241, 245, 249)))
            {
                g.FillPath(brush, path);
                g.DrawPath(edge, path);
                g.DrawString(text, _hintFont, tb, x + 19, y + 10);
            }
        }

        private static void DrawPill(Graphics g, string text, Font font, int x, int y, Color back, Color fore, int maxWidth)
        {
            SizeF sz = g.MeasureString(text, font);
            int width = (int)Math.Ceiling(sz.Width) + 22;
            if (maxWidth > 0 && width > maxWidth) width = Math.Max(40, maxWidth);
            int height = (int)Math.Ceiling(sz.Height) + 12;
            Rectangle box = new Rectangle(x, y, width, height);
            using (GraphicsPath path = RoundRect(box, 8))
            using (SolidBrush b = new SolidBrush(back))
            {
                g.FillPath(b, path);
                using (Region old = g.Clip)
                using (Region clip = new Region(path))
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    using (SolidBrush tb = new SolidBrush(fore)) g.DrawString(text, font, tb, x + 11, y + 6);
                    g.Clip = old;
                }
            }
        }

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            GraphicsPath p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_snapshot != null) _snapshot.Dispose();
                if (_dimmed != null) _dimmed.Dispose();
                if (_hintFont != null) _hintFont.Dispose();
                if (_labelFont != null) _labelFont.Dispose();
                if (_smallFont != null) _smallFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
