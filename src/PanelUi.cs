using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Shared visual language for the control panel (all sizes are logical pixels at 96 DPI).</summary>
    internal static class PanelTheme
    {
        public static float UiScale = 1f;

        public static Color PageBg { get; private set; }
        public static Color SidebarBackground { get; private set; }
        public static bool Classic { get; private set; }

        static PanelTheme() { SetAppearance(0); }

        public static void SetAppearance(int style)
        {
            Classic = style == 1;
            switch (style)
            {
                case 1:
                    PageBg = Color.FromArgb(244, 246, 251);
                    SidebarBackground = Color.FromArgb(15, 23, 42);
                    break;
                case 2:
                    PageBg = Color.FromArgb(234, 245, 253);
                    SidebarBackground = Color.FromArgb(209, 232, 250);
                    break;
                case 3:
                    PageBg = Color.FromArgb(245, 240, 252);
                    SidebarBackground = Color.FromArgb(231, 221, 249);
                    break;
                default:
                    PageBg = SidebarBackground = Color.FromArgb(243, 244, 246);
                    break;
            }
        }
        public static readonly Color Card = Color.White;
        public static readonly Color CardSoft = Color.FromArgb(248, 248, 248);
        public static readonly Color Border = Color.FromArgb(226, 226, 226);
        public static readonly Color BorderStrong = Color.FromArgb(198, 198, 198);
        public static readonly Color TextPrimary = Color.FromArgb(26, 26, 26);
        public static readonly Color TextSecondary = Color.FromArgb(89, 89, 89);
        public static readonly Color TextMuted = Color.FromArgb(100, 100, 100);
        public static readonly Color Accent = Color.FromArgb(0, 103, 192);
        public static readonly Color AccentBright = Color.FromArgb(25, 117, 197);
        public static readonly Color AccentDark = Color.FromArgb(0, 90, 166);
        public static readonly Color AccentSoft = Color.FromArgb(229, 241, 252);
        public static readonly Color Success = Color.FromArgb(16, 185, 129);
        public static readonly Color Danger = Color.FromArgb(220, 38, 38);
        public static readonly Color DangerSoft = Color.FromArgb(254, 242, 242);
        public static readonly Color SidebarTop = Color.FromArgb(243, 244, 246);
        public static readonly Color SidebarBottom = Color.FromArgb(243, 244, 246);
        public static readonly Color SidebarText = Color.FromArgb(26, 26, 26);
        public static readonly Color SidebarMuted = Color.FromArgb(89, 89, 89);

        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();

        public static int P(float logical)
        {
            return (int)Math.Round(logical * UiScale);
        }

        public static Size P(int w, int h)
        {
            return new Size(P(w), P(h));
        }

        public static Color Alpha(Color color, int alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }

        public static Color Mix(Color a, Color b, float amount)
        {
            if (amount < 0f) amount = 0f;
            if (amount > 1f) amount = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * amount),
                (int)Math.Round(a.G + (b.G - a.G) * amount),
                (int)Math.Round(a.B + (b.B - a.B) * amount));
        }

        /// <summary>Pixel-sized UI font (not points) so it scales with our explicit Graphics transform.</summary>
        public static Font GetFont(float pixelSize, FontStyle style)
        {
            string key = pixelSize.ToString("0.##", CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (FontCache)
            {
                Font font;
                if (!FontCache.TryGetValue(key, out font))
                {
                    font = new Font("Microsoft YaHei UI", pixelSize, style, GraphicsUnit.Pixel);
                    FontCache[key] = font;
                }
                return font;
            }
        }

        public static Font GetFont(float pixelSize)
        {
            return GetFont(pixelSize, FontStyle.Regular);
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float w, float h,
            StringAlignment align, StringAlignment line, bool wrap, bool ellipsis)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (StringFormat fmt = new StringFormat())
            {
                fmt.Alignment = align;
                fmt.LineAlignment = line;
                fmt.Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
                fmt.FormatFlags = wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap;
                fmt.HotkeyPrefix = HotkeyPrefix.None;
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.DrawString(text, font, brush, new RectangleF(x, y, w, h), fmt);
                }
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float w, float h,
            StringAlignment align, StringAlignment line, bool wrap)
        {
            DrawText(g, text, font, color, x, y, w, h, align, line, wrap, false);
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float w, float h,
            StringAlignment align, StringAlignment line)
        {
            DrawText(g, text, font, color, x, y, w, h, align, line, false, false);
        }

        public static void FillRound(Graphics g, RectangleF rect, float radius, Color color)
        {
            using (GraphicsPath path = RoundPath(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRound(Graphics g, RectangleF rect, float radius, Color color, float width)
        {
            using (GraphicsPath path = RoundPath(rect, radius))
            using (Pen pen = new Pen(color, width))
            {
                g.DrawPath(pen, path);
            }
        }

        public static GraphicsPath RoundPath(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.01f)
            {
                path.AddRectangle(r);
                path.CloseFigure();
                return path;
            }
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void SetQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(UiScale, UiScale);
        }

        /// <summary>Soft animated focus glow shared by buttons, cards and slider rows.</summary>
        public static void DrawHoverGlow(Graphics g, RectangleF rect, float radius, float amount)
        {
            if (amount <= 0.005f) return;
            float a = Math.Max(0f, Math.Min(1f, amount));
            PanelTheme.DrawRound(g, rect, radius, Color.FromArgb((int)(38 * a), 0, 0, 0), 1f);
        }
    }

    /// <summary>
    /// Hover transition driver. It checks whether the pointer is inside the owner, so a card
    /// stays lit while the pointer moves onto one of its child controls (for example its toggle).
    /// </summary>
    internal sealed class HoverAnimator : IDisposable
    {
        private readonly Control _owner;
        private readonly Timer _timer;
        private float _amount;
        private bool _disposed;

        public float Amount { get { return _amount; } }

        public HoverAnimator(Control owner)
        {
            _owner = owner;
            _timer = new Timer();
            _timer.Interval = 15;
            _timer.Tick += delegate { Step(); };
            _owner.MouseEnter += delegate { Start(); };
            _owner.MouseLeave += delegate { Start(); };
            _owner.VisibleChanged += delegate { if (!_disposed && !_owner.Visible) { _timer.Stop(); _amount = 0f; } };
            _owner.Disposed += delegate { Dispose(); };
        }

        private bool Inside()
        {
            try
            {
                if (_owner == null || _owner.IsDisposed || !_owner.Visible || !_owner.Enabled) return false;
                return _owner.ClientRectangle.Contains(_owner.PointToClient(Cursor.Position));
            }
            catch { return false; }
        }

        private void Start()
        {
            if (_disposed) return;
            _timer.Interval = 15;
            if (!_timer.Enabled) _timer.Start();
            _owner.Invalidate();
        }

        private void Step()
        {
            if (_disposed || _owner == null || _owner.IsDisposed) return;
            bool inside = Inside();
            float target = inside ? 1f : 0f;
            if (Math.Abs(_amount - target) > 0.001f)
            {
                _amount += (target - _amount) * 0.24f;
                if (Math.Abs(_amount - target) < 0.01f) _amount = target;
                _owner.Invalidate();
            }
            // Parent controls do not receive MouseLeave when exiting via a child.
            if (_amount == target && inside && _owner.HasChildren) _timer.Interval = 120;
            else if (_amount == target) _timer.Stop();
            else _timer.Interval = 15;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _timer.Stop(); _timer.Dispose(); } catch { }
        }
    }

    internal enum GlyphKind
    {
        Wheel, Overview, Power, Startup, ShortcutArrow, Backdrop, Sparkle, Folder, Clock, Check, Help, Update, Download, Store, Search
    }

    internal static class UiGlyphs
    {
        public static void Draw(Graphics g, GlyphKind kind, RectangleF r, Color color)
        {
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            float cx = x + w / 2f, cy = y + h / 2f;
            float penW = Math.Max(1.5f, Math.Min(w, h) * 0.085f);
            using (Pen pen = new Pen(color, penW))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case GlyphKind.Overview:
                        {
                            float gap = w * 0.13f;
                            float side = (w - gap) / 2f;
                            PanelTheme.FillRound(g, new RectangleF(x, y, side, side), side * 0.28f, color);
                            PanelTheme.FillRound(g, new RectangleF(x + side + gap, y, side, side), side * 0.28f, color);
                            PanelTheme.FillRound(g, new RectangleF(x, y + side + gap, side, side), side * 0.28f, color);
                            PanelTheme.FillRound(g, new RectangleF(x + side + gap, y + side + gap, side, side), side * 0.28f, color);
                            break;
                        }
                    case GlyphKind.Wheel:
                        {
                            float radius = w * 0.30f;
                            g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2, radius * 2);
                            float dot = w * 0.09f;
                            g.FillEllipse(brush, cx - dot, cy - dot, dot * 2, dot * 2);
                            for (int i = 0; i < 6; i++)
                            {
                                double a = Math.PI * 2 * i / 6.0 - Math.PI / 2;
                                float px = cx + (float)Math.Cos(a) * w * 0.42f;
                                float py = cy + (float)Math.Sin(a) * h * 0.42f;
                                float dr = w * 0.07f;
                                g.FillEllipse(brush, px - dr, py - dr, dr * 2, dr * 2);
                            }
                            break;
                        }
                    case GlyphKind.Power:
                        {
                            RectangleF arc = new RectangleF(cx - w * 0.34f, cy - h * 0.30f, w * 0.68f, h * 0.68f);
                            g.DrawArc(pen, arc, -55, 290);
                            g.DrawLine(pen, cx, cy - h * 0.42f, cx, cy - h * 0.06f);
                            break;
                        }
                    case GlyphKind.Startup:
                        {
                            g.DrawLine(pen, x + w * 0.20f, y + h * 0.80f, x + w * 0.78f, y + h * 0.22f);
                            g.DrawLine(pen, x + w * 0.42f, y + h * 0.22f, x + w * 0.78f, y + h * 0.22f);
                            g.DrawLine(pen, x + w * 0.78f, y + h * 0.22f, x + w * 0.78f, y + h * 0.58f);
                            g.DrawLine(pen, x + w * 0.20f, y + h * 0.80f, x + w * 0.20f, y + h * 0.60f);
                            break;
                        }
                    case GlyphKind.ShortcutArrow:
                        {
                            g.DrawLine(pen, x + w * 0.22f, y + h * 0.80f, x + w * 0.72f, y + h * 0.30f);
                            g.DrawLine(pen, x + w * 0.40f, y + h * 0.30f, x + w * 0.72f, y + h * 0.30f);
                            g.DrawLine(pen, x + w * 0.72f, y + h * 0.30f, x + w * 0.72f, y + h * 0.62f);
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(x + w * 0.26f, y + h * 0.80f),
                                new PointF(x + w * 0.26f, y + h * 0.28f),
                                new PointF(x + w * 0.38f, y + h * 0.28f)
                            });
                            break;
                        }
                    case GlyphKind.Backdrop:
                        {
                            RectangleF frame = new RectangleF(x + w * 0.08f, y + h * 0.14f, w * 0.84f, h * 0.72f);
                            g.DrawArc(pen, frame, 180, 180);
                            using (Pen thin = new Pen(color, penW * 0.85f))
                            {
                                g.DrawArc(thin, new RectangleF(x + w * 0.16f, y + h * 0.30f, w * 0.50f, h * 0.50f), 200, 140);
                                g.DrawArc(thin, new RectangleF(x + w * 0.36f, y + h * 0.42f, w * 0.50f, h * 0.42f), 200, 140);
                            }
                            g.FillEllipse(brush, x + w * 0.60f, y + h * 0.22f, w * 0.14f, h * 0.14f);
                            break;
                        }
                    case GlyphKind.Sparkle:
                        {
                            PointF[] pts = new PointF[8];
                            for (int i = 0; i < 8; i++)
                            {
                                double a = Math.PI * 2 * i / 8.0 - Math.PI / 2;
                                float rad = (i % 2 == 0) ? w * 0.44f : w * 0.15f;
                                pts[i] = new PointF(cx + (float)Math.Cos(a) * rad, cy + (float)Math.Sin(a) * rad);
                            }
                            g.FillPolygon(brush, pts);
                            break;
                        }
                    case GlyphKind.Folder:
                        {
                            PointF[] pts = new PointF[]
                            {
                                new PointF(x + w * 0.10f, y + h * 0.78f),
                                new PointF(x + w * 0.10f, y + h * 0.24f),
                                new PointF(x + w * 0.40f, y + h * 0.24f),
                                new PointF(x + w * 0.48f, y + h * 0.36f),
                                new PointF(x + w * 0.90f, y + h * 0.36f),
                                new PointF(x + w * 0.90f, y + h * 0.78f)
                            };
                            g.DrawPolygon(pen, pts);
                            break;
                        }
                    case GlyphKind.Clock:
                        {
                            g.DrawEllipse(pen, x + w * 0.12f, y + h * 0.12f, w * 0.76f, h * 0.76f);
                            g.DrawLine(pen, cx, cy, cx, cy - h * 0.24f);
                            g.DrawLine(pen, cx, cy, cx + w * 0.18f, cy + h * 0.10f);
                            break;
                        }
                    case GlyphKind.Check:
                        {
                            using (Pen check = new Pen(color, penW * 1.25f))
                            {
                                check.StartCap = LineCap.Round;
                                check.EndCap = LineCap.Round;
                                check.LineJoin = LineJoin.Round;
                                g.DrawLines(check, new PointF[]
                                {
                                    new PointF(x + w * 0.20f, y + h * 0.52f),
                                    new PointF(x + w * 0.42f, y + h * 0.74f),
                                    new PointF(x + w * 0.82f, y + h * 0.28f)
                                });
                            }
                            break;
                        }
                    case GlyphKind.Help:
                        {
                            float radius = w * 0.40f;
                            g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2f, radius * 2f);
                            PanelTheme.DrawText(g, "?", PanelTheme.GetFont(w * 0.56f, FontStyle.Bold), color,
                                x, y - h * 0.04f, w, h, StringAlignment.Center, StringAlignment.Center);
                            break;
                        }
                    case GlyphKind.Update:
                        {
                            float rad = w * 0.33f;
                            g.DrawArc(pen, cx - rad, cy - rad, rad * 2f, rad * 2f, -55f, 275f);
                            PointF tip = new PointF(cx + rad * 0.72f, cy - rad * 0.70f);
                            g.DrawLine(pen, tip.X, tip.Y, tip.X - w * 0.02f, tip.Y + h * 0.30f);
                            g.DrawLine(pen, tip.X, tip.Y, tip.X - w * 0.30f, tip.Y + h * 0.07f);
                            break;
                        }
                    case GlyphKind.Download:
                        {
                            g.DrawLine(pen, cx, y + h * 0.10f, cx, y + h * 0.64f);
                            g.DrawLine(pen, cx, y + h * 0.64f, cx - w * 0.20f, y + h * 0.44f);
                            g.DrawLine(pen, cx, y + h * 0.64f, cx + w * 0.20f, y + h * 0.44f);
                            g.DrawLine(pen, x + w * 0.14f, y + h * 0.88f, x + w * 0.86f, y + h * 0.88f);
                            break;
                        }
                    case GlyphKind.Store:
                        {
                            // Shopping bag: rounded body with a curved handle above it.
                            RectangleF body = new RectangleF(x + w * 0.16f, y + h * 0.34f, w * 0.68f, h * 0.54f);
                            PanelTheme.DrawRound(g, body, w * 0.12f, color, penW);
                            g.DrawArc(pen, x + w * 0.32f, y + h * 0.10f, w * 0.36f, h * 0.42f, 180f, 180f);
                            break;
                        }
                    case GlyphKind.Search:
                        {
                            // Magnifier: a clean ring with a rounded diagonal handle.
                            g.DrawEllipse(pen, x + w * 0.13f, y + h * 0.10f, w * 0.58f, h * 0.58f);
                            using (Pen handle = new Pen(color, penW))
                            {
                                handle.StartCap = LineCap.Round;
                                handle.EndCap = LineCap.Round;
                                g.DrawLine(handle, x + w * 0.63f, y + h * 0.60f, x + w * 0.88f, y + h * 0.86f);
                            }
                            break;
                        }
                }
            }
        }
    }

    internal enum PillButtonStyle { Primary, Secondary, Ghost, Danger }

    /// <summary>Rounded button drawn entirely by GDI+ so it matches the rest of the panel.</summary>
    internal sealed class PillButton : Control
    {
        private PillButtonStyle _style;
        private bool _hover;
        private bool _pressed;
        private readonly HoverAnimator _glow;

        public PillButton(string text, PillButtonStyle style)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            _style = style;
            Text = text;
            Font = PanelTheme.GetFont(13.5f);
            Cursor = Cursors.Hand;
            TabStop = true;
            Height = PanelTheme.P(34);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = text;
            _glow = new HoverAnimator(this);
        }

        public PillButtonStyle Style
        {
            get { return _style; }
            set { _style = value; Invalidate(); }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF r = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            float radius = Math.Min(h / 2f, 4f);
            Color fill, border, text;
            switch (_style)
            {
                case PillButtonStyle.Primary:
                    fill = _pressed ? Color.FromArgb(30, 64, 175) : (_hover ? PanelTheme.AccentDark : PanelTheme.Accent);
                    border = fill;
                    text = Color.White;
                    break;
                case PillButtonStyle.Danger:
                    fill = _pressed ? Color.FromArgb(254, 202, 202) : (_hover ? Color.FromArgb(254, 226, 226) : PanelTheme.DangerSoft);
                    border = _hover ? Color.FromArgb(252, 165, 165) : Color.FromArgb(254, 202, 202);
                    text = PanelTheme.Danger;
                    break;
                case PillButtonStyle.Ghost:
                    fill = _pressed ? Color.FromArgb(226, 232, 240) : (_hover ? Color.FromArgb(241, 245, 249) : BackColor);
                    border = Color.FromArgb(0, 0, 0, 0);
                    text = PanelTheme.Accent;
                    break;
                default:
                    fill = _pressed ? Color.FromArgb(226, 232, 240) : (_hover ? PanelTheme.CardSoft : Color.White);
                    border = _hover ? PanelTheme.BorderStrong : PanelTheme.Border;
                    text = Color.FromArgb(51, 65, 85);
                    break;
            }
            if (!Enabled)
            {
                fill = Color.FromArgb(241, 245, 249);
                border = PanelTheme.Border;
                text = PanelTheme.TextMuted;
            }
            PanelTheme.FillRound(g, r, radius, fill);
            if (border.A > 0 && _style != PillButtonStyle.Ghost) PanelTheme.DrawRound(g, r, radius, border, 1f);
            if (_style == PillButtonStyle.Ghost && _hover) PanelTheme.FillRound(g, r, radius, Color.FromArgb(239, 246, 255));
            PanelTheme.DrawText(g, Text, Font, text, 0, 0, w, h, StringAlignment.Center, StringAlignment.Center);
            if (Focused)
            {
                RectangleF focus = new RectangleF(3f, 3f, w - 6f, h - 6f);
                PanelTheme.DrawRound(g, focus, Math.Max(1f, radius - 2f), PanelTheme.Alpha(PanelTheme.Accent, 110), 1f);
            }
            PanelTheme.DrawHoverGlow(g, r, radius, _glow.Amount);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    internal sealed class ToggleSwitch : Control
    {
        private bool _checked;
        private bool _hover;
        private Color _accent = PanelTheme.Accent;
        private readonly HoverAnimator _glow;

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Size = PanelTheme.P(46, 26);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
            _glow = new HoverAnimator(this);
        }

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); if (Parent != null) Parent.Invalidate(); } }
        }

        public Color AccentColor
        {
            get { return _accent; }
            set { _accent = value; Invalidate(); }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.Card);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            float r = h / 2f;
            RectangleF bounds = new RectangleF(0.6f, 0.6f, w - 1.2f, h - 1.2f);
            Color ink = Enabled ? PanelTheme.TextSecondary : PanelTheme.BorderStrong;
            Color track = Enabled ? (_hover ? PanelTheme.AccentDark : _accent) : PanelTheme.BorderStrong;
            if (_checked) PanelTheme.FillRound(g, bounds, r, track);
            else PanelTheme.DrawRound(g, bounds, r, ink, 1.2f);
            float d = h * (0.58f + _glow.Amount * 0.09f);
            float x = _checked ? w - r : r;
            using (SolidBrush thumb = new SolidBrush(_checked ? Color.White : ink))
                g.FillEllipse(thumb, x - d / 2, r - d / 2, d, d);
            if (Focused && ShowFocusCues) PanelTheme.DrawRound(g, bounds, r, PanelTheme.TextPrimary, 2);
        }

        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            _checked = !_checked;
            Invalidate();
            base.OnClick(e);
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    /// <summary>Settings row with a leading glyph, wrapping subtitle and a trailing toggle.</summary>
    internal sealed class SettingCard : Control
    {
        public readonly ToggleSwitch Toggle;
        public string Title;
        public string Subtitle;
        public GlyphKind Glyph;
        public Color IconForeground;
        public Color IconBackground;
        private bool _hover;
        private readonly HoverAnimator _glow;

        public SettingCard(string title, string subtitle, GlyphKind glyph, Color foreground, Color background)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.Card;
            Title = title;
            Subtitle = subtitle;
            Glyph = glyph;
            IconForeground = foreground;
            IconBackground = background;
            Toggle = new ToggleSwitch();
            Toggle.AccentColor = PanelTheme.Accent;
            Toggle.AccessibleName = title;
            Toggle.CheckedChanged += delegate { Invalidate(); };
            Controls.Add(Toggle);
            _glow = new HoverAnimator(this);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionToggle();
        }

        private void PositionToggle()
        {
            int tw = PanelTheme.P(40);
            int th = PanelTheme.P(20);
            Toggle.SetBounds(Width - PanelTheme.P(20) - tw, (Height - th) / 2, tw, th);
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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6f, _hover ? Color.FromArgb(203, 213, 225) : PanelTheme.Border, 1f);
            UiGlyphs.Draw(g, Glyph, new RectangleF(18f, h / 2f - 10f, 20f, 20f), PanelTheme.TextPrimary);
            bool wide = w >= 540;
            float textW = w - (wide ? 180 : 130);
            float titleY = h / 2f - (wide ? 21 : 28);
            PanelTheme.DrawText(g, Title, PanelTheme.GetFont(14.5f), PanelTheme.TextPrimary,
                54, titleY, textW, 22, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, Subtitle, PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                54, titleY + 23, textW, h - titleY - 26, StringAlignment.Near, StringAlignment.Near, true, true);
            if (wide) PanelTheme.DrawText(g, Toggle.Checked ? "开" : "关", PanelTheme.GetFont(13),
                PanelTheme.TextSecondary, w - 110, 0, 36, h, StringAlignment.Far, StringAlignment.Center);
            PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    }

    /// <summary>A rounded settings card with an icon, a large current value and a draggable horizontal slider.</summary>
    internal sealed class SliderCard : Control
    {
        public readonly string Title;
        public string Subtitle;
        public GlyphKind Glyph;
        public Color IconForeground;
        public Color IconBackground;
        public readonly int MinValue;
        public readonly int MaxValue;
        public readonly int Step;
        public Func<int, string> Formatter;
        public event EventHandler ValueChanged;

        private int _value;
        private bool _hover;
        private bool _dragging;
        private readonly HoverAnimator _glow;

        public SliderCard(string title, string subtitle, GlyphKind glyph, Color foreground, Color background,
            int min, int max, int step, int value, Func<int, string> formatter)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.Card;
            Title = title ?? "";
            Subtitle = subtitle ?? "";
            Glyph = glyph;
            IconForeground = foreground;
            IconBackground = background;
            MaxValue = Math.Max(min, max);
            MinValue = min;
            Step = Math.Max(1, step);
            Formatter = formatter;
            _value = Snap(value);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.Slider;
            AccessibleName = Title;
            _glow = new HoverAnimator(this);
        }

        public int Value
        {
            get { return _value; }
            set { ChangeValue(value, false); }
        }

        private int Snap(int value)
        {
            if (value < MinValue) value = MinValue;
            if (value > MaxValue) value = MaxValue;
            if (Step > 1)
            {
                int steps = (int)Math.Round((value - MinValue) / (double)Step);
                value = MinValue + steps * Step;
                if (value < MinValue) value = MinValue;
                if (value > MaxValue) value = MaxValue;
            }
            return value;
        }

        private void ChangeValue(int value, bool raise)
        {
            int next = Snap(value);
            if (next == _value) return;
            _value = next;
            Invalidate();
            if (raise && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        private bool Inline { get { return Width >= PanelTheme.P(640) && Height <= PanelTheme.P(80); } }
        private float TrackLeft { get { return Inline ? Width / PanelTheme.UiScale - 213f : 54f; } }
        private float TrackRight(float logicalWidth) { return Math.Max(100f, logicalWidth - 26f); }
        private float TrackY(float logicalHeight) { return Inline ? logicalHeight / 2 : logicalHeight - 25f; }

        private void SetFromMouse(int px)
        {
            float s = PanelTheme.UiScale;
            float lx = px / s;
            float w = Width / s;
            float left = TrackLeft, right = TrackRight(w);
            float ratio = (lx - left) / Math.Max(1f, right - left);
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            ChangeValue((int)Math.Round(MinValue + ratio * (MaxValue - MinValue)), true);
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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6f, (_hover || Focused) ? Color.FromArgb(191, 219, 254) : PanelTheme.Border, 1f);
            float titleY = Inline ? h / 2 - 21 : 11;
            float valueX = Inline ? TrackLeft - 116 : w - 154;
            UiGlyphs.Draw(g, Glyph, new RectangleF(18, Inline ? h / 2 - 10 : 20, 20, 20), PanelTheme.TextPrimary);
            PanelTheme.DrawText(g, Title, PanelTheme.GetFont(14.5f), PanelTheme.TextPrimary,
                54, titleY, valueX - 54, 22, StringAlignment.Near, StringAlignment.Center, false, true);
            string display = Formatter != null ? Formatter(_value) : _value.ToString();
            PanelTheme.DrawText(g, display, PanelTheme.GetFont(13.5f), PanelTheme.TextSecondary,
                valueX, Inline ? 0 : titleY, Inline ? 92 : 132, Inline ? h : 22, StringAlignment.Far, StringAlignment.Center);
            PanelTheme.DrawText(g, Subtitle, PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                54, titleY + 23, Inline ? valueX - 44 : w - 80, 34, StringAlignment.Near, StringAlignment.Near, true, true);

            float ty = TrackY(h);
            float left = TrackLeft, right = TrackRight(w);
            PanelTheme.FillRound(g, new RectangleF(left, ty - 2f, right - left, 4f), 2f, Color.FromArgb(138, 138, 138));
            float ratio = (MaxValue > MinValue) ? (_value - MinValue) / (float)(MaxValue - MinValue) : 0f;
            float tx = left + (right - left) * ratio;
            if (tx > left) PanelTheme.FillRound(g, new RectangleF(left, ty - 2f, tx - left, 4f), 2f, _hover || _dragging ? PanelTheme.AccentBright : PanelTheme.Accent);
            float radius = _dragging ? 9.5f : 8.5f;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(28, 15, 23, 42)))
                g.FillEllipse(shadow, tx - radius, ty - radius + 1.5f, radius * 2f, radius * 2f);
            using (SolidBrush thumb = new SolidBrush(Color.White))
                g.FillEllipse(thumb, tx - radius, ty - radius, radius * 2f, radius * 2f);
            using (Pen edge = new Pen(PanelTheme.BorderStrong, 1f))
                g.DrawEllipse(edge, tx - radius, ty - radius, radius * 2f, radius * 2f);
            using (SolidBrush dot = new SolidBrush(PanelTheme.Accent))
                g.FillEllipse(dot, tx - 5f, ty - 5f, 10f, 10f);
            if (Focused)
            {
                RectangleF focus = new RectangleF(3f, 3f, w - 6f, h - 6f);
                PanelTheme.DrawRound(g, focus, Math.Max(1f, 13f), PanelTheme.Alpha(PanelTheme.Accent, 100), 1f);
            }
            PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                float ly = e.Y / PanelTheme.UiScale;
                if (Inline ? e.X / PanelTheme.UiScale >= TrackLeft - 10 : ly >= Height / PanelTheme.UiScale - 46f)
                {
                    _dragging = true;
                    Capture = true;
                    SetFromMouse(e.X);
                }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) SetFromMouse(e.X);
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End) return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { ChangeValue(_value - Step, true); e.Handled = true; return; }
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { ChangeValue(_value + Step, true); e.Handled = true; return; }
            if (e.KeyCode == Keys.Home) { ChangeValue(MinValue, true); e.Handled = true; return; }
            if (e.KeyCode == Keys.End) { ChangeValue(MaxValue, true); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
    }

    /// <summary>Compact labelled slider used in groups such as backdrop fine-tuning.</summary>
    internal sealed class SliderRow : Control
    {
        public readonly string Label;
        public readonly int MinValue;
        public readonly int MaxValue;
        public readonly int Step;
        public Func<int, string> Formatter;
        public event EventHandler ValueChanged;
        private int _value;
        private bool _hover;
        private bool _dragging;
        private readonly HoverAnimator _glow;

        public SliderRow(string label, int min, int max, int step, int value, Func<int, string> formatter)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.Card;
            Label = label ?? "";
            MinValue = min;
            MaxValue = Math.Max(min, max);
            Step = Math.Max(1, step);
            Formatter = formatter;
            _value = Snap(value);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.Slider;
            AccessibleName = Label;
            _glow = new HoverAnimator(this);
        }

        public int Value
        {
            get { return _value; }
            set { ChangeValue(value, false); }
        }

        private int Snap(int value)
        {
            if (value < MinValue) value = MinValue;
            if (value > MaxValue) value = MaxValue;
            if (Step > 1)
            {
                int steps = (int)Math.Round((value - MinValue) / (double)Step);
                value = MinValue + steps * Step;
                if (value < MinValue) value = MinValue;
                if (value > MaxValue) value = MaxValue;
            }
            return value;
        }

        private void ChangeValue(int value, bool raise)
        {
            int next = Snap(value);
            if (next == _value) return;
            _value = next;
            Invalidate();
            if (raise && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        private float TrackLeft { get { return 8f; } }
        private float TrackRight(float logicalWidth) { return Math.Max(24f, logicalWidth - 8f); }
        private float TrackY(float logicalHeight) { return logicalHeight - 16f; }

        private void SetFromMouse(int px)
        {
            float s = PanelTheme.UiScale;
            float lx = px / s;
            float w = Width / s;
            float left = TrackLeft, right = TrackRight(w);
            float ratio = (lx - left) / Math.Max(1f, right - left);
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            ChangeValue((int)Math.Round(MinValue + ratio * (MaxValue - MinValue)), true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Slider rows paint their own white card surface; using Parent.BackColor here would
            // punch pale PageBg rectangles into the rounded tuning card behind them.
            e.Graphics.Clear(BackColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            PanelTheme.DrawText(g, Label, PanelTheme.GetFont(13.5f), Focused ? PanelTheme.Accent : PanelTheme.TextPrimary,
                0f, 0f, Math.Max(60f, w - 110f), 22f, StringAlignment.Near, StringAlignment.Center);
            string display = Formatter != null ? Formatter(_value) : _value.ToString();
            PanelTheme.DrawText(g, display, PanelTheme.GetFont(13f), PanelTheme.TextSecondary,
                w - 104f, 0f, 104f, 22f, StringAlignment.Far, StringAlignment.Center);
            float ty = TrackY(h);
            float left = TrackLeft, right = TrackRight(w);
            PanelTheme.FillRound(g, new RectangleF(left, ty - 2f, right - left, 4f), 2f, Color.FromArgb(138, 138, 138));
            float ratio = (MaxValue > MinValue) ? (_value - MinValue) / (float)(MaxValue - MinValue) : 0f;
            float tx = left + (right - left) * ratio;
            if (tx > left) PanelTheme.FillRound(g, new RectangleF(left, ty - 2f, tx - left, 4f), 2f, _hover || _dragging ? PanelTheme.AccentBright : PanelTheme.Accent);
            float r = _dragging ? 8f : 7.5f;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(24, 15, 23, 42)))
                g.FillEllipse(shadow, tx - r, ty - r + 1.2f, r * 2f, r * 2f);
            using (SolidBrush thumb = new SolidBrush(Color.White))
                g.FillEllipse(thumb, tx - r, ty - r, r * 2f, r * 2f);
            using (Pen edge = new Pen(PanelTheme.BorderStrong, 1f))
                g.DrawEllipse(edge, tx - r, ty - r, r * 2f, r * 2f);
            using (SolidBrush dot = new SolidBrush(PanelTheme.Accent))
                g.FillEllipse(dot, tx - 4.5f, ty - 4.5f, 9, 9);
            if (Focused) PanelTheme.DrawRound(g, new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), 8f, PanelTheme.Alpha(PanelTheme.Accent, 90), 1f);
            PanelTheme.DrawHoverGlow(g, new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), 8f, _glow.Amount);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                float ly = e.Y / PanelTheme.UiScale;
                if (ly >= Height / PanelTheme.UiScale - 36f)
                {
                    _dragging = true;
                    Capture = true;
                    SetFromMouse(e.X);
                }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (_dragging) SetFromMouse(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _dragging) { _dragging = false; Capture = false; Invalidate(); }
            base.OnMouseUp(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End) return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { ChangeValue(_value - Step, true); e.Handled = true; return; }
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { ChangeValue(_value + Step, true); e.Handled = true; return; }
            if (e.KeyCode == Keys.Home) { ChangeValue(MinValue, true); e.Handled = true; return; }
            if (e.KeyCode == Keys.End) { ChangeValue(MaxValue, true); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
    }

    /// <summary>
    /// A settings card with a row of mutually exclusive pill choices. Used for the icon outline
    /// and name-display mode in View settings; the value is persisted by the page that owns it.
    /// </summary>
    internal sealed class ChoiceCard : Control
    {
        public readonly string Title;
        public readonly string Subtitle;
        public readonly GlyphKind Glyph;
        public readonly Color IconForeground;
        public readonly Color IconBackground;
        public readonly int[] OptionValues;
        public event EventHandler SelectionChanged;

        private readonly PillButton[] _buttons;
        private int _selectedValue;
        private bool _hover;
        private readonly HoverAnimator _glow;

        public ChoiceCard(string title, string subtitle, GlyphKind glyph, Color foreground, Color background,
            string[] optionLabels, int[] optionValues)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.Card;
            Title = title ?? "";
            Subtitle = subtitle ?? "";
            Glyph = glyph;
            IconForeground = foreground;
            IconBackground = background;
            if (optionLabels == null || optionValues == null || optionLabels.Length != optionValues.Length || optionLabels.Length == 0)
                throw new ArgumentException("Choice options must pair labels with values.");
            OptionValues = optionValues;
            _buttons = new PillButton[optionLabels.Length];
            _selectedValue = OptionValues[0];
            for (int i = 0; i < _buttons.Length; i++)
            {
                PillButton button = new PillButton(optionLabels[i], PillButtonStyle.Secondary);
                button.Tag = OptionValues[i];
                button.AccessibleName = Title + "：" + optionLabels[i];
                button.Click += delegate(object sender, EventArgs args)
                {
                    int value = (int)((PillButton)sender).Tag;
                    if(value == _selectedValue) return;
                    _selectedValue = value;
                    UpdateButtonStyles();
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                };
                _buttons[i] = button;
                Controls.Add(button);
            }
            UpdateButtonStyles();
            _glow = new HoverAnimator(this);
        }

        public int SelectedValue
        {
            get { return _selectedValue; }
            set { SelectValue(value, false); }
        }

        /// <summary>Selects an available option; returns false when the value is not offered.</summary>
        public bool SelectValue(int value, bool raiseEvent)
        {
            bool found = false;
            for (int i = 0; i < OptionValues.Length; i++) { if (OptionValues[i] == value) { found = true; break; } }
            if (!found) return false;
            if (_selectedValue == value) return true;
            _selectedValue = value;
            UpdateButtonStyles();
            if (raiseEvent && SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            return true;
        }

        private void UpdateButtonStyles()
        {
            for (int i = 0; i < _buttons.Length; i++)
                _buttons[i].Style = OptionValues[i] == _selectedValue ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PositionButtons(); }

        private void PositionButtons()
        {
            if (_buttons == null) return;
            int count = _buttons.Length;
            int gap = PanelTheme.P(8);
            int right = Width - PanelTheme.P(20);
            int y = (Height - PanelTheme.P(34)) / 2;
            for (int i = count - 1; i >= 0; i--)
            {
                int logicalW = 26;
                foreach (char c in _buttons[i].Text) logicalW += c < 128 ? 10 : 15;
                logicalW = Math.Max(64, logicalW);
                int w = PanelTheme.P(logicalW);
                right -= w;
                _buttons[i].SetBounds(right, y, w, PanelTheme.P(34));
                right -= gap;
            }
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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6f, _hover ? Color.FromArgb(203, 213, 225) : PanelTheme.Border, 1f);
            UiGlyphs.Draw(g, Glyph, new RectangleF(18, h / 2 - 10, 20, 20), PanelTheme.TextPrimary);

            // Leave the right-hand side free for the option buttons.
            float buttonsW = 0f;
            for (int i = 0; i < _buttons.Length; i++) buttonsW += _buttons[i].Width / s + 8f;
            float textX = 54f;
            float textW = Math.Max(140f, w - textX - buttonsW - 28f);
            float titleY = h / 2f - 25f;
            PanelTheme.DrawText(g, Title, PanelTheme.GetFont(14.5f), PanelTheme.TextPrimary,
                textX, titleY, textW, 24f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, Subtitle, PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                textX, titleY + 23f, textW, 39f, StringAlignment.Near, StringAlignment.Near, true);
            PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    }

    /// <summary>Backdrop fine-tuning group: opacity, brightness and both fade timings.</summary>
    internal sealed class BackdropSettingsCard : Control
    {
        public readonly SliderRow OpacitySlider;
        public readonly SliderRow BrightnessSlider;
        public readonly SliderRow BlurSlider;
        public readonly SliderRow FadeInSlider;
        public readonly SliderRow FadeOutSlider;
        private readonly HoverAnimator _glow;
        /// <summary>Raised with (key, value) whenever the user moves one of the sliders.</summary>
        public event Action<string, int> ValueChanged;

        public BackdropSettingsCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            OpacitySlider = Make("不透明度", "opacity", 15, 100, 1, delegate(int v) { return v + "%"; });
            BrightnessSlider = Make("亮度", "brightness", 20, 150, 1, delegate(int v) { return v + "%"; });
            BlurSlider = Make("模糊度", "blur", 1, 24, 1, delegate(int v) { return v + " px"; });
            FadeInSlider = Make("打开渐变", "fadein", 0, 2000, 20, FormatMs);
            FadeOutSlider = Make("关闭渐变", "fadeout", 0, 2000, 20, FormatMs);
            Controls.Add(OpacitySlider);
            Controls.Add(BrightnessSlider);
            Controls.Add(BlurSlider);
            Controls.Add(FadeInSlider);
            Controls.Add(FadeOutSlider);
            _glow = new HoverAnimator(this);
            RefreshFromSettings();
        }

        private static string FormatMs(int value)
        {
            if (value <= 0) return "立即";
            return (value / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " 秒";
        }

        private SliderRow Make(string label, string key, int min, int max, int step, Func<int, string> formatter)
        {
            SliderRow row = new SliderRow(label, min, max, step, min, formatter);
            row.ValueChanged += delegate
            {
                switch (key)
                {
                    case "opacity": AppSettings.SetBackdropOpacity(row.Value / 100f); break;
                    case "brightness": AppSettings.SetBackdropBrightness(row.Value / 100f); break;
                    case "blur": AppSettings.SetBackdropBlur(row.Value); break;
                    case "fadein": AppSettings.SetBackdropFadeInMs(row.Value); break;
                    case "fadeout": AppSettings.SetBackdropFadeOutMs(row.Value); break;
                }
                if (ValueChanged != null) ValueChanged(key, row.Value);
            };
            return row;
        }

        public void RefreshFromSettings()
        {
            OpacitySlider.Value = (int)Math.Round(AppSettings.GetBackdropOpacity() * 100f);
            BrightnessSlider.Value = (int)Math.Round(AppSettings.GetBackdropBrightness() * 100f);
            BlurSlider.Value = AppSettings.GetBackdropBlur();
            FadeInSlider.Value = AppSettings.GetBackdropFadeInMs();
            FadeOutSlider.Value = AppSettings.GetBackdropFadeOutMs();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutRows();
        }

        private void LayoutRows()
        {
            if (OpacitySlider == null) return;
            int padX = PanelTheme.P(20), padTop = PanelTheme.P(11);
            int gapX = PanelTheme.P(26), gapY = PanelTheme.P(2);
            int colW = Math.Max(PanelTheme.P(120), (Width - padX * 2 - gapX) / 2);
            int rowH = PanelTheme.P(52);
            OpacitySlider.SetBounds(padX, padTop, colW, rowH);
            BrightnessSlider.SetBounds(padX + colW + gapX, padTop, colW, rowH);
            BlurSlider.SetBounds(padX, padTop + rowH + gapY, colW, rowH);
            FadeInSlider.SetBounds(padX, padTop + (rowH + gapY) * 2, colW, rowH);
            FadeOutSlider.SetBounds(padX + colW + gapX, padTop + (rowH + gapY) * 2, colW, rowH);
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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6f, PanelTheme.Border, 1f);
            PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }
    }

    /// <summary>Wheel icon and geometry tuning: size, spacing between rings and the inner-ring radius.</summary>
    internal sealed class WheelGeometryCard : Control
    {
        public readonly SliderRow SizeSlider;
        public readonly SliderRow RingSpacingSlider;
        public readonly SliderRow InnerSpacingSlider;
        private readonly HoverAnimator _glow;
        public event Action<string, int> ValueChanged;

        public WheelGeometryCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            SizeSlider = Make("图标大小", "size", 70, 130, 1);
            RingSpacingSlider = Make("环形间距", "ringspacing", 70, 130, 1);
            InnerSpacingSlider = Make("层间半径", "innerspacing", 60, 180, 1);
            Controls.Add(SizeSlider);
            Controls.Add(RingSpacingSlider);
            Controls.Add(InnerSpacingSlider);
            _glow = new HoverAnimator(this);
            RefreshFromSettings();
        }

        private SliderRow Make(string label, string key, int min, int max, int step)
        {
            SliderRow row = new SliderRow(label, min, max, step, min, delegate(int v) { return v + "%"; });
            row.ValueChanged += delegate
            {
                switch (key)
                {
                    case "size": AppSettings.SetWheelSizePercent(row.Value); break;
                    case "ringspacing": AppSettings.SetWheelRingSpacingPercent(row.Value); break;
                    case "innerspacing": AppSettings.SetWheelInnerSpacingPercent(row.Value); break;
                }
                if (ValueChanged != null) ValueChanged(key, row.Value);
            };
            return row;
        }

        public void RefreshFromSettings()
        {
            SizeSlider.Value = AppSettings.GetWheelSizePercent();
            RingSpacingSlider.Value = AppSettings.GetWheelRingSpacingPercent();
            InnerSpacingSlider.Value = AppSettings.GetWheelInnerSpacingPercent();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutRows();
        }

        private void LayoutRows()
        {
            if (SizeSlider == null) return;
            int padX = PanelTheme.P(20), padTop = PanelTheme.P(11);
            int gapX = PanelTheme.P(26), gapY = PanelTheme.P(2);
            int colW = Math.Max(PanelTheme.P(120), (Width - padX * 2 - gapX) / 2);
            int rowH = PanelTheme.P(52);
            SizeSlider.SetBounds(padX, padTop, colW, rowH);
            RingSpacingSlider.SetBounds(padX + colW + gapX, padTop, colW, rowH);
            InnerSpacingSlider.SetBounds(padX, padTop + rowH + gapY, colW, rowH);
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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6f, PanelTheme.Border, 1f);
            PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }
    }

    internal sealed class NavItem : Control
    {
        public readonly string Key;
        private bool _selected;
        private bool _hover;

        public NavItem(string key, string title, GlyphKind glyph)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Key = key;
            Text = title;
            Glyph = glyph;
            Cursor = Cursors.Hand;
            TabStop = true;
            BackColor = PanelTheme.SidebarTop;
            AccessibleRole = AccessibleRole.PageTab;
            AccessibleName = title;
        }

        public GlyphKind Glyph { get; private set; }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF r = new RectangleF(0, 0, w, h);
            if (_selected)
            {
                using (LinearGradientBrush lgb = new LinearGradientBrush(new RectangleF(0, 0, w, h), Color.FromArgb(37, 99, 235), Color.FromArgb(14, 165, 233), 0f))
                using (GraphicsPath path = PanelTheme.RoundPath(new RectangleF(1f, 1f, w - 2f, h - 2f), 12f))
                    g.FillPath(lgb, path);
                PanelTheme.FillRound(g, new RectangleF(0f, h / 2f - 10f, 3.5f, 20f), 2f, Color.FromArgb(191, 219, 254));
            }
            else if (_hover)
            {
                PanelTheme.FillRound(g, new RectangleF(1f, 1f, w - 2f, h - 2f), 12f, Color.FromArgb(24, 255, 255, 255));
            }
            Color fg = _selected ? Color.White : PanelTheme.SidebarText;
            UiGlyphs.Draw(g, Glyph, new RectangleF(16f, (h - 20f) / 2f, 20f, 20f), _selected ? Color.White : Color.FromArgb(147, 197, 253));
            PanelTheme.DrawText(g, Text, PanelTheme.GetFont(14.5f, _selected ? FontStyle.Bold : FontStyle.Regular), fg,
                48f, 0, w - 58f, h, StringAlignment.Near, StringAlignment.Center);
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); return; }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    /// <summary>External-link button that sits on the sidebar's gradient without painting a flat patch.</summary>
    internal sealed class SidebarLinkButton : Control
    {
        private bool _hover;
        private bool _pressed;
        public readonly string Url;

        public SidebarLinkButton(string text, string url)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            Url = url;
            Text = text;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.Link;
            AccessibleName = text;
            AccessibleDescription = url;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = Width / PanelTheme.UiScale, h = Height / PanelTheme.UiScale;
            RectangleF r = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            Color fill = _pressed ? Color.FromArgb(64, 37, 99, 235)
                : (_hover ? Color.FromArgb(52, 59, 130, 246) : Color.FromArgb(25, 59, 130, 246));
            Color border = _hover ? Color.FromArgb(150, 96, 165, 250) : Color.FromArgb(76, 96, 165, 250);
            PanelTheme.FillRound(g, r, 12f, fill);
            PanelTheme.DrawRound(g, r, 12f, border, 1f);

            Color ink = _hover ? Color.White : Color.FromArgb(219, 234, 254);
            float cy = h / 2f;
            // External-link glyph: an open rounded box with an arrow leaving the top-right corner.
            using (Pen pen = new Pen(ink, 1.7f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[]
                {
                    new PointF(21f, cy - 2f),
                    new PointF(21f, cy + 8f),
                    new PointF(10f, cy + 8f),
                    new PointF(10f, cy - 3f),
                    new PointF(16f, cy - 3f)
                });
                g.DrawLine(pen, 16f, cy - 9f, 24f, cy - 9f);
                g.DrawLine(pen, 24f, cy - 9f, 24f, cy - 1f);
                g.DrawLine(pen, 15.5f, cy + 0.5f, 24f, cy - 9f);
            }
            PanelTheme.DrawText(g, Text, PanelTheme.GetFont(12.5f, FontStyle.Bold), ink,
                38f, 0f, w - 52f, h, StringAlignment.Near, StringAlignment.Center);

            if (Focused)
            {
                RectangleF focus = new RectangleF(3f, 3f, w - 6f, h - 6f);
                PanelTheme.DrawRound(g, focus, 9f, Color.FromArgb(175, 147, 197, 253), 1f);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }
    }

    internal sealed class SidebarControl : Panel
    {
        private readonly List<NavItem> _items = new List<NavItem>();
        private SidebarLinkButton _link;
        private bool _wheelEnabled;
        private bool _autoStart;
        public event Action<string> PageRequested;

        public SidebarControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.SidebarTop;
            DoubleBuffered = true;
        }

        public void AddItem(string key, string title, GlyphKind glyph)
        {
            NavItem item = new NavItem(key, title, glyph);
            item.Tag = key;
            item.Click += delegate { if (PageRequested != null) PageRequested(key); };
            _items.Add(item);
            Controls.Add(item);
            Relayout();
        }

        public void AddLink(string text, string url, Action onClick)
        {
            _link = new SidebarLinkButton(text, url);
            _link.Click += delegate { if (onClick != null) onClick(); };
            Controls.Add(_link);
            Relayout();
        }

        public void SelectItem(string key)
        {
            for (int i = 0; i < _items.Count; i++) _items[i].Selected = _items[i].Key == key;
        }

        public void UpdateStatus(bool wheelEnabled, bool autoStart)
        {
            _wheelEnabled = wheelEnabled;
            _autoStart = autoStart;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        private void Relayout()
        {
            int x = PanelTheme.P(12);
            int w = Width - PanelTheme.P(24);
            int y = PanelTheme.P(102);
            int linkTop = Height - PanelTheme.P(172);
            int h = PanelTheme.P(44);
            int gap = PanelTheme.P(6);
            // With many destinations the fixed 44px rows would run into the GitHub link; step the
            // row height (and gap) down until every item fits in the space above the link.
            if (_items.Count > 0)
            {
                int available = linkTop - y - PanelTheme.P(10);
                if (_items.Count * h + (_items.Count - 1) * gap > available)
                {
                    h = PanelTheme.P(38);
                    gap = PanelTheme.P(4);
                    if (_items.Count * h + (_items.Count - 1) * gap > available)
                    {
                        h = PanelTheme.P(34);
                        gap = PanelTheme.P(3);
                    }
                }
            }
            for (int i = 0; i < _items.Count; i++)
            {
                _items[i].SetBounds(x, y + i * (h + gap), w, h);
            }
            if (_link != null) _link.SetBounds(x, linkTop, w, PanelTheme.P(40));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (LinearGradientBrush lgb = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), PanelTheme.SidebarTop, PanelTheme.SidebarBottom, 110f))
                e.Graphics.FillRectangle(lgb, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(PanelTheme.UiScale, PanelTheme.UiScale);
            float w = Width / PanelTheme.UiScale, h = Height / PanelTheme.UiScale;

            // Soft decorative rings in the lower part of the sidebar.
            using (Pen decor = new Pen(Color.FromArgb(12, 255, 255, 255), 1.2f))
            {
                g.DrawEllipse(decor, w - 150f, h - 205f, 290f, 290f);
                g.DrawEllipse(decor, w - 100f, h - 155f, 190f, 190f);
            }

            // Brand tile with the wheel emblem.
            RectangleF tile = new RectangleF(20f, 26f, 42f, 42f);
            using (LinearGradientBrush lgb = new LinearGradientBrush(tile, Color.FromArgb(59, 130, 246), Color.FromArgb(34, 211, 238), 45f))
            using (GraphicsPath path = PanelTheme.RoundPath(tile, 13f))
                g.FillPath(lgb, path);
            UiGlyphs.Draw(g, GlyphKind.Wheel, new RectangleF(tile.X + 9f, tile.Y + 9f, 24f, 24f), Color.White);
            PanelTheme.DrawText(g, "桌面转盘", PanelTheme.GetFont(18f, FontStyle.Bold), Color.White, 72f, 24f, w - 82f, 26f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "控制面板  ·  CONTROL CENTER", PanelTheme.GetFont(9.5f), Color.FromArgb(125, 211, 252), 73f, 49f, w - 82f, 18f, StringAlignment.Near, StringAlignment.Center);

            // Tiny section caption above nav.
            PanelTheme.DrawText(g, "设置导航", PanelTheme.GetFont(10.5f, FontStyle.Bold), Color.FromArgb(105, 126, 160), 26f, 82f, w - 40f, 16f, StringAlignment.Near, StringAlignment.Center);

            // Status card at the bottom.
            RectangleF statusRect = new RectangleF(14f, h - 118f, w - 28f, 72f);
            PanelTheme.FillRound(g, statusRect, 14f, Color.FromArgb(42, 255, 255, 255));
            PanelTheme.DrawRound(g, statusRect, 14f, Color.FromArgb(36, 255, 255, 255), 1f);
            Color dotColor = _wheelEnabled ? Color.FromArgb(52, 211, 153) : Color.FromArgb(148, 163, 184);
            using (SolidBrush glow = new SolidBrush(PanelTheme.Alpha(dotColor, 45)))
                g.FillEllipse(glow, 26f, h - 94f, 18f, 18f);
            using (SolidBrush dot = new SolidBrush(dotColor))
                g.FillEllipse(dot, 31f, h - 89f, 8f, 8f);
            PanelTheme.DrawText(g, _wheelEnabled ? "长按转盘运行中" : "长按转盘已暂停", PanelTheme.GetFont(13f, FontStyle.Bold), Color.White, 52f, h - 98f, w - 76f, 20f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, _autoStart ? "已开启开机自动启动" : "开机自动启动未开启", PanelTheme.GetFont(11.5f), PanelTheme.SidebarMuted, 52f, h - 78f, w - 76f, 18f, StringAlignment.Near, StringAlignment.Center);

            PanelTheme.DrawText(g, "设置即时保存 · 数据仅在本机 · v" + AppVersion.Current, PanelTheme.GetFont(10.5f), Color.FromArgb(106, 125, 158), 0f, h - 34f, w, 18f, StringAlignment.Center, StringAlignment.Center);
        }
    }

    internal sealed class WindowIconButton : Control
    {
        public bool IsClose;
        private bool _hover;
        private bool _pressed;

        public WindowIconButton(bool close)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            IsClose = close;
            Cursor = Cursors.Hand;
            Size = PanelTheme.P(32, 32);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = close ? "关闭" : "最小化";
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
            if (_hover || _pressed)
                g.Clear(IsClose ? Color.FromArgb(196, 43, 28) : Color.FromArgb(228, 228, 228));
            using (Pen pen = new Pen(IsClose && _hover ? Color.White : PanelTheme.TextPrimary, 1f))
            {
                float x = w / 2, y = h / 2;
                if (IsClose)
                {
                    g.DrawLine(pen, x - 5, y - 5, x + 5, y + 5);
                    g.DrawLine(pen, x + 5, y - 5, x - 5, y + 5);
                }
                else g.DrawLine(pen, x - 5, y, x + 5, y);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    }

    internal sealed class ContentHeader : Control
    {
        public string Title;
        public string Subtitle;
        public bool Running = true;
        public readonly WindowIconButton CloseButton;
        public readonly WindowIconButton MinButton;

        public ContentHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            CloseButton = new WindowIconButton(true);
            MinButton = new WindowIconButton(false);
            Controls.Add(CloseButton);
            Controls.Add(MinButton);
            Title = "";
            Subtitle = "";
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int bw = PanelTheme.P(46);
            CloseButton.SetBounds(Width - bw, 0, bw, PanelTheme.P(32));
            MinButton.SetBounds(Width - bw * 2, 0, bw, PanelTheme.P(32));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            PanelTheme.DrawText(g, Title, PanelTheme.GetFont(26f, FontStyle.Bold), PanelTheme.TextPrimary, 24, 26, w - 145, 38, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, Subtitle, PanelTheme.GetFont(13), PanelTheme.TextSecondary, 25, 63, w - 150, 21, StringAlignment.Near, StringAlignment.Center, false, true);
            using (SolidBrush b = new SolidBrush(Running ? Color.FromArgb(15, 123, 15) : PanelTheme.TextMuted))
                g.FillEllipse(b, w - 84, 70, 7, 7);
            PanelTheme.DrawText(g, Running ? "运行中" : "已暂停", PanelTheme.GetFont(12), PanelTheme.TextSecondary, w - 70, 63, 50, 21, StringAlignment.Near, StringAlignment.Center);
        }
    }

    internal sealed class ToastControl : Control
    {
        private readonly Timer _timer = new Timer();
        private bool _success = true;

        public ToastControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Visible = false;
            _timer.Interval = 3600;
            _timer.Tick += delegate { _timer.Stop(); Visible = false; };
        }

        public void ShowToast(string message, bool success)
        {
            Text = message ?? "";
            _success = success;
            if (Parent != null)
            {
                float s = PanelTheme.UiScale;
                float measured = 260f;
                try
                {
                    using (Graphics g = CreateGraphics())
                    {
                        g.ScaleTransform(s, s);
                        measured = g.MeasureString(Text, PanelTheme.GetFont(13f)).Width;
                    }
                }
                catch { }
                float maxW = Math.Max(160f, Parent.ClientSize.Width / s - 48f);
                int w = (int)Math.Round(Math.Min(maxW, measured + 64f) * s);
                int h = PanelTheme.P(42);
                int x = Math.Max(0, (Parent.ClientSize.Width - w) / 2);
                int y = Math.Max(0, Parent.ClientSize.Height - PanelTheme.P(58));
                SetBounds(x, y, w, h);
            }
            Visible = true;
            BringToFront();
            Invalidate();
            _timer.Stop();
            _timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _timer.Stop(); _timer.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            _timer.Stop();
            Visible = false;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (string.IsNullOrEmpty(Text)) return;
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            PanelTheme.FillRound(g, new RectangleF(0, 0, w, h), h / 2f, Color.FromArgb(15, 23, 42));
            Color accent = _success ? Color.FromArgb(52, 211, 153) : Color.FromArgb(248, 113, 113);
            using (SolidBrush dot = new SolidBrush(accent)) g.FillEllipse(dot, 16f, h / 2f - 4f, 8f, 8f);
            PanelTheme.DrawText(g, Text, PanelTheme.GetFont(13f), Color.White, 32f, 0f, w - 46f, h, StringAlignment.Near, StringAlignment.Center);
        }
    }

    internal sealed class PinsPreviewCard : Control
    {
        public readonly PillButton ManageButton;
        private int _count;
        private readonly List<string> _names = new List<string>();

        public PinsPreviewCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.Card;
            ManageButton = new PillButton("管理常用项", PillButtonStyle.Primary);
            Controls.Add(ManageButton);
        }

        public void SetPins(List<string> pins)
        {
            _names.Clear();
            if (pins != null)
            {
                for (int i = 0; i < pins.Count; i++) _names.Add(SpacePinStore.EffectiveName(pins[i]));
            }
            _count = _names.Count;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int bw = PanelTheme.P(122);
            int bh = PanelTheme.P(34);
            ManageButton.SetBounds(Width - PanelTheme.P(20) - bw, (Height - bh) / 2, bw, bh);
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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6f, PanelTheme.Border, 1f);
            PanelTheme.DrawText(g, "转盘空间常用项", PanelTheme.GetFont(15.5f, FontStyle.Bold), PanelTheme.TextPrimary, 20f, 14f, w - 160f, 24f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "已固定 " + _count + " / " + SpacePins.MaxPins + " · 顺序对应转盘第一层", PanelTheme.GetFont(12f), PanelTheme.TextSecondary, 20f, 36f, w - 160f, 20f, StringAlignment.Near, StringAlignment.Center);
            if (_count == 0)
            {
                PanelTheme.DrawText(g, "还没有常用项。把文件夹或应用固定到转盘，长按桌面空白处即可一触即达。", PanelTheme.GetFont(12.5f), PanelTheme.TextMuted, 20f, 62f, w - 42f, 30f, StringAlignment.Near, StringAlignment.Center);
                return;
            }
            float x = 20f, y = 66f;
            float maxX = w - 20f;
            Font chipFont = PanelTheme.GetFont(12f);
            int shown = 0;
            for (int i = 0; i < _names.Count; i++)
            {
                string name = _names[i];
                if (name.Length > 12) name = name.Substring(0, 11) + "…";
                SizeF sz = g.MeasureString(name, chipFont);
                float cw = sz.Width + 22f;
                if (x + cw > maxX && shown > 0) break;
                PanelTheme.FillRound(g, new RectangleF(x, y, cw, 27f), 13.5f, PanelTheme.AccentSoft);
                PanelTheme.DrawText(g, name, chipFont, Color.FromArgb(55, 48, 163), x, y, cw, 27f, StringAlignment.Center, StringAlignment.Center);
                x += cw + 8f;
                shown++;
            }
        }
    }

    internal sealed class PinRowControl : Control
    {
        public readonly int Index;
        public readonly string PinPath;
        public readonly string CustomIconId;
        public string DisplayName;
        private Bitmap _icon;
        private int _hoverButton = -1;
        private bool _hover;
        private readonly HoverAnimator _glow;
        private static readonly int[] ButtonOrder = { 3, 0, 1, 2 };

        public event Action<PinRowControl, int> ActionRequested; // 0 up, 1 down, 2 remove, 3 edit name/icon

        public PinRowControl(int index, string path, string displayName, string customIconId)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Index = index;
            PinPath = path;
            CustomIconId = customIconId ?? "";
            DisplayName = displayName;
            BackColor = PanelTheme.Card;
            _glow = new HoverAnimator(this);
            try { if (CustomIconId.Length > 0) _icon = CustomIconLibrary.Render(CustomIconId, 32); } catch { _icon = null; }
            if (_icon == null)
            {
                try
                {
                    if (SpacePins.IsWebUrl(path)) _icon = SpacePins.CreateUrlIcon(32, path);
                    else _icon = IconExtractor.ExtractIconForPath(path, 32);
                }
                catch { _icon = null; }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _icon != null) { try { _icon.Dispose(); } catch { } _icon = null; }
            base.Dispose(disposing);
        }

        private RectangleF ButtonRect(int which, float w, float h)
        {
            // Logical rectangles for the small actions at the right edge.
            float right = w - 10f;
            float rh = 30f, ry = (h - rh) / 2f;
            if (which == 2) return new RectangleF(right - 50f, ry, 50f, rh);
            if (which == 1) return new RectangleF(right - 50f - 4f - 28f, ry, 28f, rh);
            if (which == 0) return new RectangleF(right - 50f - 4f - 28f - 4f - 28f, ry, 28f, rh);
            return new RectangleF(right - 50f - 4f - 28f - 4f - 28f - 6f - 50f, ry, 50f, rh);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.Card);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF row = new RectangleF(1f, 1f, w - 2f, h - 2f);
            PanelTheme.FillRound(g, row, 5f, _hover ? Color.FromArgb(241, 245, 249) : PanelTheme.CardSoft);
            PanelTheme.DrawRound(g, row, 5f, PanelTheme.Border, 1f);

            // Number badge / icon tile.
            RectangleF tile = new RectangleF(12f, (h - 32f) / 2f, 32f, 32f);
            PanelTheme.FillRound(g, tile, 9f, PanelTheme.Alpha(PanelTheme.Accent, 20));
            if (_icon != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_icon, new RectangleF(tile.X + 4f, tile.Y + 4f, 24f, 24f));
            }
            else
            {
                PanelTheme.DrawText(g, (Index + 1).ToString(CultureInfo.InvariantCulture), PanelTheme.GetFont(13f, FontStyle.Bold), PanelTheme.Accent, tile.X, tile.Y, tile.Width, tile.Height, StringAlignment.Center, StringAlignment.Center);
            }

            float textX = 56f;
            float textW = w - textX - 192f;
            PanelTheme.DrawText(g, DisplayName, PanelTheme.GetFont(14f, FontStyle.Bold), PanelTheme.TextPrimary, textX, 8f, textW, 19f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, PinPath, PanelTheme.GetFont(11f), PanelTheme.TextMuted, textX, 26f, textW, 16f, StringAlignment.Near, StringAlignment.Center, false, true);

            // Action buttons.
            string[] labels = { "↑", "↓", "移除", "编辑" };
            bool canUp = Index > 0;
            for (int k = 0; k < ButtonOrder.Length; k++)
            {
                int i = ButtonOrder[k];
                RectangleF br = ButtonRect(i, w, h);
                bool hovered = _hoverButton == i;
                Color fill = hovered ? (i == 2 ? Color.FromArgb(254, 226, 226) : Color.FromArgb(219, 234, 254)) : Color.FromArgb(241, 245, 249);
                PanelTheme.FillRound(g, br, 8f, fill);
                Color fg = i == 2 ? (hovered ? Color.FromArgb(185, 28, 28) : Color.FromArgb(100, 116, 139)) : (hovered ? PanelTheme.Accent : Color.FromArgb(100, 116, 139));
                if (i == 0 && !canUp) fg = Color.FromArgb(203, 213, 225);
                Font f = i < 2 ? PanelTheme.GetFont(15f, FontStyle.Bold) : PanelTheme.GetFont(11.5f, FontStyle.Bold);
                PanelTheme.DrawText(g, labels[i], f, fg, br.X, br.Y, br.Width, br.Height, StringAlignment.Center, StringAlignment.Center);
            }
            PanelTheme.DrawHoverGlow(g, row, 5f, _glow.Amount);
        }

        private int HitButton(int x, int y)
        {
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            PointF lp = new PointF(x / s, y / s);
            for (int i = 0; i < 4; i++)
                if (ButtonRect(i, w, h).Contains(lp)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = HitButton(e.X, e.Y);
            if (hit != _hoverButton) { _hoverButton = hit; Invalidate(); }
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false; _hoverButton = -1; Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitButton(e.X, e.Y);
            if (hit >= 0 && ActionRequested != null) ActionRequested(this, hit);
        }
    }

    /// <summary>Compact footer inside the pins card that chooses how web-address pins are opened.</summary>
    internal sealed class BrowserSettingBar : Control
    {
        public event EventHandler DefaultRequested;
        public event EventHandler ChooseRequested;

        private readonly PillButton _defaultButton;
        private readonly PillButton _chooseButton;
        private string _browserPath = "";
        private readonly HoverAnimator _glow;

        public BrowserSettingBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.Card;
            _defaultButton = new PillButton("使用系统默认", PillButtonStyle.Secondary);
            _chooseButton = new PillButton("选择浏览器…", PillButtonStyle.Secondary);
            _defaultButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _chooseButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _defaultButton.Click += delegate { if (DefaultRequested != null) DefaultRequested(this, EventArgs.Empty); };
            _chooseButton.Click += delegate { if (ChooseRequested != null) ChooseRequested(this, EventArgs.Empty); };
            Controls.Add(_defaultButton);
            Controls.Add(_chooseButton);
            AccessibleName = "网址打开方式";
            AccessibleDescription = "使用系统默认浏览器，或选择一个浏览器程序来打开转盘空间中的网址。";
            _glow = new HoverAnimator(this);
        }

        public string BrowserPath
        {
            get { return _browserPath; }
            set
            {
                string next = (value ?? "").Trim();
                if (_browserPath == next) return;
                _browserPath = next;
                Invalidate();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int h = PanelTheme.P(30);
            int y = Math.Max(0, (Height - h) / 2);
            int defaultW = PanelTheme.P(108), chooseW = PanelTheme.P(120);
            _chooseButton.SetBounds(Width - PanelTheme.P(12) - chooseW, y, chooseW, h);
            _defaultButton.SetBounds(_chooseButton.Left - PanelTheme.P(6) - defaultW, y, defaultW, h);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.Card);
        }

        private static void DrawGlobe(Graphics g, float cx, float cy, float radius, float stroke)
        {
            using (Pen pen = new Pen(Color.FromArgb(245, 255, 255, 255), stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2f, radius * 2f);
                g.DrawEllipse(pen, cx - radius * 0.5f, cy - radius, radius, radius * 2f);
                g.DrawLine(pen, cx - radius, cy, cx + radius, cy);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF bar = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            PanelTheme.FillRound(g, bar, 5f, PanelTheme.AccentSoft);
            PanelTheme.DrawRound(g, bar, 5f, PanelTheme.Alpha(PanelTheme.AccentBright, 44), 1f);

            RectangleF tile = new RectangleF(10f, (h - 30f) / 2f, 30f, 30f);
            using (LinearGradientBrush brush = new LinearGradientBrush(tile, Color.FromArgb(37, 99, 235), Color.FromArgb(6, 182, 212), 45f))
            using (GraphicsPath tilePath = PanelTheme.RoundPath(tile, 9f))
                g.FillPath(brush, tilePath);
            DrawGlobe(g, tile.X + tile.Width / 2f, tile.Y + tile.Height / 2f, 7.4f, 1.65f);

            PanelTheme.DrawText(g, "网址打开方式", PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextPrimary, 49f, 5f, 160f, 19f, StringAlignment.Near, StringAlignment.Center);
            string filename = "";
            try { if (_browserPath.Length > 0) filename = Path.GetFileName(_browserPath); } catch { filename = _browserPath; }
            string status;
            Color statusColor = PanelTheme.TextSecondary;
            if (_browserPath.Length == 0) status = "当前使用系统默认浏览器";
            else if (!WebLinkLauncher.IsUsableBrowser(_browserPath))
            {
                status = "找不到 " + filename + "，将回退为系统默认浏览器";
                statusColor = PanelTheme.Danger;
            }
            else status = "当前使用：" + filename + " · 仅对网址常用项生效";
            float statusW = Math.Max(80f, _defaultButton.Left / s - 57f);
            PanelTheme.DrawText(g, status, PanelTheme.GetFont(11f), statusColor, 49f, 23f, statusW, 17f, StringAlignment.Near, StringAlignment.Center, false, true);
            _defaultButton.Enabled = _browserPath.Length > 0;
            PanelTheme.DrawHoverGlow(g, bar, 5f, _glow.Amount);
        }
    }

    /// <summary>Small themed modal used by the 转盘空间 page to add a website to the inner ring.</summary>
    internal sealed class AddUrlDialog : Form
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private readonly TextBox _input;
        private readonly Label _error;
        private readonly PillButton _okButton;
        private readonly PillButton _cancelButton;

        public string UrlValue { get; private set; }

        public AddUrlDialog()
        {
            UrlValue = "";
            Text = "添加网址";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = PanelTheme.P(500, 250);
            KeyPreview = true;

            _input = new TextBox();
            _input.BorderStyle = BorderStyle.FixedSingle;
            _input.AutoSize = false;
            _input.Font = PanelTheme.GetFont(14f);
            _input.BackColor = Color.White;
            _input.ForeColor = PanelTheme.TextPrimary;
            _input.AccessibleName = "网址";
            Controls.Add(_input);

            _error = new Label();
            _error.AutoSize = false;
            _error.BackColor = Color.Transparent;
            _error.ForeColor = PanelTheme.Danger;
            _error.Font = PanelTheme.GetFont(11.5f);
            _error.Text = "";
            Controls.Add(_error);

            _okButton = new PillButton("添加到转盘", PillButtonStyle.Primary);
            _cancelButton = new PillButton("取消", PillButtonStyle.Secondary);
            _okButton.Click += delegate { Submit(); };
            _cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_okButton);
            Controls.Add(_cancelButton);

            _input.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; Submit(); }
                else if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            LayoutDialog();
        }

        private void LayoutDialog()
        {
            if (_input == null || _error == null || _okButton == null || _cancelButton == null) return;
            int w = ClientSize.Width;
            _input.SetBounds(PanelTheme.P(24), PanelTheme.P(102), w - PanelTheme.P(48), PanelTheme.P(34));
            _error.SetBounds(PanelTheme.P(26), PanelTheme.P(140), w - PanelTheme.P(52), PanelTheme.P(20));
            _okButton.SetBounds(w - PanelTheme.P(24) - PanelTheme.P(128), PanelTheme.P(186), PanelTheme.P(128), PanelTheme.P(34));
            _cancelButton.SetBounds(_okButton.Left - PanelTheme.P(8) - PanelTheme.P(88), PanelTheme.P(186), PanelTheme.P(88), PanelTheme.P(34));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = ClientSize.Width / s;
            PanelTheme.DrawText(g, "添加网址到转盘空间", PanelTheme.GetFont(18f, FontStyle.Bold), PanelTheme.TextPrimary, 24f, 18f, w - 48f, 30f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "输入要固定的网址。不写协议时会自动补全 https://，网址会显示在转盘空间内环。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary, 24f, 56f, w - 48f, 36f, StringAlignment.Near, StringAlignment.Near, true, false);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { SendMessage(_input.Handle, 0x1501, new IntPtr(1), "例如：https://example.com 或 example.com"); } catch { }
            _input.Focus();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutDialog();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Submit()
        {
            string normalized;
            if (!SpacePins.TryNormalizeWebUrl(_input.Text, out normalized))
            {
                _error.Text = "请输入有效的网址，例如 https://example.com";
                _input.Focus();
                _input.SelectAll();
                return;
            }
            UrlValue = normalized;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class PinsEditorCard : Control
    {
        public event Action<string, bool> Notify;   // message, success
        public event EventHandler PinsChanged;
        public event EventHandler DefaultBrowserRequested;
        public event EventHandler ChooseBrowserRequested;

        private readonly PillButton _addFolder;
        private readonly PillButton _addApp;
        private readonly PillButton _addUrl;
        private readonly BrowserSettingBar _browserBar;
        private readonly List<PinRowControl> _rows = new List<PinRowControl>();
        private List<string> _pins = new List<string>();
        private bool _dropHover;
        public bool ShowBrowserBar = true;

        public void SetShowBrowserBar(bool show)
        {
            ShowBrowserBar = show;
            _browserBar.Visible = show;
            ArrangeChildren();
            Invalidate();
        }

        public PinsEditorCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.Card;
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragLeave += delegate { _dropHover = false; Invalidate(); };
            DragDrop += OnDragDrop;
            _addFolder = new PillButton("+ 添加文件夹", PillButtonStyle.Secondary);
            _addApp = new PillButton("+ 添加应用", PillButtonStyle.Secondary);
            _addUrl = new PillButton("+ 添加网址", PillButtonStyle.Secondary);
            Font buttonFont = PanelTheme.GetFont(13f, FontStyle.Bold);
            _addFolder.Font = buttonFont;
            _addApp.Font = buttonFont;
            _addUrl.Font = buttonFont;
            _addFolder.Click += OnAddFolder;
            _addApp.Click += OnAddApp;
            _addUrl.Click += OnAddUrl;
            _browserBar = new BrowserSettingBar();
            _browserBar.DefaultRequested += delegate { if (DefaultBrowserRequested != null) DefaultBrowserRequested(this, EventArgs.Empty); };
            _browserBar.ChooseRequested += delegate { if (ChooseBrowserRequested != null) ChooseBrowserRequested(this, EventArgs.Empty); };
            Controls.Add(_addFolder);
            Controls.Add(_addApp);
            Controls.Add(_addUrl);
            Controls.Add(_browserBar);
            ReloadFromDisk();
        }

        public string BrowserPath
        {
            get { return _browserBar.BrowserPath; }
            set { _browserBar.BrowserPath = value; }
        }

        public void ReloadFromDisk()
        {
            _pins = SpacePins.Normalize(SpacePins.Load());
            for (int i = 0; i < _rows.Count; i++)
            {
                Controls.Remove(_rows[i]);
                _rows[i].Dispose();
            }
            _rows.Clear();
            for (int i = 0; i < _pins.Count; i++)
            {
                SpacePinProfile profile = SpacePinStore.Get(_pins[i]);
                string name = profile.DisplayName.Length > 0 ? profile.DisplayName : SpacePins.DisplayNameOf(_pins[i]);
                PinRowControl row = new PinRowControl(i, _pins[i], name, profile.IconId);
                row.ActionRequested += OnRowAction;
                row.AllowDrop = true;
                row.DragEnter += OnDragEnter;
                row.DragLeave += delegate { _dropHover = false; Invalidate(); };
                row.DragDrop += OnDragDrop;
                _rows.Add(row);
                Controls.Add(row);
            }
            ArrangeChildren();
            Invalidate();
        }

        private void ArrangeChildren()
        {
            int bw = PanelTheme.P(100);
            int bh = PanelTheme.P(34);
            int gap = PanelTheme.P(6);
            _addUrl.SetBounds(Width - PanelTheme.P(18) - bw, PanelTheme.P(18), bw, bh);
            _addApp.SetBounds(_addUrl.Left - gap - bw, PanelTheme.P(18), bw, bh);
            _addFolder.SetBounds(_addApp.Left - gap - bw, PanelTheme.P(18), bw, bh);
            int x = PanelTheme.P(18);
            int ww = Width - PanelTheme.P(36);
            int rowH = PanelTheme.P(50);
            int rowGap = PanelTheme.P(6);
            int top = PanelTheme.P(64);
            for (int i = 0; i < _rows.Count; i++)
                _rows[i].SetBounds(x, top + i * (rowH + rowGap), ww, rowH);
            int barH = PanelTheme.P(46);
            if (ShowBrowserBar) _browserBar.SetBounds(x, Height - PanelTheme.P(16) - barH, ww, barH);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeChildren(); }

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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 6f, _dropHover ? PanelTheme.AccentBright : PanelTheme.Border, _dropHover ? 2f : 1f);
            PanelTheme.DrawText(g, "转盘空间常用项", PanelTheme.GetFont(15.5f, FontStyle.Bold), PanelTheme.TextPrimary, 20f, 15f, w - 300f, 24f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "最多 " + SpacePins.MaxPins + " 个 · 文件夹、应用或网址 · 点「编辑」可自定义名称和图标", PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary, 20f, 38f, w - 300f, 20f, StringAlignment.Near, StringAlignment.Center);

            if (_pins.Count == 0)
            {
                RectangleF empty = new RectangleF(18f, 64f, w - 36f, Math.Max(80f, h - 64f - 16f - (ShowBrowserBar ? 46f : 0f) - 12f));
                PanelTheme.FillRound(g, empty, 12f, PanelTheme.CardSoft);
                using (Pen dash = new Pen(PanelTheme.BorderStrong, 1.2f))
                {
                    dash.DashStyle = DashStyle.Dash;
                    using (GraphicsPath path = PanelTheme.RoundPath(empty, 12f)) g.DrawPath(dash, path);
                }
                PanelTheme.FillRound(g, new RectangleF(w / 2f - 24f, 92f, 48f, 48f), 14f, PanelTheme.AccentSoft);
                UiGlyphs.Draw(g, GlyphKind.Folder, new RectangleF(w / 2f - 13f, 103f, 26f, 26f), PanelTheme.Accent);
                PanelTheme.DrawText(g, "还没有常用项", PanelTheme.GetFont(14f, FontStyle.Bold), PanelTheme.TextPrimary, 0f, 146f, w, 22f, StringAlignment.Center, StringAlignment.Center);
                PanelTheme.DrawText(g, "点击右上角添加文件夹、应用或网址，也可以把桌面图标直接拖到这里。", PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary, 0f, 170f, w, 20f, StringAlignment.Center, StringAlignment.Center);
            }
        }

        private void OnAddUrl(object sender, EventArgs e)
        {
            using (AddUrlDialog dialog = new AddUrlDialog())
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                string message;
                bool ok = SpacePins.TryAdd(dialog.UrlValue, out message);
                ReloadFromDisk();
                if (ok && PinsChanged != null) PinsChanged(this, EventArgs.Empty);
                if (Notify != null) Notify(message, ok);
            }
        }

        private void OnAddFolder(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog())
            {
                fb.Description = "选择要固定到转盘空间的文件夹";
                fb.ShowNewFolderButton = false;
                try { fb.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } catch { }
                if (fb.ShowDialog(FindForm()) != DialogResult.OK) return;
                string message;
                bool ok = SpacePins.TryAdd(fb.SelectedPath, out message);
                ReloadFromDisk();
                if (PinsChanged != null) PinsChanged(this, EventArgs.Empty);
                if (Notify != null) Notify(message, ok);
            }
        }

        private void OnAddApp(object sender, EventArgs e)
        {
            using (OpenFileDialog od = new OpenFileDialog())
            {
                od.Title = "选择要固定到转盘空间的应用或快捷方式";
                od.Filter = "程序与快捷方式|*.exe;*.lnk;*.url;*.bat;*.cmd;*.com;*.appref-ms;*.ps1|所有文件|*.*";
                od.CheckFileExists = true;
                od.Multiselect = true;
                try { od.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } catch { }
                if (od.ShowDialog(FindForm()) != DialogResult.OK) return;
                int added = 0;
                string lastMessage = "";
                bool anyFailed = false;
                for (int i = 0; i < od.FileNames.Length; i++)
                {
                    string message;
                    bool ok = SpacePins.TryAdd(od.FileNames[i], out message);
                    lastMessage = message;
                    if (ok) added++;
                    else anyFailed = true;
                }
                ReloadFromDisk();
                if (added > 0 && PinsChanged != null) PinsChanged(this, EventArgs.Empty);
                if (Notify != null)
                {
                    if (added > 1) Notify("已添加 " + added + " 个常用项到转盘空间。", true);
                    else Notify(lastMessage, added > 0 || !anyFailed);
                }
            }
        }

        private void OnRowAction(PinRowControl row, int action)
        {
            List<string> pins = SpacePins.Normalize(SpacePins.Load());
            int idx = -1;
            for (int i = 0; i < pins.Count; i++)
                if (string.Equals(pins[i], row.PinPath, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            if (idx < 0) { ReloadFromDisk(); return; }
            if (action == 3)
            {
                using (PinEditDialog dialog = new PinEditDialog(row.PinPath))
                {
                    if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                    ReloadFromDisk();
                    if (PinsChanged != null) PinsChanged(this, EventArgs.Empty);
                    if (Notify != null) Notify(dialog.ResultMessage, true);
                }
                return;
            }
            if (action == 2)
            {
                pins.RemoveAt(idx);
                SpacePinStore.Remove(row.PinPath);
            }
            else if (action == 0 && idx > 0)
            {
                string tmp = pins[idx - 1]; pins[idx - 1] = pins[idx]; pins[idx] = tmp;
            }
            else if (action == 1 && idx < pins.Count - 1)
            {
                string tmp = pins[idx + 1]; pins[idx + 1] = pins[idx]; pins[idx] = tmp;
            }
            else return;
            bool saved = SpacePins.Save(pins);
            ReloadFromDisk();
            if (PinsChanged != null) PinsChanged(this, EventArgs.Empty);
            if (Notify != null)
            {
                if (!saved) Notify("保存失败，请检查 " + SpacePins.DataFile + " 是否可写。", false);
                else if (action == 2) Notify("已从转盘空间移除该常用项。", true);
                else Notify("已调整常用项的排列顺序。", true);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Link;
                _dropHover = true;
                Invalidate();
            }
            else e.Effect = DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            _dropHover = false;
            Invalidate();
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            int added = 0;
            string lastMessage = "";
            for (int i = 0; i < files.Length; i++)
            {
                string message;
                bool ok = SpacePins.TryAdd(files[i], out message);
                lastMessage = message;
                if (ok) added++;
            }
            ReloadFromDisk();
            if (added > 0 && PinsChanged != null) PinsChanged(this, EventArgs.Empty);
            if (Notify != null)
            {
                if (added > 1) Notify("已添加 " + added + " 个常用项到转盘空间。", true);
                else Notify(lastMessage, added > 0);
            }
        }
    }

    internal sealed class EffectCard : Control
    {
        private const float DeleteWidth = 58f;
        private const float DeleteHeight = 30f;
        private const float DeleteGap = 12f;
        private const float SelectionRadius = 10f;
        private const float SelectionRightMargin = 24f;
        public readonly string EffectId;
        public readonly string DisplayName;
        public readonly string SourcePath;
        public readonly string Description;
        public readonly bool Animated;
        public readonly bool BuiltIn;
        public event Action<string> SelectedRequested;
        public event Action<EffectCard> DeleteRequested;
        private bool _selected;
        private bool _hover;
        private readonly HoverAnimator _glow;
        private readonly PillButton _deleteButton;

        public EffectCard(BackdropEffectEntry entry, string description)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.PageBg;
            EffectId = entry.Id;
            DisplayName = entry.DisplayName;
            SourcePath = entry.Source ?? "";
            Description = description ?? "";
            Animated = entry.Animated;
            BuiltIn = entry.BuiltIn;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.RadioButton;
            AccessibleName = entry.DisplayName;
            _glow = new HoverAnimator(this);
            if (!BuiltIn)
            {
                _deleteButton = new PillButton("删除", PillButtonStyle.Danger);
                _deleteButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
                _deleteButton.AccessibleName = "删除插件 " + entry.DisplayName;
                _deleteButton.BackColor = CardFill;
                _deleteButton.Click += delegate { if (DeleteRequested != null) DeleteRequested(this); };
                Controls.Add(_deleteButton);
            }
        }

        private Color CardFill
        {
            get { return _selected ? Color.FromArgb(239, 246, 255) : (_hover ? Color.FromArgb(250, 251, 253) : PanelTheme.Card); }
        }

        public bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected != value)
                {
                    _selected = value;
                    if (_deleteButton != null) _deleteButton.BackColor = CardFill;
                    Invalidate();
                }
            }
        }

        public static string Describe(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "classic": return "沉稳克制的灰色渐变，专注不打扰";
                case "gradient": return "深空蓝黑过渡到柔光的经典底色";
                case "aurora": return "柔和流动的极光色带";
                case "stars": return "缓缓闪烁的星尘与夜空";
                case "ripples": return "轻柔扩散的水面波纹";
                case "grid": return "低对比度的科技网格";
                case "rain": return "斜落的雨丝与湿润夜色";
                case "bokeh": return "漂浮的柔焦光斑";
                default: return "来自插件的自定义灰幕背景特效";
            }
        }

        public static void PaintSwatch(Graphics g, RectangleF r, string id)
        {
            GraphicsState state = g.Save();
            using (GraphicsPath path = PanelTheme.RoundPath(r, 12f))
            {
                g.SetClip(path);
                string key = (id ?? "").ToLowerInvariant();
                Color c1, c2;
                switch (key)
                {
                    case "classic": c1 = Color.FromArgb(100, 116, 139); c2 = Color.FromArgb(51, 65, 85); break;
                    case "gradient": c1 = Color.FromArgb(30, 41, 82); c2 = Color.FromArgb(79, 70, 229); break;
                    case "aurora": c1 = Color.FromArgb(13, 148, 136); c2 = Color.FromArgb(124, 58, 237); break;
                    case "stars": c1 = Color.FromArgb(15, 23, 42); c2 = Color.FromArgb(30, 58, 138); break;
                    case "ripples": c1 = Color.FromArgb(14, 116, 144); c2 = Color.FromArgb(59, 130, 246); break;
                    case "grid": c1 = Color.FromArgb(30, 58, 95); c2 = Color.FromArgb(51, 65, 85); break;
                    case "rain": c1 = Color.FromArgb(30, 41, 59); c2 = Color.FromArgb(71, 85, 105); break;
                    case "bokeh": c1 = Color.FromArgb(88, 28, 135); c2 = Color.FromArgb(192, 38, 211); break;
                    default: c1 = Color.FromArgb(79, 70, 229); c2 = Color.FromArgb(168, 85, 247); break;
                }
                using (LinearGradientBrush bg = new LinearGradientBrush(r, c1, c2, 35f)) g.FillRectangle(bg, r);
                if (key == "stars")
                {
                    using (SolidBrush star = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                    {
                        g.FillEllipse(star, r.X + r.Width * 0.20f, r.Y + r.Height * 0.22f, 2.4f, 2.4f);
                        g.FillEllipse(star, r.X + r.Width * 0.58f, r.Y + r.Height * 0.18f, 1.8f, 1.8f);
                        g.FillEllipse(star, r.X + r.Width * 0.72f, r.Y + r.Height * 0.62f, 2.2f, 2.2f);
                        g.FillEllipse(star, r.X + r.Width * 0.36f, r.Y + r.Height * 0.74f, 1.6f, 1.6f);
                    }
                }
                else if (key == "grid")
                {
                    using (Pen line = new Pen(Color.FromArgb(55, 191, 219, 254), 1f))
                    {
                        for (int i = 1; i < 4; i++) g.DrawLine(line, r.X + r.Width * i / 4f, r.Y, r.X + r.Width * i / 4f, r.Bottom);
                        for (int i = 1; i < 3; i++) g.DrawLine(line, r.X, r.Y + r.Height * i / 3f, r.Right, r.Y + r.Height * i / 3f);
                    }
                }
                else if (key == "ripples")
                {
                    using (Pen ring = new Pen(Color.FromArgb(95, 224, 242, 254), 1.4f))
                    {
                        g.DrawEllipse(ring, r.X + r.Width * 0.22f, r.Y + r.Height * 0.22f, r.Width * 0.56f, r.Height * 0.56f);
                        g.DrawEllipse(ring, r.X + r.Width * 0.36f, r.Y + r.Height * 0.36f, r.Width * 0.28f, r.Height * 0.28f);
                    }
                }
                else if (key == "rain")
                {
                    using (Pen drop = new Pen(Color.FromArgb(90, 226, 232, 240), 1.2f))
                    {
                        g.DrawLine(drop, r.X + r.Width * 0.28f, r.Y + r.Height * 0.18f, r.X + r.Width * 0.18f, r.Y + r.Height * 0.52f);
                        g.DrawLine(drop, r.X + r.Width * 0.58f, r.Y + r.Height * 0.42f, r.X + r.Width * 0.47f, r.Y + r.Height * 0.82f);
                        g.DrawLine(drop, r.X + r.Width * 0.80f, r.Y + r.Height * 0.22f, r.X + r.Width * 0.70f, r.Y + r.Height * 0.54f);
                    }
                }
                else if (key == "bokeh")
                {
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(85, 253, 230, 138)))
                    {
                        g.FillEllipse(glow, r.X + r.Width * 0.16f, r.Y + r.Height * 0.18f, r.Width * 0.42f, r.Height * 0.46f);
                        g.FillEllipse(glow, r.X + r.Width * 0.56f, r.Y + r.Height * 0.40f, r.Width * 0.30f, r.Height * 0.36f);
                    }
                }
                else if (key == "aurora")
                {
                    using (Pen band = new Pen(Color.FromArgb(100, 167, 243, 208), 4f))
                    {
                        band.StartCap = LineCap.Round; band.EndCap = LineCap.Round;
                        g.DrawBezier(band, r.X + 4f, r.Y + r.Height * 0.72f, r.X + r.Width * 0.35f, r.Y + r.Height * 0.05f, r.X + r.Width * 0.55f, r.Y + r.Height * 0.95f, r.Right - 4f, r.Y + r.Height * 0.30f);
                    }
                }
                else if (!(key == "classic" || key == "gradient"))
                {
                    using (SolidBrush dot = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
                        g.FillEllipse(dot, r.X + r.Width * 0.34f, r.Y + r.Height * 0.34f, r.Width * 0.32f, r.Height * 0.32f);
                }
                else
                {
                    using (Pen line = new Pen(Color.FromArgb(70, 255, 255, 255), 1.3f))
                        g.DrawArc(line, r.X + r.Width * 0.18f, r.Y + r.Height * 0.42f, r.Width * 0.64f, r.Height * 0.64f, 195, 150);
                }
            }
            g.Restore(state);
            using (Pen edge = new Pen(Color.FromArgb(28, 15, 23, 42), 1f)) g.DrawPath(edge, PanelTheme.RoundPath(r, 12f));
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
            PanelTheme.FillRound(g, card, 6f, CardFill);
            PanelTheme.DrawRound(g, card, 6f, _selected ? PanelTheme.Accent : (_hover ? PanelTheme.BorderStrong : PanelTheme.Border), _selected ? 1.8f : 1f);
            PaintSwatch(g, new RectangleF(12f, (h - 46f) / 2f, 46f, 46f), EffectId);

            float textX = 70f;
            float rx = w - SelectionRightMargin, ry = 21f;
            float titleW;
            if (!BuiltIn)
            {
                // The delete button sits before (to the left of) the selection dot,
                // with the dot keeping its usual far-right position on every card.
                float buttonLeft = rx - SelectionRadius - DeleteGap - DeleteWidth;
                titleW = buttonLeft - 8f - textX;
            }
            else
            {
                titleW = w - textX - 46f;
            }
            PanelTheme.DrawText(g, DisplayName, PanelTheme.GetFont(14.5f, FontStyle.Bold), PanelTheme.TextPrimary, textX, 12f, titleW, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, Description, PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary, textX, 33f, titleW, 17f, StringAlignment.Near, StringAlignment.Center, false, true);

            float badgeX = textX;
            Font bf = PanelTheme.GetFont(10.5f, FontStyle.Bold);
            if (!BuiltIn)
            {
                SizeF sz = g.MeasureString("插件", bf);
                RectangleF b = new RectangleF(badgeX, 51f, sz.Width + 12f, 16f);
                PanelTheme.FillRound(g, b, 8f, Color.FromArgb(237, 233, 254));
                PanelTheme.DrawText(g, "插件", bf, Color.FromArgb(109, 40, 217), b.X, b.Y, b.Width, b.Height, StringAlignment.Center, StringAlignment.Center);
                badgeX = b.Right + 5f;
            }
            if (Animated)
            {
                SizeF sz = g.MeasureString("动态", bf);
                RectangleF b = new RectangleF(badgeX, 51f, sz.Width + 12f, 16f);
                PanelTheme.FillRound(g, b, 8f, Color.FromArgb(224, 242, 254));
                PanelTheme.DrawText(g, "动态", bf, Color.FromArgb(3, 105, 161), b.X, b.Y, b.Width, b.Height, StringAlignment.Center, StringAlignment.Center);
            }

            if (_selected)
            {
                using (SolidBrush fill = new SolidBrush(PanelTheme.Accent))
                    g.FillEllipse(fill, rx - 10f, ry - 10f, 20f, 20f);
                UiGlyphs.Draw(g, GlyphKind.Check, new RectangleF(rx - 8f, ry - 8f, 16f, 16f), Color.White);
            }
            else
            {
                using (Pen ring = new Pen(PanelTheme.BorderStrong, 1.4f))
                    g.DrawEllipse(ring, rx - 9f, ry - 9f, 18f, 18f);
            }
            if (!_selected) PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_deleteButton != null)
            {
                float s = PanelTheme.UiScale;
                int bw = (int)Math.Round(DeleteWidth * s);
                int bh = (int)Math.Round(DeleteHeight * s);
                int right = Width - (int)Math.Round((SelectionRightMargin + SelectionRadius + DeleteGap) * s);
                _deleteButton.SetBounds(right - bw, (Height - bh) / 2, bw, bh);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; if (_deleteButton != null) _deleteButton.BackColor = CardFill; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; if (_deleteButton != null) _deleteButton.BackColor = CardFill; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (SelectedRequested != null) SelectedRequested(EffectId);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); return; }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    /// <summary>
    /// One row in the plugin manager. Plugin rows carry their own switch and delete
    /// button; built-in entries are listed read-only.
    /// </summary>
    internal sealed class PluginCard : Control
    {
        private const float DeleteWidth = 72f;
        private const float ToggleWidth = 46f;
        private const float ToggleHeight = 26f;
        private const float ButtonHeight = 32f;
        private const float RightMargin = 18f;
        private const float ControlGap = 14f;
        private const float DisabledFillR = 248f;
        private const float DisabledFillG = 250f;
        private const float DisabledFillB = 252f;

        public readonly string PluginId;
        public readonly string SourcePath;
        public readonly bool IsBuiltIn;
        private readonly string _displayName;
        private readonly string _typeLabel;
        private readonly string _meta;
        private readonly string _source;
        private readonly bool _effectPlugin;
        private readonly bool _resident;
        private readonly ToggleSwitch _toggle;
        private readonly PillButton _deleteButton;
        private readonly PillButton _settingsButton;
        private readonly IList<PluginParameterSection> _parameterSections;
        private bool _enabled;
        private bool _hover;
        private readonly HoverAnimator _glow;

        public event Action<PluginCard, bool> EnabledRequested;
        public event Action<PluginCard> DeleteRequested;
        public event Action<PluginCard> SettingsRequested;

        public bool EnabledState { get { return _enabled; } }
        public string DisplayName { get { return _displayName; } }
        public bool HasParameterSettings { get { return _parameterSections.Count > 0; } }
        public IList<PluginParameterSection> ParameterSections { get { return _parameterSections; } }

        public PluginCard(string id, string displayName, string typeLabel, string meta, string source, bool builtIn, bool enabled, bool effectPlugin, bool resident = false, IList<PluginParameterSection> parameterSections = null)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            PluginId = id ?? "";
            SourcePath = source ?? "";
            IsBuiltIn = builtIn;
            _displayName = string.IsNullOrEmpty(displayName) ? (id ?? "") : displayName;
            _typeLabel = typeLabel ?? "";
            _meta = meta ?? "";
            _source = source ?? "";
            _effectPlugin = effectPlugin;
            _resident = resident;
            _enabled = builtIn || enabled;
            _parameterSections = new List<PluginParameterSection>();
            if (!builtIn && parameterSections != null)
            {
                for (int i = 0; i < parameterSections.Count; i++)
                    if (parameterSections[i] != null) _parameterSections.Add(parameterSections[i]);
            }
            BackColor = CurrentFill();
            _glow = new HoverAnimator(this);
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = _displayName;

            if (!builtIn)
            {
                _toggle = new ToggleSwitch();
                _toggle.Checked = enabled;
                _toggle.TabStop = true;
                _toggle.AccessibleName = "启用或停用 " + _displayName;
                _toggle.CheckedChanged += delegate
                {
                    if (EnabledRequested != null) EnabledRequested(this, _toggle.Checked);
                };
                Controls.Add(_toggle);

                _deleteButton = new PillButton("删除", PillButtonStyle.Danger);
                _deleteButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
                _deleteButton.AccessibleName = "删除插件 " + _displayName;
                _deleteButton.Click += delegate
                {
                    if (DeleteRequested != null) DeleteRequested(this);
                };
                Controls.Add(_deleteButton);

                if (_parameterSections.Count > 0)
                {
                    string settingsLabel = _parameterSections.Count == 1 && _parameterSections[0].PluginId == "clipboard-history"
                        ? "记录上限" : "参数设置";
                    _settingsButton = new PillButton(settingsLabel, PillButtonStyle.Secondary);
                    _settingsButton.Font = PanelTheme.GetFont(12f, FontStyle.Bold);
                    _settingsButton.AccessibleName = settingsLabel + " " + _displayName;
                    _settingsButton.Click += delegate
                    {
                        if (SettingsRequested != null) SettingsRequested(this);
                    };
                    Controls.Add(_settingsButton);
                }
            }
        }

        private Color CurrentFill()
        {
            return _enabled ? PanelTheme.Card : Color.FromArgb((int)DisabledFillR, (int)DisabledFillG, (int)DisabledFillB);
        }

        /// <summary>Updates the visual state after the registry accepted a change.</summary>
        public void SetEnabledState(bool enabled)
        {
            if (IsBuiltIn) enabled = true;
            if (_enabled == enabled) return;
            _enabled = enabled;
            if (_toggle != null && _toggle.Checked != enabled) _toggle.Checked = enabled;
            BackColor = CurrentFill();
            Invalidate(true);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_toggle != null && _deleteButton != null)
            {
                float s = PanelTheme.UiScale;
                int deleteW = (int)Math.Round(DeleteWidth * s), buttonH = (int)Math.Round(ButtonHeight * s);
                int toggleW = (int)Math.Round(ToggleWidth * s), toggleH = (int)Math.Round(ToggleHeight * s);
                int right = Width - (int)Math.Round(RightMargin * s);
                _deleteButton.SetBounds(right - deleteW, (Height - buttonH) / 2, deleteW, buttonH);
                _toggle.SetBounds(_deleteButton.Left - (int)Math.Round(ControlGap * s) - toggleW, (Height - toggleH) / 2, toggleW, toggleH);
                if (_settingsButton != null)
                {
                    // Leave room for the state pill between the switch and this button.
                    int settingsW = (int)Math.Round(86f * s);
                    int stateReserve = (int)Math.Round(76f * s);
                    _settingsButton.SetBounds(_toggle.Left - stateReserve - settingsW, (Height - buttonH) / 2, settingsW, buttonH);
                }
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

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
            PanelTheme.FillRound(g, card, 6f, CurrentFill());
            PanelTheme.DrawRound(g, card, 6f, _hover && _enabled ? PanelTheme.BorderStrong : PanelTheme.Border, 1f);

            // Kind icon tile.
            RectangleF tile = new RectangleF(18f, (h - 46f) / 2f, 46f, 46f);
            Color tileFill, iconColor;
            if (_resident)
            {
                tileFill = _enabled ? Color.FromArgb(224, 242, 254) : Color.FromArgb(241, 245, 249);
                iconColor = _enabled ? Color.FromArgb(2, 132, 199) : Color.FromArgb(148, 163, 184);
            }
            else if (_effectPlugin)
            {
                tileFill = _enabled ? Color.FromArgb(236, 254, 255) : Color.FromArgb(241, 245, 249);
                iconColor = _enabled ? Color.FromArgb(8, 145, 178) : Color.FromArgb(148, 163, 184);
            }
            else
            {
                tileFill = _enabled ? Color.FromArgb(245, 243, 255) : Color.FromArgb(241, 245, 249);
                iconColor = _enabled ? Color.FromArgb(124, 58, 237) : Color.FromArgb(148, 163, 184);
            }
            PanelTheme.FillRound(g, tile, 12f, tileFill);
            if (_resident)
                UiGlyphs.Draw(g, GlyphKind.Wheel, new RectangleF(tile.X + 12f, tile.Y + 12f, 22f, 22f), iconColor);
            else if (_effectPlugin)
                UiGlyphs.Draw(g, GlyphKind.Backdrop, new RectangleF(tile.X + 11f, tile.Y + 11f, 24f, 24f), iconColor);
            else
                UiGlyphs.Draw(g, GlyphKind.Sparkle, new RectangleF(tile.X + 12f, tile.Y + 12f, 22f, 22f), iconColor);

            float textX = 78f;
            float textW = Math.Max(40f, w - textX - (IsBuiltIn ? 112f : 246f) - (_settingsButton != null ? 100f : 0f));
            PanelTheme.DrawText(g, _displayName, PanelTheme.GetFont(15f, FontStyle.Bold),
                _enabled ? PanelTheme.TextPrimary : PanelTheme.TextSecondary, textX, 12f, textW, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
            string meta = _meta;
            if (!string.IsNullOrEmpty(_typeLabel))
            {
                if (meta.Length > 0) meta = _typeLabel + "  ·  " + meta; else meta = _typeLabel;
            }
            PanelTheme.DrawText(g, meta, PanelTheme.GetFont(12f), _enabled ? PanelTheme.TextSecondary : PanelTheme.TextMuted,
                textX, 36f, textW, 18f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, _enabled ? _source : (_source.Length > 0 ? _source + "  ·  已停用" : "已停用"), PanelTheme.GetFont(11f), PanelTheme.TextMuted,
                textX, 58f, textW, 16f, StringAlignment.Near, StringAlignment.Center, false, true);

            if (IsBuiltIn)
            {
                string tag = "内置";
                Font tf = PanelTheme.GetFont(11f, FontStyle.Bold);
                SizeF sz = g.MeasureString(tag, tf);
                float pw = sz.Width + 20f;
                RectangleF pill = new RectangleF(w - 20f - pw, (h - 24f) / 2f, pw, 24f);
                PanelTheme.FillRound(g, pill, 12f, PanelTheme.AccentSoft);
                PanelTheme.DrawText(g, tag, tf, PanelTheme.Accent, pill.X, pill.Y, pill.Width, pill.Height, StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                // State pill sits directly before the switch.
                float right = w - RightMargin;
                float toggleX = right - DeleteWidth - ControlGap - ToggleWidth;
                string state = _enabled ? "已启用" : "已停用";
                Font sf = PanelTheme.GetFont(11f, FontStyle.Bold);
                SizeF sz = g.MeasureString(state, sf);
                float pw = sz.Width + 18f, ph = 24f;
                RectangleF pill = new RectangleF(toggleX - 12f - pw, (h - ph) / 2f, pw, ph);
                PanelTheme.FillRound(g, pill, 12f, _enabled ? Color.FromArgb(220, 252, 231) : Color.FromArgb(241, 245, 249));
                PanelTheme.DrawText(g, state, sf, _enabled ? Color.FromArgb(21, 128, 61) : Color.FromArgb(100, 116, 139),
                    pill.X, pill.Y, pill.Width, pill.Height, StringAlignment.Center, StringAlignment.Center);
            }
            PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }
    }

    internal sealed class EmptyStateCard : Control
    {
        public string Title;
        public string Subtitle;
        public EmptyStateCard(string title, string subtitle)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            Title = title;
            Subtitle = subtitle;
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
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            using (Pen dash = new Pen(PanelTheme.BorderStrong, 1.3f))
            {
                dash.DashStyle = DashStyle.Dash;
                using (GraphicsPath path = PanelTheme.RoundPath(card, 16f)) g.DrawPath(dash, path);
            }
            float cy = h / 2f;
            PanelTheme.FillRound(g, new RectangleF(w / 2f - 28f, cy - 62f, 56f, 56f), 16f, Color.FromArgb(245, 243, 255));
            UiGlyphs.Draw(g, GlyphKind.Sparkle, new RectangleF(w / 2f - 15f, cy - 49f, 30f, 30f), Color.FromArgb(124, 58, 237));
            PanelTheme.DrawText(g, Title, PanelTheme.GetFont(15f, FontStyle.Bold), PanelTheme.TextPrimary, 20f, cy + 2f, w - 40f, 24f, StringAlignment.Center, StringAlignment.Center);
            PanelTheme.DrawText(g, Subtitle, PanelTheme.GetFont(12f), PanelTheme.TextSecondary, 30f, cy + 28f, w - 60f, 40f, StringAlignment.Center, StringAlignment.Near, true);
        }
    }
}
