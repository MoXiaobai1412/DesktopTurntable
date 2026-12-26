using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a luminous lotus floating on a midnight pond.
    /// Three rings of twelve petals (a D12 dihedral arrangement) open, breathe and
    /// counter-rotate around a golden seed pod while concentric ripples spread across
    /// the water. Pure vector drawing with cached paths, pens and brushes.
    /// The lotus follows the long-press position, falling back to the screen centre.
    /// </summary>
    public sealed class LotusEffect : BackdropEffect
    {
        private static readonly Color[] SparkPalette = new Color[]
        {
            Color.FromArgb(198, 250, 246), Color.FromArgb(255, 246, 232),
            Color.FromArgb(186, 244, 224), Color.FromArgb(255, 232, 214)
        };

        private readonly GraphicsPath _petal;
        private readonly GraphicsPath _sheen;
        private readonly SolidBrush _fill;
        private readonly SolidBrush _sheenBrush;
        private readonly SolidBrush _dot;
        private readonly Pen _outline;

        public LotusEffect()
        {
            // A broad lotus petal along +X, symmetric about the X axis.
            _petal = new GraphicsPath();
            _petal.StartFigure();
            _petal.AddBezier(0.10f, 0f, 0.18f, -0.20f, 0.46f, -0.31f, 0.74f, -0.23f);
            _petal.AddBezier(0.74f, -0.23f, 0.89f, -0.18f, 0.98f, -0.07f, 1.0f, 0f);
            _petal.AddBezier(1.0f, 0f, 0.98f, 0.07f, 0.89f, 0.18f, 0.74f, 0.23f);
            _petal.AddBezier(0.74f, 0.23f, 0.46f, 0.31f, 0.18f, 0.20f, 0.10f, 0f);
            _petal.CloseFigure();

            // A soft central vein that catches the light.
            _sheen = new GraphicsPath();
            _sheen.StartFigure();
            _sheen.AddBezier(0.20f, 0f, 0.34f, -0.085f, 0.66f, -0.09f, 0.95f, 0f);
            _sheen.AddBezier(0.95f, 0f, 0.66f, 0.09f, 0.34f, 0.085f, 0.20f, 0f);
            _sheen.CloseFigure();

            _fill = new SolidBrush(Color.Black);
            _sheenBrush = new SolidBrush(Color.Black);
            _dot = new SolidBrush(Color.Black);
            _outline = new Pen(Color.Black, 1f);
            _outline.LineJoin = LineJoin.Round;
            _outline.StartCap = LineCap.Round;
            _outline.EndCap = LineCap.Round;
        }

        public override string Id { get { return "example-lotus"; } }
        public override string DisplayName { get { return "镜水莲华"; } }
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
            float R = min * 0.355f;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.Default;

            // Opaque deep-water gradient.
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(x, y, w, h + 1f), Color.FromArgb(255, 9, 38, 48), Color.FromArgb(255, 2, 13, 22), 90f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.38f, 0.72f, 1f };
                blend.Colors = new Color[]
                {
                    Color.FromArgb(255, 8, 36, 46), Color.FromArgb(255, 8, 34, 46),
                    Color.FromArgb(255, 4, 22, 34), Color.FromArgb(255, 2, 11, 20)
                };
                bg.InterpolationColors = blend;
                g.FillRectangle(bg, x, y, w, h + 1f);
            }

            // Cool light rising from the water plus a warm kiss behind the flower.
            DrawGlow(g, cx, cy, R * 2.0f, R * 2.0f, Color.FromArgb(84, 36, 128, 136));
            DrawGlow(g, cx, cy, R * 1.1f, R * 1.1f, Color.FromArgb(34, 64, 172, 170));
            DrawGlow(g, cx, cy, R * 0.62f, R * 0.62f, Color.FromArgb(42, 255, 190, 130));
            DrawGlow(g, x + w * 0.16f, y + h * 0.14f, min * 0.50f, min * 0.40f, Color.FromArgb(44, 24, 104, 112));
            DrawGlow(g, x + w * 0.86f, y + h * 0.86f, min * 0.55f, min * 0.45f, Color.FromArgb(40, 18, 94, 110));

            // Faint still-water rings around the lotus.
            float[] radii = new float[] { 1.20f, 1.34f, 1.52f };
            int[] alphas = new int[] { 44, 32, 22 };
            for (int i = 0; i < radii.Length; i++)
            {
                using (Pen ring = new Pen(Color.FromArgb(alphas[i], 170, 236, 232), 1.1f * dpi))
                {
                    ring.DashStyle = i == 1 ? DashStyle.Dot : DashStyle.Solid;
                    float rr = R * radii[i];
                    g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
                }
            }

            DrawStaticSparkles(g, cx, cy, R, dpi);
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

        private static void DrawStaticSparkles(Graphics g, float cx, float cy, float R, float dpi)
        {
            using (SolidBrush dust = new SolidBrush(Color.Black))
            {
                for (int i = 0; i < 11; i++)
                {
                    float ang = Hash01(i, 21) * 6.2831853f;
                    float rad = (1.08f + 0.92f * Hash01(i, 22)) * R;
                    float size = (0.6f + 1.5f * Hash01(i, 23) * Hash01(i, 23)) * dpi;
                    int alpha = 34 + (int)(84f * Hash01(i, 24));
                    Color c = SparkPalette[(int)(Hash01(i, 25) * SparkPalette.Length) % SparkPalette.Length];
                    dust.Color = Color.FromArgb(Math.Min(255, alpha), c.R, c.G, c.B);
                    // D12: twelve rotations plus a mirrored set across the X axis.
                    for (int m = 0; m < 2; m++)
                    {
                        float baseAng = m == 0 ? ang : -ang;
                        for (int k = 0; k < 12; k++)
                        {
                            float a = baseAng + k * 0.52359878f;
                            float px = cx + rad * (float)Math.Cos(a);
                            float py = cy + rad * (float)Math.Sin(a);
                            g.FillEllipse(dust, px - size, py - size, size * 2f, size * 2f);
                        }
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
            float R = min * 0.355f;
            float t = (float)(seconds % 3600.0);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _outline.DashStyle = DashStyle.Solid;

            float openOuter = 1f + 0.035f * (float)Math.Sin(t * 0.55f);
            float openMid = 1f + 0.042f * (float)Math.Sin(t * 0.72f + 1.0f);
            float openInner = 1f + 0.052f * (float)Math.Sin(t * 0.92f + 2.1f);
            float pulse = 0.5f + 0.5f * (float)Math.Sin(t * 1.35f);

            GraphicsState root = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);

                // Expanding concentric ripples on the pond (period 7.7 s each, offset phases).
                for (int k = 0; k < 3; k++)
                {
                    float phase = (t * 0.13f + k * 0.3333f) % 1f;
                    float rr = R * (1.06f + 0.46f * phase);
                    int alpha = (int)(62f * (1f - phase) * (1f - phase) + 3f);
                    _outline.Width = 1.35f * dpi;
                    _outline.Color = Color.FromArgb(Math.Min(255, alpha), 186, 242, 236);
                    g.DrawEllipse(_outline, -rr, -rr, rr * 2f, rr * 2f);
                }

                // Layer 1: outer ring of twelve broad rose petals.
                DrawPetalRing(g, R, 1.0f * openOuter, t * 1.5f,
                    Color.FromArgb(138, 200, 88, 134), Color.FromArgb(86, 255, 214, 230),
                    Color.FromArgb(168, 255, 196, 220), dpi, 1.8f);

                // Layer 2: middle ring, offset by half a step and turning the other way.
                DrawPetalRing(g, R, 0.74f * openMid, 15f - t * 2.1f,
                    Color.FromArgb(154, 216, 124, 160), Color.FromArgb(92, 255, 232, 240),
                    Color.FromArgb(178, 255, 220, 234), dpi, 1.6f);

                // Layer 3: inner ring, brighter and pinker.
                DrawPetalRing(g, R, 0.50f * openInner, t * 2.9f,
                    Color.FromArgb(170, 238, 156, 180), Color.FromArgb(116, 255, 244, 238),
                    Color.FromArgb(196, 255, 234, 228), dpi, 1.5f);

                // Layer 4: golden heart, seed pod and ring of stamens.
                float glowR = R * (0.235f + 0.02f * pulse);
                _dot.Color = Color.FromArgb((int)(26f + 22f * pulse), 255, 204, 132);
                g.FillEllipse(_dot, -glowR, -glowR, glowR * 2f, glowR * 2f);
                float glowR2 = R * (0.155f + 0.012f * pulse);
                _dot.Color = Color.FromArgb((int)(46f + 30f * pulse), 255, 220, 150);
                g.FillEllipse(_dot, -glowR2, -glowR2, glowR2 * 2f, glowR2 * 2f);

                float podR = R * 0.112f;
                _dot.Color = Color.FromArgb(206, 252, 206, 130);
                g.FillEllipse(_dot, -podR, -podR, podR * 2f, podR * 2f);
                _outline.Width = 1.4f * dpi;
                _outline.Color = Color.FromArgb(222, 255, 244, 208);
                g.DrawEllipse(_outline, -podR, -podR, podR * 2f, podR * 2f);

                GraphicsState stamens = g.Save();
                try
                {
                    g.RotateTransform(t * 7.0f);
                    float stR = R * 0.078f;
                    float bead = R * 0.0145f;
                    for (int k = 0; k < 12; k++)
                    {
                        float a = k * 0.52359878f;
                        float px = stR * (float)Math.Cos(a);
                        float py = stR * (float)Math.Sin(a);
                        _dot.Color = Color.FromArgb((int)(56f + 36f * pulse), 255, 240, 190);
                        g.FillEllipse(_dot, px - bead * 2.2f, py - bead * 2.2f, bead * 4.4f, bead * 4.4f);
                        _dot.Color = Color.FromArgb(232, 255, 248, 216);
                        g.FillEllipse(_dot, px - bead, py - bead, bead * 2f, bead * 2f);
                    }
                }
                finally { g.Restore(stamens); }

                float coreR = R * 0.032f;
                _dot.Color = Color.FromArgb(238, 255, 250, 228);
                g.FillEllipse(_dot, -coreR, -coreR, coreR * 2f, coreR * 2f);

                // Drifting light motes on the water, twelve-fold symmetric.
                for (int k = 0; k < 12; k++)
                {
                    float a = k * 0.52359878f + t * 0.021f;
                    bool big = (k % 2) == 0;
                    float tt = big ? (t * 1.25f) : (t * 0.9f + 1.7f);
                    float tw = 0.5f + 0.5f * (float)Math.Sin(tt);
                    float rad = R * (1.36f + 0.03f * (float)Math.Sin(t * 0.8f + (big ? 0f : 1.3f)));
                    float px = rad * (float)Math.Cos(a);
                    float py = rad * (float)Math.Sin(a);
                    float size = (big ? 1.9f : 1.3f) * dpi;
                    Color c = SparkPalette[k % SparkPalette.Length];
                    _dot.Color = Color.FromArgb((int)(18f + 22f * tw), c.R, c.G, c.B);
                    g.FillEllipse(_dot, px - size * 2.6f, py - size * 2.6f, size * 5.2f, size * 5.2f);
                    _dot.Color = Color.FromArgb((int)(86f + 138f * tw), c.R, c.G, c.B);
                    g.FillEllipse(_dot, px - size, py - size, size * 2f, size * 2f);
                }
            }
            finally { g.Restore(root); }
        }

        private void DrawPetalRing(Graphics g, float R, float scale, float rotationDeg,
            Color fill, Color sheen, Color outline, float dpi, float strokePx)
        {
            float unit = R * scale;
            GraphicsState state = g.Save();
            try
            {
                g.RotateTransform(rotationDeg);
                g.ScaleTransform(unit, unit);
                _outline.Color = outline;
                _outline.Width = strokePx * dpi / unit;
                _outline.DashStyle = DashStyle.Solid;
                for (int i = 0; i < 12; i++)
                {
                    _fill.Color = fill;
                    g.FillPath(_fill, _petal);
                    _sheenBrush.Color = sheen;
                    g.FillPath(_sheenBrush, _sheen);
                    g.DrawPath(_outline, _petal);
                    g.RotateTransform(30f);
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
