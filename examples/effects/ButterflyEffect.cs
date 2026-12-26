using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a jewelled swallowtail hovering in a plum dusk.
    /// The composition is bilaterally symmetric: one right-hand wing set is drawn and
    /// mirrored across the body axis, so every vein, pearl and scallop has an exact twin.
    /// The wings fold and unfold with a slow flap while the butterfly drifts gently.
    /// Pure vector drawing with cached paths, pens and brushes.
    /// The butterfly follows the long-press position, falling back to the screen centre.
    /// </summary>
    public sealed class ButterflyEffect : BackdropEffect
    {
        private static readonly Color[] SpotPalette = new Color[]
        {
            Color.FromArgb(255, 226, 168), Color.FromArgb(255, 206, 196),
            Color.FromArgb(186, 244, 236), Color.FromArgb(255, 240, 214)
        };
        private static readonly Color[] DustPalette = new Color[]
        {
            Color.FromArgb(255, 232, 178), Color.FromArgb(190, 236, 236),
            Color.FromArgb(220, 196, 255), Color.FromArgb(255, 250, 238)
        };

        private readonly GraphicsPath _foreWing;
        private readonly GraphicsPath _foreInner;
        private readonly GraphicsPath _foreVeins;
        private readonly GraphicsPath _hindWing;
        private readonly GraphicsPath _hindInner;
        private readonly GraphicsPath _hindVeins;
        private readonly GraphicsPath _abdomen;
        private readonly GraphicsPath _antennae;
        private readonly SolidBrush _fill;
        private readonly SolidBrush _dot;
        private readonly Pen _outline;

        private static readonly float[] ForeSpotX = new float[] { 0.85f, 0.78f, 0.62f, 0.66f, 0.92f, 0.52f, 0.40f, 0.72f };
        private static readonly float[] ForeSpotY = new float[] { -0.64f, -0.48f, -0.20f, -0.36f, -0.50f, -0.06f, -0.42f, -0.66f };
        private static readonly float[] ForeSpotR = new float[] { 0.062f, 0.044f, 0.038f, 0.028f, 0.024f, 0.026f, 0.018f, 0.020f };
        private static readonly float[] HindSpotX = new float[] { 0.52f, 0.36f, 0.66f, 0.58f, 0.40f, 0.28f, 0.22f };
        private static readonly float[] HindSpotY = new float[] { 0.30f, 0.34f, 0.34f, 0.46f, 0.50f, 0.46f, 0.22f };
        private static readonly float[] HindSpotR = new float[] { 0.062f, 0.040f, 0.032f, 0.030f, 0.026f, 0.020f, 0.018f };

        public ButterflyEffect()
        {
            // Right forewing: root near the thorax, tip up and out, trailing edge back to root.
            _foreWing = new GraphicsPath();
            _foreWing.StartFigure();
            _foreWing.AddBezier(0.03f, -0.05f, 0.20f, -0.34f, 0.52f, -0.64f, 0.94f, -0.80f);
            _foreWing.AddBezier(0.94f, -0.80f, 1.06f, -0.82f, 1.08f, -0.62f, 0.96f, -0.46f);
            _foreWing.AddBezier(0.96f, -0.46f, 0.82f, -0.24f, 0.64f, -0.08f, 0.42f, 0.02f);
            _foreWing.AddBezier(0.42f, 0.02f, 0.28f, 0.07f, 0.12f, 0.06f, 0.03f, -0.05f);
            _foreWing.CloseFigure();

            // Inset luminous panel inside the forewing.
            _foreInner = new GraphicsPath();
            _foreInner.StartFigure();
            _foreInner.AddBezier(0.12f, -0.08f, 0.26f, -0.32f, 0.54f, -0.58f, 0.86f, -0.70f);
            _foreInner.AddBezier(0.86f, -0.70f, 0.94f, -0.70f, 0.94f, -0.58f, 0.86f, -0.48f);
            _foreInner.AddBezier(0.86f, -0.48f, 0.70f, -0.26f, 0.48f, -0.08f, 0.24f, -0.02f);
            _foreInner.AddBezier(0.24f, -0.02f, 0.18f, -0.02f, 0.14f, -0.04f, 0.12f, -0.08f);
            _foreInner.CloseFigure();

            _foreVeins = new GraphicsPath();
            AddVein(_foreVeins, 0.08f, -0.06f, 0.30f, -0.36f, 0.62f, -0.66f, 0.93f, -0.79f);
            AddVein(_foreVeins, 0.11f, -0.05f, 0.36f, -0.28f, 0.68f, -0.52f, 0.92f, -0.58f);
            AddVein(_foreVeins, 0.10f, -0.03f, 0.32f, -0.16f, 0.60f, -0.32f, 0.85f, -0.40f);
            AddVein(_foreVeins, 0.08f, -0.02f, 0.28f, -0.08f, 0.52f, -0.16f, 0.69f, -0.20f);
            AddVein(_foreVeins, 0.07f, 0.00f, 0.22f, -0.01f, 0.38f, -0.02f, 0.51f, -0.01f);

            // Right hindwing: shorter, rounder, with a scalloped lower edge.
            _hindWing = new GraphicsPath();
            _hindWing.StartFigure();
            _hindWing.AddBezier(0.03f, 0.00f, 0.22f, -0.03f, 0.48f, 0.02f, 0.68f, 0.14f);
            _hindWing.AddBezier(0.68f, 0.14f, 0.82f, 0.22f, 0.84f, 0.38f, 0.72f, 0.50f);
            _hindWing.AddBezier(0.72f, 0.50f, 0.62f, 0.60f, 0.46f, 0.64f, 0.32f, 0.58f);
            _hindWing.AddBezier(0.32f, 0.58f, 0.17f, 0.52f, 0.08f, 0.34f, 0.03f, 0.00f);
            _hindWing.CloseFigure();

            _hindInner = new GraphicsPath();
            _hindInner.StartFigure();
            _hindInner.AddBezier(0.12f, 0.08f, 0.28f, 0.05f, 0.48f, 0.10f, 0.62f, 0.21f);
            _hindInner.AddBezier(0.62f, 0.21f, 0.72f, 0.28f, 0.72f, 0.38f, 0.62f, 0.46f);
            _hindInner.AddBezier(0.62f, 0.46f, 0.52f, 0.52f, 0.40f, 0.54f, 0.30f, 0.49f);
            _hindInner.AddBezier(0.30f, 0.49f, 0.20f, 0.44f, 0.14f, 0.30f, 0.12f, 0.08f);
            _hindInner.CloseFigure();

            _hindVeins = new GraphicsPath();
            AddVein(_hindVeins, 0.10f, 0.05f, 0.30f, 0.06f, 0.58f, 0.14f, 0.81f, 0.30f);
            AddVein(_hindVeins, 0.10f, 0.06f, 0.30f, 0.14f, 0.55f, 0.32f, 0.73f, 0.48f);
            AddVein(_hindVeins, 0.09f, 0.07f, 0.26f, 0.20f, 0.42f, 0.40f, 0.55f, 0.58f);
            AddVein(_hindVeins, 0.08f, 0.07f, 0.16f, 0.20f, 0.24f, 0.38f, 0.31f, 0.55f);

            // Tapered abdomen along the body axis (symmetric about x = 0).
            _abdomen = new GraphicsPath();
            _abdomen.StartFigure();
            _abdomen.AddBezier(0f, -0.045f, 0.042f, 0.00f, 0.040f, 0.14f, 0f, 0.36f);
            _abdomen.AddBezier(0f, 0.36f, -0.040f, 0.14f, -0.042f, 0.00f, 0f, -0.045f);
            _abdomen.CloseFigure();

            // A mirrored pair of antennae with little clubs.
            _antennae = new GraphicsPath();
            _antennae.StartFigure();
            _antennae.AddBezier(0.012f, -0.235f, 0.045f, -0.35f, 0.11f, -0.43f, 0.205f, -0.455f);
            _antennae.StartFigure();
            _antennae.AddBezier(-0.012f, -0.235f, -0.045f, -0.35f, -0.11f, -0.43f, -0.205f, -0.455f);

            _fill = new SolidBrush(Color.Black);
            _dot = new SolidBrush(Color.Black);
            _outline = new Pen(Color.Black, 1f);
            _outline.LineJoin = LineJoin.Round;
            _outline.StartCap = LineCap.Round;
            _outline.EndCap = LineCap.Round;
        }

        public override string Id { get { return "example-butterfly"; } }
        public override string DisplayName { get { return "镜影蝶舞"; } }
        public override bool Animated { get { return true; } }

        private static void AddVein(GraphicsPath gp, float x1, float y1, float cx1, float cy1, float cx2, float cy2, float x2, float y2)
        {
            gp.StartFigure();
            gp.AddBezier(x1, y1, cx1, cy1, cx2, cy2, x2, y2);
        }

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
            float R = min * 0.42f;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.Default;

            // Opaque plum-to-midnight dusk with a horizontal horizon band on the symmetry axis.
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(x, y, w, h + 1f), Color.FromArgb(255, 28, 14, 50), Color.FromArgb(255, 7, 15, 36), 76f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.30f, 0.58f, 0.82f, 1f };
                blend.Colors = new Color[]
                {
                    Color.FromArgb(255, 24, 11, 44), Color.FromArgb(255, 40, 18, 62),
                    Color.FromArgb(255, 52, 22, 60), Color.FromArgb(255, 18, 26, 54),
                    Color.FromArgb(255, 7, 15, 36)
                };
                bg.InterpolationColors = blend;
                g.FillRectangle(bg, x, y, w, h + 1f);
            }

            // Symmetric atmospheric glows stacked on the vertical axis.
            DrawGlow(g, cx, cy - h * 0.16f, min * 0.66f, min * 0.44f, Color.FromArgb(64, 120, 46, 128));
            DrawGlow(g, cx, cy + h * 0.24f, min * 0.68f, min * 0.42f, Color.FromArgb(54, 26, 96, 130));
            DrawGlow(g, cx, cy, R * 1.34f, R * 1.10f, Color.FromArgb(46, 200, 110, 150));
            DrawGlow(g, cx, cy - R * 0.16f, R * 0.72f, R * 0.72f, Color.FromArgb(34, 255, 206, 170));

            // Faint mirror-symmetric halo arcs behind where the wings will flutter.
            using (Pen arc = new Pen(Color.FromArgb(30, 255, 214, 170), 1.2f * dpi))
            {
                arc.DashStyle = DashStyle.Dot;
                g.DrawEllipse(arc, cx - R * 1.10f, cy - R * 0.96f, R * 2.20f, R * 1.92f);
            }
            using (Pen arc = new Pen(Color.FromArgb(20, 190, 230, 240), 1.0f * dpi))
            {
                g.DrawEllipse(arc, cx - R * 1.26f, cy - R * 1.10f, R * 2.52f, R * 2.20f);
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
                for (int i = 0; i < 22; i++)
                {
                    // Each mote is placed once on the right and once on the left of the axis.
                    float dx = (0.08f + 1.12f * Hash01(i, 61)) * R;
                    float dy = (-0.96f + 1.95f * Hash01(i, 62)) * R;
                    float size = (0.55f + 1.5f * Hash01(i, 63) * Hash01(i, 63)) * dpi;
                    int alpha = 40 + (int)(112f * Hash01(i, 64));
                    Color c = DustPalette[(int)(Hash01(i, 65) * DustPalette.Length) % DustPalette.Length];
                    dust.Color = Color.FromArgb(Math.Min(255, alpha), c.R, c.G, c.B);
                    g.FillEllipse(dust, cx + dx - size, cy + dy - size, size * 2f, size * 2f);
                    g.FillEllipse(dust, cx - dx - size, cy + dy - size, size * 2f, size * 2f);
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
            float R = min * 0.42f;
            float t = (float)(seconds % 3600.0);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _outline.DashStyle = DashStyle.Solid;

            // Gentle drift; the whole insect moves as one so its axis stays the mirror line.
            float bx = cx + R * 0.022f * (float)Math.Sin(t * 0.31f);
            float by = cy + R * 0.040f * (float)Math.Sin(t * 0.57f);
            // Wing flap: horizontal fold 0.58 .. 1.0 of full span.
            float flap = 0.58f + 0.42f * (0.5f + 0.5f * (float)Math.Cos(t * 1.45f));
            float pulse = 0.5f + 0.5f * (float)Math.Sin(t * 1.2f);

            // Symmetric twinkling motes around the flight path.
            for (int i = 0; i < 10; i++)
            {
                float dx = (0.52f + 0.88f * Hash01(i, 71)) * R;
                float dy = (-0.86f + 1.74f * Hash01(i, 72) + 0.035f * (float)Math.Sin(t * 0.5f + Hash01(i, 73) * 6.2831853f)) * R;
                float tw = 0.5f + 0.5f * (float)Math.Sin(t * (0.65f + 1.05f * Hash01(i, 74)) + Hash01(i, 75) * 6.2831853f);
                float size = (0.9f + 1.5f * Hash01(i, 76)) * dpi * (0.8f + 0.35f * tw);
                Color c = DustPalette[i % DustPalette.Length];
                _dot.Color = Color.FromArgb((int)(22f + 36f * tw), c.R, c.G, c.B);
                float glow = size * 2.6f;
                g.FillEllipse(_dot, bx + dx - glow, by + dy - glow, glow * 2f, glow * 2f);
                g.FillEllipse(_dot, bx - dx - glow, by + dy - glow, glow * 2f, glow * 2f);
                _dot.Color = Color.FromArgb((int)(70f + 160f * tw), c.R, c.G, c.B);
                g.FillEllipse(_dot, bx + dx - size, by + dy - size, size * 2f, size * 2f);
                g.FillEllipse(_dot, bx - dx - size, by + dy - size, size * 2f, size * 2f);
                if (i < 4 && tw > 0.5f)
                {
                    _outline.Color = Color.FromArgb((int)(80f * tw), c.R, c.G, c.B);
                    _outline.Width = 0.9f * dpi;
                    float arm = size * 3.1f;
                    g.DrawLine(_outline, bx + dx - arm, by + dy, bx + dx + arm, by + dy);
                    g.DrawLine(_outline, bx + dx, by + dy - arm, bx + dx, by + dy + arm);
                    g.DrawLine(_outline, bx - dx - arm, by + dy, bx - dx + arm, by + dy);
                    g.DrawLine(_outline, bx - dx, by + dy - arm, bx - dx, by + dy + arm);
                }
            }

            GraphicsState root = g.Save();
            try
            {
                g.TranslateTransform(bx, by);
                g.ScaleTransform(R, R);

                // Soft aura behind the wings.
                _dot.Color = Color.FromArgb((int)(16f + 10f * pulse), 255, 214, 160);
                g.FillEllipse(_dot, -0.86f, -0.70f, 1.72f, 1.40f);
                _dot.Color = Color.FromArgb((int)(12f + 8f * pulse), 190, 230, 240);
                g.FillEllipse(_dot, -0.52f, -0.43f, 1.04f, 0.86f);

                // Right wing set, then the exact mirror image as the left wing set.
                GraphicsState wings = g.Save();
                try
                {
                    g.ScaleTransform(flap, 1f);
                    DrawWingSide(g, R, dpi, t, pulse);
                    g.ScaleTransform(-1f, 1f);
                    DrawWingSide(g, R, dpi, t, pulse);
                }
                finally { g.Restore(wings); }

                DrawBody(g, R, dpi, t, pulse);
            }
            finally { g.Restore(root); }
        }

        private void DrawWingSide(Graphics g, float R, float dpi, float t, float pulse)
        {
            // Hindwing first, forewing overlapping it from above.
            float shimmer = (float)Math.Sin(t * 0.9f);
            _fill.Color = Color.FromArgb((int)(196f + 14f * shimmer), 24, 104, 138);
            g.FillPath(_fill, _hindWing);
            _fill.Color = Color.FromArgb(96, 118, 116, 224);
            g.FillPath(_fill, _hindInner);

            _dot.Color = Color.FromArgb((int)(22f + 16f * pulse), 255, 206, 150);
            g.FillEllipse(_dot, 0.52f, 0.22f, 0.44f, 0.44f);

            _outline.Color = Color.FromArgb(96, 255, 236, 204);
            _outline.Width = 0.9f * dpi / R;
            _outline.DashStyle = DashStyle.Solid;
            g.DrawPath(_outline, _hindVeins);
            DrawSpots(g, HindSpotX, HindSpotY, HindSpotR, t, pulse, 2);
            _outline.Color = Color.FromArgb(212, 255, 216, 164);
            _outline.Width = 1.8f * dpi / R;
            g.DrawPath(_outline, _hindWing);

            // Forewing.
            _fill.Color = Color.FromArgb((int)(190f + 14f * shimmer), 78, 58, 156);
            g.FillPath(_fill, _foreWing);
            _fill.Color = Color.FromArgb(108, 74, 176, 206);
            g.FillPath(_fill, _foreInner);

            // Glowing wingtip.
            _dot.Color = Color.FromArgb((int)(22f + 20f * pulse), 255, 216, 160);
            g.FillEllipse(_dot, 0.80f, -0.82f, 0.36f, 0.36f);

            _outline.Color = Color.FromArgb(92, 255, 238, 208);
            _outline.Width = 0.95f * dpi / R;
            _outline.DashStyle = DashStyle.Solid;
            g.DrawPath(_outline, _foreVeins);
            DrawSpots(g, ForeSpotX, ForeSpotY, ForeSpotR, t, pulse, 0);
            _outline.Color = Color.FromArgb(222, 255, 218, 168);
            _outline.Width = 2.0f * dpi / R;
            g.DrawPath(_outline, _foreWing);
        }

        private void DrawSpots(Graphics g, float[] xs, float[] ys, float[] rs, float t, float pulse, int offset)
        {
            for (int i = 0; i < xs.Length; i++)
            {
                float px = xs[i], py = ys[i], r = rs[i];
                Color c = SpotPalette[(i + offset) % SpotPalette.Length];
                float tw = 0.80f + 0.20f * (float)Math.Sin(t * 1.35f + i * 0.9f + offset * 1.3f);
                _dot.Color = Color.FromArgb((int)(34f * tw), c.R, c.G, c.B);
                float gr = r * 2.5f;
                g.FillEllipse(_dot, px - gr, py - gr, gr * 2f, gr * 2f);
                _dot.Color = Color.FromArgb(Math.Min(255, 132 + (int)(52f * tw)), c.R, c.G, c.B);
                g.FillEllipse(_dot, px - r, py - r, r * 2f, r * 2f);
                _dot.Color = Color.FromArgb(198 + (int)(36f * pulse), 255, 250, 236);
                float ir = r * 0.42f;
                g.FillEllipse(_dot, px - ir, py - ir, ir * 2f, ir * 2f);
            }
        }

        private void DrawBody(Graphics g, float R, float dpi, float t, float pulse)
        {
            // Antennae with club tips.
            _outline.Color = Color.FromArgb(196, 255, 222, 172);
            _outline.Width = 1.3f * dpi / R;
            _outline.DashStyle = DashStyle.Solid;
            g.DrawPath(_outline, _antennae);
            _dot.Color = Color.FromArgb(232, 255, 236, 190);
            g.FillEllipse(_dot, 0.190f, -0.470f, 0.032f, 0.032f);
            g.FillEllipse(_dot, -0.222f, -0.470f, 0.032f, 0.032f);

            // Soft rim glow behind the body.
            _dot.Color = Color.FromArgb((int)(18f + 12f * pulse), 255, 214, 160);
            g.FillEllipse(_dot, -0.085f, -0.28f, 0.17f, 0.68f);

            // Abdomen.
            _fill.Color = Color.FromArgb(242, 54, 32, 84);
            g.FillPath(_fill, _abdomen);
            _outline.Color = Color.FromArgb(142, 236, 200, 154);
            _outline.Width = 1.15f * dpi / R;
            g.DrawPath(_outline, _abdomen);

            // Segment arcs across the abdomen.
            _outline.Color = Color.FromArgb(74, 255, 226, 190);
            _outline.Width = 0.8f * dpi / R;
            g.DrawArc(_outline, -0.039f, 0.045f, 0.078f, 0.050f, 10f, 160f);
            g.DrawArc(_outline, -0.034f, 0.115f, 0.068f, 0.050f, 10f, 160f);
            g.DrawArc(_outline, -0.027f, 0.185f, 0.054f, 0.050f, 10f, 160f);
            g.DrawArc(_outline, -0.018f, 0.252f, 0.036f, 0.045f, 10f, 160f);

            // Thorax and head.
            _fill.Color = Color.FromArgb(246, 60, 36, 92);
            g.FillEllipse(_fill, -0.052f, -0.195f, 0.104f, 0.225f);
            _fill.Color = Color.FromArgb(246, 64, 40, 98);
            g.FillEllipse(_fill, -0.041f, -0.262f, 0.082f, 0.098f);
            _outline.Color = Color.FromArgb(156, 238, 202, 156);
            _outline.Width = 1.1f * dpi / R;
            g.DrawEllipse(_outline, -0.052f, -0.195f, 0.104f, 0.225f);
            g.DrawEllipse(_outline, -0.041f, -0.262f, 0.082f, 0.098f);

            // Tiny paired eyes catch the light.
            _dot.Color = Color.FromArgb((int)(196f + 40f * pulse), 255, 232, 176);
            g.FillEllipse(_dot, 0.019f, -0.232f, 0.016f, 0.016f);
            g.FillEllipse(_dot, -0.035f, -0.232f, 0.016f, 0.016f);
            // A pale glint on the thorax.
            _dot.Color = Color.FromArgb(120, 255, 232, 200);
            g.FillEllipse(_dot, -0.008f, -0.168f, 0.016f, 0.052f);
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
