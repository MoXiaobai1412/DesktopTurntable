using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a slowly turning jewel-toned mandala.
    /// Every layer is D8 symmetric: an eight-petal motif whose half-shape is mirrored
    /// about its own axis, repeated at 45 degree steps. Outer sepals, main lotus petals,
    /// a teal middle ring and rose inner petals breathe and counter-rotate around a
    /// pulsing eight-pointed star, all in pure GDI+ vector drawing.
    /// The mandala follows the long-press position, falling back to the screen centre.
    /// </summary>
    public sealed class MandalaEffect : BackdropEffect
    {
        private static readonly Color[] DustPalette = new Color[]
        {
            Color.FromArgb(255, 232, 176), Color.FromArgb(170, 236, 232),
            Color.FromArgb(214, 192, 255), Color.FromArgb(255, 250, 238)
        };

        private readonly GraphicsPath _petal;
        private readonly GraphicsPath _lens;
        private readonly GraphicsPath _star;
        private readonly SolidBrush _fill;
        private readonly SolidBrush _sheen;
        private readonly SolidBrush _bead;
        private readonly Pen _outline;

        public MandalaEffect()
        {
            // One petal along +X, symmetric about the X axis (the radial symmetry line).
            _petal = new GraphicsPath();
            _petal.StartFigure();
            _petal.AddBezier(0.03f, 0f, 0.10f, -0.24f, 0.44f, -0.34f, 0.64f, -0.24f);
            _petal.AddBezier(0.64f, -0.24f, 0.86f, -0.15f, 0.97f, -0.05f, 1.0f, 0f);
            _petal.AddBezier(1.0f, 0f, 0.97f, 0.05f, 0.86f, 0.15f, 0.64f, 0.24f);
            _petal.AddBezier(0.64f, 0.24f, 0.44f, 0.34f, 0.10f, 0.24f, 0.03f, 0f);
            _petal.CloseFigure();

            // A slender highlight down the spine of each petal.
            _lens = new GraphicsPath();
            _lens.StartFigure();
            _lens.AddBezier(0.10f, 0f, 0.26f, -0.10f, 0.55f, -0.09f, 0.82f, 0f);
            _lens.AddBezier(0.82f, 0f, 0.55f, 0.09f, 0.26f, 0.10f, 0.10f, 0f);
            _lens.CloseFigure();

            // Eight-pointed star, tips on +X and every 45 degrees, valleys in between.
            PointF[] starPoints = new PointF[16];
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4.0;
                double b = a + Math.PI / 8.0;
                starPoints[i * 2] = new PointF((float)Math.Cos(a), (float)Math.Sin(a));
                starPoints[i * 2 + 1] = new PointF(0.38f * (float)Math.Cos(b), 0.38f * (float)Math.Sin(b));
            }
            _star = new GraphicsPath();
            _star.AddPolygon(starPoints);

            _fill = new SolidBrush(Color.Black);
            _sheen = new SolidBrush(Color.Black);
            _bead = new SolidBrush(Color.Black);
            _outline = new Pen(Color.Black, 1f);
            _outline.LineJoin = LineJoin.Round;
            _outline.StartCap = LineCap.Round;
            _outline.EndCap = LineCap.Round;
        }

        public override string Id { get { return "example-mandala"; } }
        public override string DisplayName { get { return "万花曼陀罗"; } }
        public override bool Animated { get { return true; } }

        // ---------------------------------------------------------------------------------
        // Cached static layer
        // ---------------------------------------------------------------------------------

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float w = bounds.Width, h = bounds.Height;
            float x = bounds.X, y = bounds.Y;
            float min = Math.Min(w, h);
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float cx = HasOrigin ? OriginX : x + w * 0.5f;
            float cy = HasOrigin ? OriginY : y + h * 0.5f;
            float R = min * 0.36f;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.Default;

            // Opaque deep-indigo velvet canvas.
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(x, y, w, h + 1f), Color.FromArgb(255, 7, 6, 24), Color.FromArgb(255, 20, 9, 36), 62f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.42f, 0.74f, 1f };
                blend.Colors = new Color[]
                {
                    Color.FromArgb(255, 6, 5, 22), Color.FromArgb(255, 10, 7, 30),
                    Color.FromArgb(255, 22, 10, 38), Color.FromArgb(255, 8, 9, 26)
                };
                bg.InterpolationColors = blend;
                g.FillRectangle(bg, x, y, w, h + 1f);
            }

            // Soft ambient colour washes, painted once.
            DrawGlow(g, x + w * 0.18f, y + h * 0.78f, min * 0.62f, min * 0.52f, Color.FromArgb(64, 14, 104, 120));
            DrawGlow(g, x + w * 0.84f, y + h * 0.16f, min * 0.56f, min * 0.48f, Color.FromArgb(54, 112, 34, 118));
            // Warm halo and a violet bloom behind the mandala.
            DrawGlow(g, cx, cy, R * 1.62f, R * 1.62f, Color.FromArgb(132, 78, 40, 146));
            DrawGlow(g, cx, cy, R * 0.92f, R * 0.92f, Color.FromArgb(80, 232, 150, 92));

            // Two faint concentric guide rings for depth.
            using (Pen ring = new Pen(Color.FromArgb(52, 244, 204, 132), 1.15f * dpi))
            {
                float rr = R * 1.035f;
                g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
            }
            using (Pen ring = new Pen(Color.FromArgb(34, 128, 224, 214), 1.0f * dpi))
            {
                float rr = R * 1.12f;
                ring.DashStyle = DashStyle.Dot;
                g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
            }

            DrawStaticDust(g, cx, cy, R, dpi);
        }

        private static void DrawGlow(Graphics g, float cx, float cy, float rx, float ry, Color color)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(cx, cy);
                    brush.CenterColor = color;
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, color.R, color.G, color.B) };
                    g.FillPath(brush, path);
                }
            }
        }

        private static void DrawStaticDust(Graphics g, float cx, float cy, float R, float dpi)
        {
            using (SolidBrush dust = new SolidBrush(Color.Black))
            {
                for (int i = 0; i < 14; i++)
                {
                    float ang = Hash01(i, 11) * 6.2831853f;
                    float rad = (1.12f + 1.05f * Hash01(i, 12)) * R;
                    float size = (0.7f + 1.7f * Hash01(i, 13) * Hash01(i, 13)) * dpi;
                    int alpha = 40 + (int)(96f * Hash01(i, 14));
                    Color c = DustPalette[(int)(Hash01(i, 15) * DustPalette.Length) % DustPalette.Length];
                    dust.Color = Color.FromArgb(Math.Min(255, alpha), c.R, c.G, c.B);
                    for (int k = 0; k < 8; k++)
                    {
                        float rot = k * 0.78539816f;
                        float a1 = ang + rot, a2 = -ang + rot;
                        float px1 = cx + rad * (float)Math.Cos(a1);
                        float py1 = cy + rad * (float)Math.Sin(a1);
                        float px2 = cx + rad * (float)Math.Cos(a2);
                        float py2 = cy + rad * (float)Math.Sin(a2);
                        g.FillEllipse(dust, px1 - size, py1 - size, size * 2f, size * 2f);
                        g.FillEllipse(dust, px2 - size, py2 - size, size * 2f, size * 2f);
                    }
                }
            }
        }

        // ---------------------------------------------------------------------------------
        // Cheap per-frame layer
        // ---------------------------------------------------------------------------------

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height, x = bounds.X, y = bounds.Y;
            float min = Math.Min(w, h);
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float cx = HasOrigin ? OriginX : x + w * 0.5f;
            float cy = HasOrigin ? OriginY : y + h * 0.5f;
            float R = min * 0.36f;
            float t = (float)(seconds % 3600.0);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _outline.DashStyle = DashStyle.Solid;

            float breathOuter = 1f + 0.026f * (float)Math.Sin(t * 0.62f);
            float breathMid = 1f + 0.034f * (float)Math.Sin(t * 0.78f + 1.1f);
            float breathInner = 1f + 0.046f * (float)Math.Sin(t * 0.95f + 2.2f);
            float pulse = 0.5f + 0.5f * (float)Math.Sin(t * 1.7f);

            GraphicsState root = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);

                // Pulsing dotted halo.
                float hs = R * (1.10f + 0.008f * pulse);
                _outline.Color = Color.FromArgb((int)(30f + 30f * pulse), 250, 212, 138);
                _outline.Width = 1.2f * dpi / R;
                _outline.DashStyle = DashStyle.Dot;
                g.DrawEllipse(_outline, -hs, -hs, hs * 2f, hs * 2f);
                _outline.DashStyle = DashStyle.Solid;

                // Layer 1: outer sepals in teal, peeking through the gaps between petals.
                DrawPetalRing(g, R, 0.86f * breathOuter, 22.5f + t * 2.2f,
                    Color.FromArgb(118, 16, 100, 110), Color.FromArgb(152, 96, 226, 214),
                    Color.FromArgb(46, 200, 255, 246), dpi);

                // Layer 2: the main plum-and-gold petals.
                DrawPetalRing(g, R, 1.0f * breathOuter, t * 4.2f,
                    Color.FromArgb(160, 128, 40, 104), Color.FromArgb(192, 248, 208, 136),
                    Color.FromArgb(62, 255, 230, 180), dpi);

                // Jewelled beads floating in the gaps, rotating with the main petals.
                DrawBeads(g, R * 0.80f * breathOuter, 22.5f + t * 4.2f, R * 0.028f * (0.86f + 0.24f * pulse), pulse);

                // Layer 3: teal middle petals counter-rotating.
                DrawPetalRing(g, R, 0.655f * breathMid, 22.5f - t * 6.5f,
                    Color.FromArgb(168, 14, 116, 132), Color.FromArgb(200, 186, 250, 246),
                    Color.FromArgb(64, 236, 255, 252), dpi);

                // Layer 4: rose inner petals.
                DrawPetalRing(g, R, 0.43f * breathInner, t * 10.0f,
                    Color.FromArgb(174, 180, 54, 118), Color.FromArgb(206, 255, 224, 174),
                    Color.FromArgb(72, 255, 242, 224), dpi);

                // Two hairline rings tying the rings together.
                _outline.Width = 1.0f * dpi / R;
                _outline.Color = Color.FromArgb((int)(50f + 34f * pulse), 200, 244, 238);
                float rMid = R * 0.565f * breathMid;
                g.DrawEllipse(_outline, -rMid, -rMid, rMid * 2f, rMid * 2f);
                _outline.Color = Color.FromArgb((int)(56f + 40f * pulse), 255, 226, 168);
                float rIn = R * 0.305f * breathInner;
                g.DrawEllipse(_outline, -rIn, -rIn, rIn * 2f, rIn * 2f);

                // Layer 5: pulsing eight-pointed star at the heart.
                GraphicsState star = g.Save();
                g.ScaleTransform(R * 0.262f * breathInner * (0.96f + 0.06f * pulse), R * 0.262f * breathInner * (0.96f + 0.06f * pulse));
                g.RotateTransform(22.5f + t * 13.0f);
                _fill.Color = Color.FromArgb((int)(178f + 50f * pulse), 248, 202, 114);
                g.FillPath(_fill, _star);
                _outline.Color = Color.FromArgb(226, 255, 246, 212);
                _outline.Width = 1.3f * dpi / (R * 0.262f * breathInner);
                g.DrawPath(_outline, _star);
                g.ScaleTransform(0.54f, 0.54f);
                g.RotateTransform(22.5f - t * 30.0f);
                _fill.Color = Color.FromArgb((int)(140f + 80f * pulse), 255, 244, 218);
                g.FillPath(_fill, _star);
                g.Restore(star);

                // Small white-hot heart glow.
                float core = R * (0.075f + 0.018f * pulse);
                _bead.Color = Color.FromArgb((int)(50f + 40f * pulse), 255, 224, 160);
                g.FillEllipse(_bead, -core, -core, core * 2f, core * 2f);
                float core2 = R * 0.036f;
                _bead.Color = Color.FromArgb(236, 255, 250, 232);
                g.FillEllipse(_bead, -core2, -core2, core2 * 2f, core2 * 2f);
            }
            finally { g.Restore(root); }
        }

        private void DrawPetalRing(Graphics g, float R, float scale, float rotationDeg,
            Color fill, Color outline, Color lens, float dpi)
        {
            float unit = R * scale;
            GraphicsState state = g.Save();
            try
            {
                g.RotateTransform(rotationDeg);
                g.ScaleTransform(unit, unit);
                _outline.Color = outline;
                _outline.Width = 1.7f * dpi / unit;
                _outline.DashStyle = DashStyle.Solid;
                for (int i = 0; i < 8; i++)
                {
                    _fill.Color = fill;
                    g.FillPath(_fill, _petal);
                    _sheen.Color = lens;
                    g.FillPath(_sheen, _lens);
                    g.DrawPath(_outline, _petal);
                    g.RotateTransform(45f);
                }
            }
            finally { g.Restore(state); }
        }

        private void DrawBeads(Graphics g, float radius, float rotationDeg, float bead, float pulse)
        {
            GraphicsState state = g.Save();
            try
            {
                g.RotateTransform(rotationDeg);
                for (int i = 0; i < 8; i++)
                {
                    float px = radius * (float)Math.Cos(i * Math.PI / 4.0);
                    float py = radius * (float)Math.Sin(i * Math.PI / 4.0);
                    _bead.Color = Color.FromArgb((int)(34f + 26f * pulse), 255, 222, 154);
                    float glow = bead * 2.5f;
                    g.FillEllipse(_bead, px - glow, py - glow, glow * 2f, glow * 2f);
                    _bead.Color = Color.FromArgb((int)(176f + 50f * pulse), 255, 230, 168);
                    g.FillEllipse(_bead, px - bead, py - bead, bead * 2f, bead * 2f);
                    _bead.Color = Color.FromArgb(226, 255, 252, 236);
                    float small = bead * 0.42f;
                    g.FillEllipse(_bead, px - small, py - small, small * 2f, small * 2f);
                }
            }
            finally { g.Restore(state); }
        }

        private static float Hash01(int index, int salt)
        {
            unchecked
            {
                uint v = (uint)(index + 1) * 747796405u + (uint)salt * 2891336453u + 0x9e3779b9u;
                v = ((v >> (int)((v >> 28) + 4u)) ^ v) * 277803737u;
                v = (v >> 22) ^ v;
                return (v & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
