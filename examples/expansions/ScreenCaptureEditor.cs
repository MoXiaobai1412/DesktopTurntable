using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    internal enum CaptureTool
    {
        Pen,
        Marker,
        Rectangle,
        Arrow,
        Text
    }

    internal enum CaptureAnnotationKind
    {
        Pen,
        Marker,
        Rectangle,
        Arrow,
        Text
    }

    /// <summary>A single annotation, stored in image pixel coordinates.</summary>
    internal sealed class CaptureAnnotation
    {
        public CaptureAnnotationKind Kind;
        public Color Color;
        public float Width;
        public readonly List<PointF> Points = new List<PointF>();
        public string Text = "";
        public float FontSize = 28f;

        public CaptureAnnotation(CaptureAnnotationKind kind, Color color, float width)
        {
            Kind = kind;
            Color = color;
            Width = width;
        }

        public void Draw(Graphics g)
        {
            if (Kind == CaptureAnnotationKind.Text)
            {
                DrawText(g);
                return;
            }
            if (Points.Count == 0) return;
            if (Kind == CaptureAnnotationKind.Pen || Kind == CaptureAnnotationKind.Marker)
            {
                Color c = Kind == CaptureAnnotationKind.Marker
                    ? Color.FromArgb(108, Color.R, Color.G, Color.B) : Color;
                using (Pen pen = new Pen(c, Width))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    if (Points.Count == 1)
                    {
                        using (SolidBrush dotBrush = new SolidBrush(c))
                            g.FillEllipse(dotBrush, Points[0].X - Width / 2f, Points[0].Y - Width / 2f, Width, Width);
                    }
                    else
                    {
                        PointF[] pts = new PointF[Points.Count];
                        for (int i = 0; i < pts.Length; i++)
                        {
                            pts[i] = Points[i];
                            if (Kind == CaptureAnnotationKind.Marker) { pts[i].Y += 1.5f; }
                        }
                        g.DrawLines(pen, pts);
                    }
                }
                return;
            }
            if (Points.Count < 2) return;
            PointF a = Points[0];
            PointF b = Points[Points.Count - 1];
            if (Kind == CaptureAnnotationKind.Rectangle)
            {
                RectangleF r = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(28, Color.R, Color.G, Color.B)))
                    g.FillRectangle(fill, r);
                using (Pen pen = new Pen(Color, Width))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
                return;
            }
            if (Kind == CaptureAnnotationKind.Arrow)
            {
                float dx = b.X - a.X;
                float dy = b.Y - a.Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len < 1.5f) return;
                float ux = dx / len;
                float uy = dy / len;
                float head = Math.Max(12f, Width * 4.5f);
                if (head > len * 0.85f) head = len * 0.85f;
                float half = head * 0.48f;
                PointF baseCenter = new PointF(b.X - ux * head, b.Y - uy * head);
                PointF left = new PointF(baseCenter.X - uy * half, baseCenter.Y + ux * half);
                PointF right = new PointF(baseCenter.X + uy * half, baseCenter.Y - ux * half);
                using (Pen pen = new Pen(Color, Width))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, a, new PointF(b.X - ux * head * 0.72f, b.Y - uy * head * 0.72f));
                }
                using (SolidBrush brush = new SolidBrush(Color))
                    g.FillPolygon(brush, new PointF[] { b, left, right });
            }
        }

        private void DrawText(Graphics g)
        {
            if (string.IsNullOrEmpty(Text)) return;
            using (Font font = new Font("Microsoft YaHei UI", FontSize, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat fmt = new StringFormat(StringFormatFlags.LineLimit))
            {
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                SizeF measured = g.MeasureString(Text, font, 12000, fmt);
                float pad = FontSize * 0.24f;
                RectangleF box = new RectangleF(Points[0].X, Points[0].Y, measured.Width + pad * 2, measured.Height + pad * 1.4f);
                using (SolidBrush back = new SolidBrush(Color.FromArgb(150, 15, 23, 42)))
                    g.FillRectangle(back, box);
                using (SolidBrush brush = new SolidBrush(Color))
                    g.DrawString(Text, font, brush, box.X + pad, box.Y + pad * 0.55f, fmt);
            }
        }
    }

    internal sealed class CaptureCanvasPanel : Panel
    {
        public CaptureCanvasPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            BackColor = Color.FromArgb(10, 17, 31);
        }
    }

    internal sealed class CaptureTextDialog : Form
    {
        private readonly TextBox _box;
        public string Value { get { return _box.Text.Trim(); } }

        public CaptureTextDialog(string initial)
        {
            Text = "添加文字标注";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            TopMost = true;
            ClientSize = new Size(460, 180);
            BackColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Microsoft YaHei UI", 10f);
            KeyPreview = true;

            Label label = new Label();
            label.Text = "输入要标注的文字：";
            label.AutoSize = true;
            label.ForeColor = Color.FromArgb(30, 41, 59);
            label.Location = new Point(20, 16);
            Controls.Add(label);

            _box = new TextBox();
            _box.Multiline = true;
            _box.AcceptsReturn = false;
            _box.ScrollBars = ScrollBars.Vertical;
            _box.Location = new Point(20, 44);
            _box.Size = new Size(420, 72);
            _box.Text = initial ?? "";
            _box.Font = new Font("Microsoft YaHei UI", 11f);
            _box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };
            Controls.Add(_box);

            Button ok = new Button();
            ok.Text = "确定";
            ok.Size = new Size(92, 34);
            ok.Location = new Point(252, 130);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = Color.FromArgb(37, 99, 235);
            ok.ForeColor = Color.White;
            ok.UseVisualStyleBackColor = false;
            ok.DialogResult = DialogResult.OK;
            Controls.Add(ok);
            AcceptButton = ok;

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Size = new Size(92, 34);
            cancel.Location = new Point(350, 130);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _box.Focus();
            _box.SelectAll();
        }
    }

    /// <summary>
    /// Self-contained screenshot editor: annotations drawn in GDI+, undo, clipboard copy and
    /// Save As to PNG / JPEG / BMP. The original screenshot bitmap is never modified in place.
    /// </summary>
    internal sealed class ScreenshotEditorForm : Form
    {
        private readonly Bitmap _canvas;
        private readonly CaptureCanvasPanel _canvasPanel = new CaptureCanvasPanel();
        private readonly FlowLayoutPanel _topBar = new FlowLayoutPanel();
        private readonly Label _statusLabel = new Label();
        private readonly List<CaptureAnnotation> _annotations = new List<CaptureAnnotation>();
        private List<CaptureAnnotation> _cleared;
        private readonly Dictionary<CaptureTool, Button> _toolButtons = new Dictionary<CaptureTool, Button>();
        private readonly List<KeyValuePair<Color, Button>> _swatches = new List<KeyValuePair<Color, Button>>();
        private CaptureAnnotation _draft;
        private CaptureTool _tool = CaptureTool.Pen;
        private Color _color = Color.FromArgb(239, 68, 68);
        private bool _dirty;
        private bool _fitMode = true;
        private float _zoom = 1f;
        private int _scaledW;
        private int _scaledH;
        private int _baseX;
        private int _baseY;
        private PointF _origin;
        private bool _inLayout;
        private string _lastSavePath;
        private readonly string _sourceTitle;

        private static readonly Color Accent = Color.FromArgb(37, 99, 235);
        private static readonly Color IdleButton = Color.FromArgb(30, 41, 59);

        public ScreenshotEditorForm(Bitmap image, string sourceTitle)
        {
            if (image == null) throw new ArgumentNullException("image");
            _canvas = image;
            _sourceTitle = sourceTitle ?? "截图";
            Text = "桌面转盘 · 截图编辑";
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(10, 17, 31);
            ForeColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            MinimumSize = new Size(820, 540);
            ClientSize = new Size(1220, 790);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            BuildToolbar();
            BuildStatusBar();

            _canvasPanel.Dock = DockStyle.Fill;
            _canvasPanel.TabStop = false;
            _canvasPanel.Paint += CanvasPaint;
            _canvasPanel.MouseDown += CanvasMouseDown;
            _canvasPanel.MouseMove += CanvasMouseMove;
            _canvasPanel.MouseUp += CanvasMouseUp;
            _canvasPanel.Resize += delegate { RecalcLayout(); };
            _canvasPanel.Scroll += delegate { UpdateOrigin(); };
            _canvasPanel.MouseEnter += delegate { _canvasPanel.Focus(); };

            Controls.Add(_canvasPanel);
            Controls.Add(_statusLabel);
            Controls.Add(_topBar);
            MouseWheel += EditorMouseWheel;
            UpdateToolVisuals();
            UpdateTitle();
            UpdateStatus("拖动鼠标添加标注；滚轮可滚动，Ctrl + 滚轮缩放");
        }

        private Button MakeButton(string text, int width, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = 34;
            b.Margin = new Padding(3, 3, 3, 3);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(51, 65, 85);
            b.BackColor = IdleButton;
            b.ForeColor = Color.White;
            b.TabStop = false;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            if (click != null) b.Click += click;
            _topBar.Controls.Add(b);
            return b;
        }

        private void AddSeparator()
        {
            Panel p = new Panel();
            p.Width = 1;
            p.Height = 26;
            p.Margin = new Padding(7, 7, 7, 3);
            p.BackColor = Color.FromArgb(71, 85, 105);
            _topBar.Controls.Add(p);
        }

        private void BuildToolbar()
        {
            _topBar.Dock = DockStyle.Top;
            _topBar.Height = 54;
            _topBar.BackColor = Color.FromArgb(15, 23, 42);
            _topBar.Padding = new Padding(8, 5, 8, 5);
            _topBar.WrapContents = false;
            _topBar.AutoScroll = true;
            _topBar.FlowDirection = FlowDirection.LeftToRight;

            Button save = MakeButton("保存", 66, delegate { InteractiveSave(); });
            save.BackColor = Accent;
            save.FlatAppearance.MouseOverBackColor = Color.FromArgb(59, 130, 246);
            Button copy = MakeButton("复制", 66, delegate { CopyToClipboard(); });
            AddSeparator();

            AddToolButton("画笔", CaptureTool.Pen, 60);
            AddToolButton("荧光笔", CaptureTool.Marker, 70);
            AddToolButton("矩形", CaptureTool.Rectangle, 60);
            AddToolButton("箭头", CaptureTool.Arrow, 60);
            AddToolButton("文字", CaptureTool.Text, 60);
            AddSeparator();

            Color[] colors = new Color[]
            {
                Color.FromArgb(239, 68, 68), Color.FromArgb(250, 204, 21), Color.FromArgb(34, 197, 94),
                Color.FromArgb(56, 189, 248), Color.FromArgb(255, 255, 255), Color.FromArgb(17, 24, 39)
            };
            for (int i = 0; i < colors.Length; i++)
            {
                Color swatchColor = colors[i];
                Button sw = new Button();
                sw.Width = 28;
                sw.Height = 28;
                sw.Margin = new Padding(4, 6, 4, 3);
                sw.FlatStyle = FlatStyle.Flat;
                sw.FlatAppearance.BorderSize = 1;
                sw.FlatAppearance.BorderColor = Color.FromArgb(100, 116, 139);
                sw.FlatAppearance.MouseOverBackColor = swatchColor;
                sw.FlatAppearance.MouseDownBackColor = swatchColor;
                sw.BackColor = swatchColor;
                sw.TabStop = false;
                sw.UseVisualStyleBackColor = false;
                sw.Cursor = Cursors.Hand;
                sw.Click += delegate { _color = swatchColor; UpdateToolVisuals(); UpdateStatus("已切换标注颜色"); };
                _swatches.Add(new KeyValuePair<Color, Button>(swatchColor, sw));
                _topBar.Controls.Add(sw);
            }
            AddSeparator();

            MakeButton("撤销", 60, delegate { Undo(); });
            MakeButton("清空", 60, delegate { ClearAnnotations(); });
            AddSeparator();
            MakeButton("适应", 60, delegate { _fitMode = true; RecalcLayout(); UpdateStatus("缩放：适应窗口"); });
            MakeButton("100%", 56, delegate { _fitMode = false; _zoom = 1f; RecalcLayout(); UpdateStatus("缩放：100%"); });
        }

        private void AddToolButton(string text, CaptureTool tool, int width)
        {
            Button b = MakeButton(text, width, delegate { _tool = tool; UpdateToolVisuals(); UpdateStatus("当前工具：" + text); });
            _toolButtons[tool] = b;
        }

        private void BuildStatusBar()
        {
            _statusLabel.Dock = DockStyle.Bottom;
            _statusLabel.Height = 30;
            _statusLabel.AutoSize = false;
            _statusLabel.BackColor = Color.FromArgb(15, 23, 42);
            _statusLabel.ForeColor = Color.FromArgb(148, 163, 184);
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.Padding = new Padding(12, 0, 0, 0);
            _statusLabel.Font = new Font("Microsoft YaHei UI", 9f);
        }

        private void UpdateStatus(string message)
        {
            int count = _annotations.Count;
            _statusLabel.Text = "  " + message + "                        标注 " + count + " 个  ·  缩放 " + ((int)Math.Round(_zoom * 100)) + "%";
        }

        private void UpdateTitle()
        {
            Text = "桌面转盘 · 截图编辑 — " + _sourceTitle + "  [" + _canvas.Width + " × " + _canvas.Height + "]" + (_dirty ? " *" : "");
        }

        private void UpdateToolVisuals()
        {
            foreach (KeyValuePair<CaptureTool, Button> pair in _toolButtons)
            {
                bool active = pair.Key == _tool;
                pair.Value.BackColor = active ? Color.FromArgb(56, 189, 248) : IdleButton;
                pair.Value.ForeColor = active ? Color.FromArgb(8, 47, 73) : Color.White;
                pair.Value.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(56, 189, 248) : Color.FromArgb(51, 65, 85);
            }
            foreach (KeyValuePair<Color, Button> pair in _swatches)
            {
                bool active = pair.Key.ToArgb() == _color.ToArgb();
                pair.Value.FlatAppearance.BorderSize = active ? 3 : 1;
                pair.Value.FlatAppearance.BorderColor = active ? Color.White : Color.FromArgb(100, 116, 139);
            }
            _canvasPanel.Cursor = _tool == CaptureTool.Text ? Cursors.IBeam : Cursors.Cross;
            RecalcLayout();
        }

        private float FitZoom()
        {
            int vw = _canvasPanel.ClientSize.Width;
            int vh = _canvasPanel.ClientSize.Height;
            if (vw <= 10 || vh <= 10) return 1f;
            float z = Math.Min((vw - 56f) / _canvas.Width, (vh - 56f) / _canvas.Height);
            if (z <= 0.02f) z = 0.02f;
            if (z > 1f) z = 1f;
            return z;
        }

        private void RecalcLayout()
        {
            if (_inLayout || _canvasPanel == null || _canvasPanel.IsDisposed) return;
            _inLayout = true;
            try
            {
                if (_fitMode) _zoom = FitZoom();
                if (_zoom < 0.05f) _zoom = 0.05f;
                if (_zoom > 4f) _zoom = 4f;
                _scaledW = Math.Max(1, (int)Math.Round(_canvas.Width * _zoom));
                _scaledH = Math.Max(1, (int)Math.Round(_canvas.Height * _zoom));
                int vw = _canvasPanel.ClientSize.Width;
                int vh = _canvasPanel.ClientSize.Height;
                int contentW = Math.Max(vw, _scaledW + 56);
                int contentH = Math.Max(vh, _scaledH + 56);
                Size wanted = new Size(contentW, contentH);
                if (_canvasPanel.AutoScrollMinSize != wanted) _canvasPanel.AutoScrollMinSize = wanted;
                _baseX = Math.Max(28, (contentW - _scaledW) / 2);
                _baseY = Math.Max(28, (contentH - _scaledH) / 2);
                UpdateOrigin();
            }
            finally { _inLayout = false; }
            UpdateTitle();
            _canvasPanel.Invalidate(true);
        }

        private void UpdateOrigin()
        {
            _origin = new PointF(_baseX + _canvasPanel.AutoScrollPosition.X, _baseY + _canvasPanel.AutoScrollPosition.Y);
            _canvasPanel.Invalidate();
        }

        private void CanvasPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.FromArgb(10, 17, 31));
            if (_zoom <= 0f) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = _zoom >= 1f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            RectangleF dest = new RectangleF(_origin.X, _origin.Y, _scaledW, _scaledH);
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                g.FillRectangle(shadow, dest.X + 5, dest.Y + 6, dest.Width, dest.Height);
            g.DrawImage(_canvas, dest);
            using (Pen border = new Pen(Color.FromArgb(71, 85, 105), 1f))
                g.DrawRectangle(border, dest.X, dest.Y, dest.Width, dest.Height);

            GraphicsState state = g.Save();
            try
            {
                g.SetClip(dest, CombineMode.Intersect);
                g.TranslateTransform(_origin.X, _origin.Y);
                g.ScaleTransform(_zoom, _zoom);
                for (int i = 0; i < _annotations.Count; i++) _annotations[i].Draw(g);
                if (_draft != null) _draft.Draw(g);
            }
            finally { g.Restore(state); }

            if (_tool == CaptureTool.Text && !_canvasPanel.ClientRectangle.Contains(_canvasPanel.PointToClient(Cursor.Position)))
            {
                // The I-beam cursor is enough; no hover decoration is needed outside the canvas.
            }
        }

        private PointF ImagePoint(MouseEventArgs e)
        {
            float x = (e.X - _origin.X) / _zoom;
            float y = (e.Y - _origin.Y) / _zoom;
            if (x < 0f) x = 0f;
            if (y < 0f) y = 0f;
            if (x > _canvas.Width - 1f) x = _canvas.Width - 1f;
            if (y > _canvas.Height - 1f) y = _canvas.Height - 1f;
            return new PointF(x, y);
        }

        private void CanvasMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _draft != null) return;
            PointF p = ImagePoint(e);
            if (_tool == CaptureTool.Text)
            {
                using (CaptureTextDialog dlg = new CaptureTextDialog(""))
                {
                    dlg.StartPosition = FormStartPosition.CenterParent;
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        string text = dlg.Value;
                        if (text.Length > 0)
                        {
                            CaptureAnnotation a = new CaptureAnnotation(CaptureAnnotationKind.Text, _color, 0f);
                            a.Points.Add(p);
                            a.Text = text;
                            a.FontSize = Math.Max(22f, 30f / _zoom);
                            _annotations.Add(a);
                            _cleared = null;
                            _dirty = true;
                            UpdateTitle();
                            UpdateStatus("已添加文字标注");
                            _canvasPanel.Invalidate();
                        }
                    }
                }
                return;
            }

            CaptureAnnotationKind kind;
            float width;
            if (_tool == CaptureTool.Pen) { kind = CaptureAnnotationKind.Pen; width = 4.5f / _zoom; }
            else if (_tool == CaptureTool.Marker) { kind = CaptureAnnotationKind.Marker; width = 20f / _zoom; }
            else if (_tool == CaptureTool.Rectangle) { kind = CaptureAnnotationKind.Rectangle; width = 3.5f / _zoom; }
            else { kind = CaptureAnnotationKind.Arrow; width = 4.5f / _zoom; }
            _draft = new CaptureAnnotation(kind, _color, width);
            _draft.Points.Add(p);
            if (kind != CaptureAnnotationKind.Pen && kind != CaptureAnnotationKind.Marker) _draft.Points.Add(p);
            _canvasPanel.Capture = true;
            _canvasPanel.Invalidate();
        }

        private void CanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (_draft == null) return;
            PointF p = ImagePoint(e);
            if (_draft.Kind == CaptureAnnotationKind.Pen || _draft.Kind == CaptureAnnotationKind.Marker)
            {
                PointF last = _draft.Points[_draft.Points.Count - 1];
                float dx = p.X - last.X;
                float dy = p.Y - last.Y;
                if (dx * dx + dy * dy >= 0.6f) _draft.Points.Add(p);
                else return;
            }
            else
            {
                if (_draft.Points.Count == 1) _draft.Points.Add(p);
                else _draft.Points[_draft.Points.Count - 1] = p;
            }
            _canvasPanel.Invalidate();
        }

        private void CanvasMouseUp(object sender, MouseEventArgs e)
        {
            if (_draft == null) return;
            CaptureAnnotation a = _draft;
            _draft = null;
            _canvasPanel.Capture = false;
            bool keep = true;
            if (a.Kind == CaptureAnnotationKind.Rectangle || a.Kind == CaptureAnnotationKind.Arrow)
            {
                PointF s = a.Points[0];
                PointF t = a.Points[a.Points.Count - 1];
                double dx = t.X - s.X;
                double dy = t.Y - s.Y;
                if (dx * dx + dy * dy < 16.0 / (_zoom * _zoom)) keep = false;
            }
            if (keep)
            {
                _annotations.Add(a);
                _cleared = null;
                _dirty = true;
                UpdateTitle();
                UpdateStatus("已添加标注");
            }
            _canvasPanel.Invalidate();
        }

        private void EditorMouseWheel(object sender, MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != Keys.Control) return;
            _fitMode = false;
            float factor = e.Delta > 0 ? 1.12f : 1f / 1.12f;
            _zoom = Math.Max(0.05f, Math.Min(4f, _zoom * factor));
            RecalcLayout();
            UpdateStatus("Ctrl + 滚轮缩放");
        }

        private void Undo()
        {
            if (_draft != null) { _draft = null; _canvasPanel.Capture = false; _canvasPanel.Invalidate(); return; }
            if (_annotations.Count > 0)
            {
                _annotations.RemoveAt(_annotations.Count - 1);
                _cleared = null;
                _dirty = _annotations.Count > 0;
                UpdateTitle();
                UpdateStatus("已撤销上一步标注");
            }
            else if (_cleared != null)
            {
                _annotations.AddRange(_cleared);
                _cleared = null;
                _dirty = true;
                UpdateTitle();
                UpdateStatus("已恢复清空前的标注");
            }
            else UpdateStatus("没有可撤销的操作");
            _canvasPanel.Invalidate();
        }

        private void ClearAnnotations()
        {
            if (_annotations.Count == 0 && _draft == null) { UpdateStatus("当前没有标注"); return; }
            _draft = null;
            _canvasPanel.Capture = false;
            if (_annotations.Count > 0) _cleared = new List<CaptureAnnotation>(_annotations);
            _annotations.Clear();
            _dirty = _cleared != null;
            UpdateTitle();
            UpdateStatus("已清空标注；按“撤销”可恢复");
            _canvasPanel.Invalidate();
        }

        private Bitmap RenderFinal()
        {
            Bitmap result = new Bitmap(_canvas.Width, _canvas.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.DrawImageUnscaled(_canvas, 0, 0);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    for (int i = 0; i < _annotations.Count; i++) _annotations[i].Draw(g);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        private bool CopyToClipboard()
        {
            try
            {
                using (Bitmap final = RenderFinal())
                {
                    Exception last = null;
                    for (int attempt = 0; attempt < 8; attempt++)
                    {
                        try
                        {
                            Clipboard.SetImage(final);
                            UpdateStatus("截图（含标注）已复制到剪贴板");
                            return true;
                        }
                        catch (ExternalException ex) { last = ex; Thread.Sleep(90); }
                    }
                    if (last != null) throw last;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "复制失败：" + ex.Message, "桌面转盘 · 截图", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return false;
        }

        private bool SaveTo(string path)
        {
            try
            {
                using (Bitmap final = RenderFinal()) ScreenCaptureEngine.SaveImage(final, path);
                _lastSavePath = path;
                _dirty = false;
                UpdateTitle();
                UpdateStatus("已保存：" + path);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存截图失败：" + ex.Message + "\r\n\r\n" + path, "桌面转盘 · 截图", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private bool InteractiveSave()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "保存截图";
                dlg.Filter = "PNG 图片 (*.png)|*.png|JPEG 图片 (*.jpg)|*.jpg|BMP 图片 (*.bmp)|*.bmp";
                dlg.FilterIndex = 1;
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                string dir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (!string.IsNullOrEmpty(_lastSavePath)) dir = Path.GetDirectoryName(_lastSavePath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
                dlg.FileName = "屏幕截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                if (dlg.ShowDialog(this) == DialogResult.OK) return SaveTo(dlg.FileName);
                return false;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RecalcLayout();
            Activate();
            _canvasPanel.Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.S)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                InteractiveSave();
            }
            else if (e.Control && e.KeyCode == Keys.C)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CopyToClipboard();
            }
            else if (e.Control && e.KeyCode == Keys.Z)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                Undo();
            }
            else if (e.Control && e.KeyCode == Keys.D0)
            {
                e.Handled = true;
                _fitMode = true;
                RecalcLayout();
                UpdateStatus("缩放：适应窗口");
            }
            else if (e.Control && e.KeyCode == Keys.D1)
            {
                e.Handled = true;
                _fitMode = false;
                _zoom = 1f;
                RecalcLayout();
                UpdateStatus("缩放：100%");
            }
            else if (e.KeyCode == Keys.Escape && _draft != null)
            {
                _draft = null;
                _canvasPanel.Capture = false;
                _canvasPanel.Invalidate();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_dirty)
            {
                DialogResult r = MessageBox.Show(this, "这张截图还没有保存，要保存吗？", "桌面转盘 · 截图编辑", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) { e.Cancel = true; return; }
                if (r == DialogResult.Yes)
                {
                    if (!InteractiveSave()) { e.Cancel = true; return; }
                }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (_canvas != null) _canvas.Dispose();
        }
    }
}
