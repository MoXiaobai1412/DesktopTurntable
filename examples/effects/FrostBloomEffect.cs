using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// An arctic night with slowly turning ice crystals and a shimmering
    /// aurora. All geometry is computed per frame; only a few GDI objects are
    /// cached, so the effect uses negligible memory even on very large screens.
    /// </summary>
    public sealed class FrostBloomEffect : BackdropEffect
    {
        public override string Id { get { return "example-frost-bloom"; } }
        public override string DisplayName { get { return "霜花微光"; } }
        public override bool Animated { get { return true; } }

        private SolidBrush _brush;
        private Pen _pen;

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            using (LinearGradientBrush sky = new LinearGradientBrush(
                new RectangleF(x, y, w, h), Color.FromArgb(4, 14, 34), Color.FromArgb(45, 102, 133), 90f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.36f, 0.68f, 0.86f, 1f };
                blend.Colors = new Color[] {
                    Color.FromArgb(4, 13, 32), Color.FromArgb(10, 32, 62),
                    Color.FromArgb(24, 74, 105), Color.FromArgb(88, 151, 168),
                    Color.FromArgb(192, 222, 227) };
                sky.InterpolationColors = blend;
                g.FillRectangle(sky, bounds);
            }
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float min = Math.Min(w, h);
            // Wide, soft aurora curtains: just a few flat translucent shapes.
            using (SolidBrush aurora = new SolidBrush(Color.FromArgb(19, 78, 235, 188)))
            using (GraphicsPath band = new GraphicsPath())
            {
                float ay = y + h * 0.28f;
                PointF[] ridge = new PointF[] {
                    new PointF(x, ay), new PointF(x + w * 0.19f, ay - h * 0.10f),
                    new PointF(x + w * 0.38f, ay + h * 0.015f), new PointF(x + w * 0.57f, ay - h * 0.13f),
                    new PointF(x + w * 0.77f, ay - h * 0.035f), new PointF(x + w, ay - h * 0.12f) };
                band.AddCurve(ridge, 0.55f);
                band.AddLine(x + w, ay + h * 0.075f, x + w, ay + h * 0.16f);
                PointF[] lower = new PointF[] {
                    new PointF(x + w, ay + h * 0.14f), new PointF(x + w * 0.72f, ay + h * 0.062f),
                    new PointF(x + w * 0.45f, ay + h * 0.13f), new PointF(x + w * 0.18f, ay + h * 0.025f),
                    new PointF(x, ay + h * 0.09f) };
                band.AddCurve(lower, 0.5f);
                band.CloseFigure();
                g.FillPath(aurora, band);
                aurora.Color = Color.FromArgb(14, 76, 184, 240);
                using (GraphicsPath band2 = new GraphicsPath())
                {
                    band2.AddBezier(x - w * 0.05f, ay + h * 0.085f, x + w * 0.25f, ay + h * 0.01f,
                        x + w * 0.58f, ay + h * 0.16f, x + w * 1.05f, ay + h * 0.085f);
                    band2.AddLine(x + w * 1.05f, ay + h * 0.19f, x + w * 1.05f, ay + h * 0.24f);
                    band2.AddBezier(x + w * 1.05f, ay + h * 0.24f, x + w * 0.58f, ay + h * 0.29f,
                        x + w * 0.25f, ay + h * 0.16f, x - w * 0.05f, ay + h * 0.21f);
                    band2.CloseFigure();
                    g.FillPath(aurora, band2);
                }
            }
            // Stars, scattered with a deterministic hash.
            using (SolidBrush star = new SolidBrush(Color.FromArgb(160, 222, 245, 255)))
            {
                for (int i = 0; i < 100; i++)
                {
                    float sx = x + w * Hash(i * 5 + 1);
                    float sy = y + h * Hash(i * 5 + 2) * 0.72f;
                    float sr = (0.5f + Hash(i * 5 + 3) * 1.3f) * dpi;
                    int alpha = 45 + (int)(Hash(i * 5 + 4) * 160f);
                    star.Color = Color.FromArgb(alpha, (i % 4 == 0) ? 190 : 226, 238, 255);
                    g.FillEllipse(star, sx - sr, sy - sr, sr * 2f, sr * 2.2f);
                }
            }
            // Distant frozen mountains.
            using (GraphicsPath mount = new GraphicsPath())
            using (LinearGradientBrush rock = new LinearGradientBrush(
                new RectangleF(x, y + h * 0.60f, w, h * 0.40f),
                Color.FromArgb(178, 49, 85, 111), Color.FromArgb(238, 188, 218, 225), 90f))
            {
                PointF[] peaks = new PointF[] {
                    new PointF(x - w * 0.01f, y + h * 0.78f), new PointF(x + w * 0.09f, y + h * 0.66f),
                    new PointF(x + w * 0.17f, y + h * 0.70f), new PointF(x + w * 0.28f, y + h * 0.56f),
                    new PointF(x + w * 0.38f, y + h * 0.69f), new PointF(x + w * 0.53f, y + h * 0.625f),
                    new PointF(x + w * 0.68f, y + h * 0.72f), new PointF(x + w * 0.82f, y + h * 0.585f),
                    new PointF(x + w * 0.93f, y + h * 0.69f), new PointF(x + w * 1.01f, y + h * 0.65f) };
                mount.StartFigure(); mount.AddLines(peaks);
                mount.AddLine(x + w * 1.01f, y + h * 0.65f, x + w * 1.01f, y + h * 0.82f);
                mount.AddLine(x + w * 1.01f, y + h * 0.82f, x - w * 0.01f, y + h * 0.82f);
                mount.CloseFigure();
                g.FillPath(rock, mount);
            }
            // Snowfield.
            using (LinearGradientBrush snow = new LinearGradientBrush(
                new RectangleF(x, y + h * 0.755f, w, h * 0.26f),
                Color.FromArgb(186, 204, 230, 233), Color.FromArgb(239, 239, 248, 248), 90f))
            {
                g.FillRectangle(snow, x, y + h * 0.755f, w, h * 0.245f + 1f);
            }
            using (Pen drift = new Pen(Color.FromArgb(100, 255, 255, 255), Math.Max(1f, 1.4f * dpi)))
            {
                drift.StartCap = drift.EndCap = LineCap.Round;
                g.DrawBezier(drift, x - w * 0.03f, y + h * 0.84f, x + w * 0.22f, y + h * 0.795f,
                    x + w * 0.47f, y + h * 0.90f, x + w * 0.72f, y + h * 0.835f);
                g.DrawBezier(drift, x + w * 0.56f, y + h * 0.895f, x + w * 0.73f, y + h * 0.862f,
                    x + w * 0.90f, y + h * 0.90f, x + w * 1.03f, y + h * 0.86f);
            }
            // Crystal ferns growing into the frame from the corners; drawn
            // once in the static layer, costing nothing per animation frame.
            using (Pen frost = new Pen(Color.FromArgb(116, 233, 251, 255), Math.Max(1.1f, 1.5f * dpi)))
            {
                frost.StartCap = frost.EndCap = LineCap.Round;
                DrawFern(g, frost, x + w * 0.015f, y + h * 0.06f, x + w * 0.195f, y + h * 0.245f, 190, 0);
                DrawFern(g, frost, x + w * 0.985f, y + h * 0.07f, x + w * 0.805f, y + h * 0.22f, 290, 33);
                DrawFern(g, frost, x + w * 0.03f, y + h * 0.965f, x + w * 0.205f, y + h * 0.80f, 190, 61);
                DrawFern(g, frost, x + w * 0.985f, y + h * 0.955f, x + w * 0.81f, y + h * 0.81f, 290, 93);
            }
        }

        private static void DrawFern(Graphics g, Pen pen, float x0, float y0, float x1, float y1, int steps, int seed)
        {
            float dx = x1 - x0, dy = y1 - y0;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length < 1f) return;
            g.DrawLine(pen, x0, y0, x1, y1);
            float nx = -dy / length, ny = dx / length;
            for (int i = 1; i <= steps; i++)
            {
                float p = i / (float)steps;
                float taper = 1f - p;
                float cx = x0 + dx * p, cy = y0 + dy * p;
                float side = (i & 1) == 0 ? 1f : -1f;
                float len = length * (0.06f + 0.23f * taper) * (0.83f + 0.17f * Hash(seed + i));
                for (int k = -1; k <= 1; k += 2)
                {
                    float bx = cx + dx * 0.045f + nx * side * len * 0.82f * k;
                    float by = cy + dy * 0.045f + ny * side * len * 0.82f * k;
                    pen.Color = Color.FromArgb((int)(40 + 62 * taper), 228, 249, 255);
                    pen.Width = Math.Max(0.8f, (0.60f + 0.85f * taper));
                    g.DrawLine(pen, cx, cy, bx, by);
                    // Tiny side needles make the fractal read as frost rather
                    // than plain twigs.
                    float bx2 = cx + (bx - cx) * 0.66f + dx * 0.055f;
                    float by2 = cy + (by - cy) * 0.66f + dy * 0.055f;
                    float ox = nx * side * len * 0.18f;
                    float oy = ny * side * len * 0.18f;
                    g.DrawLine(pen, bx2 - ox, by2 - oy, bx2 + dx * 0.04f, by2 + dy * 0.04f);
                }
            }
        }

        private void EnsureResources()
        {
            if (_brush != null) return;
            _brush = new SolidBrush(Color.FromArgb(140, 225, 251, 255));
            _pen = new Pen(Color.FromArgb(100, 222, 247, 255), 1.2f);
            _pen.StartCap = LineCap.Round;
            _pen.EndCap = LineCap.Round;
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            EnsureResources();
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            float t = (float)seconds;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Low drifting snow dust.
            for (int i = 0; i < 48; i++)
            {
                float sx = x + w * (((Hash(i * 4 + 71) + t * (0.002f + 0.005f * Hash(i + 4))) % 1f));
                float sy = y + h * (((Hash(i * 4 + 72) + t * (0.006f + 0.009f * Hash(i + 7))) % 1f));
                float sr = (0.8f + Hash(i * 4 + 73) * 2.2f) * dpi;
                _brush.Color = Color.FromArgb(32 + (int)(Hash(i * 4 + 74) * 100f), 230, 249, 255);
                g.FillEllipse(_brush, sx - sr, sy - sr, sr * 2f, sr * 2f);
            }

            // Aurora ribbons sliding subtly across the static sky.
            using (Pen auroraPen = new Pen(Color.FromArgb(24, 130, 255, 230), Math.Max(2f, 18f * dpi)))
            {
                auroraPen.StartCap = auroraPen.EndCap = LineCap.Round;
                float wave = (float)Math.Sin(t * 0.22f) * h * 0.035f;
                g.DrawBezier(auroraPen, x - w * 0.02f, y + h * 0.30f + wave,
                    x + w * 0.23f, y + h * 0.19f - wave, x + w * 0.43f, y + h * 0.42f + wave,
                    x + w * 0.65f, y + h * 0.265f - wave);
                auroraPen.Color = Color.FromArgb(18, 132, 201, 255);
                g.DrawBezier(auroraPen, x + w * 0.36f, y + h * 0.30f + wave,
                    x + w * 0.53f, y + h * 0.235f - wave, x + w * 0.79f, y + h * 0.345f + wave,
                    x + w * 1.03f, y + h * 0.24f - wave);
            }

            // Large rotating six-armed frost blossoms, back to front.
            for (int i = 0; i < 5; i++)
            {
                float bx = x + w * (i == 0 ? 0.19f : i == 1 ? 0.80f : i == 2 ? 0.64f : i == 3 ? 0.33f : 0.51f);
                float by = y + h * (i == 0 ? 0.30f : i == 1 ? 0.25f : i == 2 ? 0.12f : i == 3 ? 0.15f : 0.60f);
                float radius = Math.Min(w, h) * (i == 4 ? 0.075f : 0.10f + 0.035f * Hash(i + 13));
                float angle = t * ((i % 2 == 0 ? 0.035f : -0.028f) + 0.008f * i) + i * 0.9f;
                if (i == 4) by += (float)Math.Sin(t * 0.17f) * h * 0.016f;
                DrawCrystal(g, bx, by, radius * dpi, angle, i);
            }

            // Flash of a distant star; cheap two-circle twinkle.
            for (int i = 0; i < 7; i++)
            {
                float tw = (float)Math.Sin(t * (0.7f + 0.13f * i) + i * 1.9f);
                if (tw < 0.45f) continue;
                float sx = x + w * Hash(i * 9 + 310), sy = y + h * Hash(i * 9 + 311) * 0.55f;
                float sr = (1.5f + 2.6f * tw) * dpi;
                _brush.Color = Color.FromArgb((int)(30 + 90 * tw), 213, 244, 255);
                g.FillEllipse(_brush, sx - sr * 2.7f, sy - sr * 2.7f, sr * 5.4f, sr * 5.4f);
                _brush.Color = Color.FromArgb((int)(160 + 85 * tw), 246, 253, 255);
                g.FillEllipse(_brush, sx - sr * 0.6f, sy - sr * 0.6f, sr * 1.2f, sr * 1.2f);
            }
        }

        private void DrawCrystal(Graphics g, float cx, float cy, float radius, float angle, int index)
        {
            float sinA = (float)Math.Sin(angle), cosA = (float)Math.Cos(angle);
            float breathe = 1f + 0.035f * (float)Math.Sin(angle * 26f + index);
            float arm = radius * breathe;
            _pen.Color = Color.FromArgb(index == 4 ? 84 : 70, 210, 245, 255);
            _pen.Width = Math.Max(1.0f, radius * 0.036f);
            // Six main stems.
            for (int k = 0; k < 6; k++)
            {
                double a = k * Math.PI / 3.0;
                float dx = (float)(Math.Cos(a) * cosA - Math.Sin(a) * sinA);
                float dy = (float)(Math.Sin(a) * cosA + Math.Cos(a) * sinA);
                float ex = cx + dx * arm, ey = cy + dy * arm;
                g.DrawLine(_pen, cx, cy, ex, ey);
                // Side needles at 35% and 64% along every stem.
                float[] at = new float[] { 0.32f, 0.52f, 0.72f };
                for (int j = 0; j < at.Length; j++)
                {
                    float r = arm * at[j];
                    float bx = cx + dx * r, by = cy + dy * r;
                    float sl = arm * (0.30f - 0.07f * j);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        double ba = a + side * 0.96;
                        float fx = bx + (float)(Math.Cos(ba) * cosA - Math.Sin(ba) * sinA) * sl;
                        float fy = by + (float)(Math.Sin(ba) * cosA + Math.Cos(ba) * sinA) * sl;
                        g.DrawLine(_pen, bx, by, fx, fy);
                    }
                }
                // Diamond glint at the tip.
                _brush.Color = Color.FromArgb(index == 4 ? 52 : 44, 235, 251, 255);
                float ds = radius * 0.065f;
                g.FillEllipse(_brush, ex - ds, ey - ds, ds * 2f, ds * 2f);
            }
            // Center hexagon and luminous heart.
            _pen.Width = Math.Max(1.2f, radius * 0.045f);
            PointF[] hex = new PointF[6];
            for (int k = 0; k < 6; k++)
            {
                double a = k * Math.PI / 3.0 + angle;
                hex[k] = new PointF(cx + (float)Math.Cos(a) * radius * 0.115f, cy + (float)Math.Sin(a) * radius * 0.115f);
            }
            g.DrawPolygon(_pen, hex);
            _brush.Color = Color.FromArgb(95, 218, 251, 255);
            g.FillEllipse(_brush, cx - radius * 0.085f, cy - radius * 0.085f, radius * 0.17f, radius * 0.17f);
            _brush.Color = Color.FromArgb(25, 191, 239, 255);
            g.FillEllipse(_brush, cx - radius * 0.26f, cy - radius * 0.26f, radius * 0.52f, radius * 0.52f);
        }

        private static float Hash(int n)
        {
            unchecked
            {
                uint v = (uint)n * 2654435761u + 1013904223u;
                v ^= v >> 15; v *= 2246822519u; v ^= v >> 13;
                return (v & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
