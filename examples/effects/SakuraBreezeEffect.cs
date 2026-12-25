using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Rose-dusk sky with drifting cherry petals and a soft blossom canopy.
    /// Petals are transformed polygons drawn with one reusable brush; there is
    /// no frame buffer or texture at all, so memory stays tiny at any DPI.
    /// </summary>
    public sealed class SakuraBreezeEffect : BackdropEffect
    {
        public override string Id { get { return "example-sakura-breeze"; } }
        public override string DisplayName { get { return "樱色晚风"; } }
        public override bool Animated { get { return true; } }

        private const int PetalCount = 30;
        private const int BokehCount = 12;
        private SolidBrush _petalBrush;
        private SolidBrush _bokehBrush;
        private readonly PointF[] _poly = new PointF[8];

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            using (LinearGradientBrush sky = new LinearGradientBrush(
                new RectangleF(x, y, w, h), Color.FromArgb(30, 24, 60), Color.FromArgb(247, 180, 189), 90f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.34f, 0.62f, 0.82f, 1f };
                blend.Colors = new Color[] {
                    Color.FromArgb(28, 25, 62), Color.FromArgb(77, 49, 104),
                    Color.FromArgb(172, 92, 130), Color.FromArgb(238, 149, 168),
                    Color.FromArgb(255, 213, 190) };
                sky.InterpolationColors = blend;
                g.FillRectangle(sky, bounds);
            }

            // Veiled evening sun and layered rosy mist.
            float sunX = x + w * 0.29f, sunY = y + h * 0.30f;
            float min = Math.Min(w, h);
            using (SolidBrush light = new SolidBrush(Color.FromArgb(16, 255, 228, 207)))
            {
                g.FillEllipse(light, sunX - min * 0.52f, sunY - min * 0.52f, min * 1.04f, min * 1.04f);
                light.Color = Color.FromArgb(24, 255, 223, 203);
                g.FillEllipse(light, sunX - min * 0.26f, sunY - min * 0.26f, min * 0.52f, min * 0.52f);
                light.Color = Color.FromArgb(155, 255, 232, 215);
                g.FillEllipse(light, sunX - min * 0.070f, sunY - min * 0.070f, min * 0.140f, min * 0.140f);
                light.Color = Color.FromArgb(14, 255, 225, 225);
                g.FillEllipse(light, x + w * 0.10f, y + h * 0.54f, w * 0.58f, h * 0.080f);
                g.FillEllipse(light, x + w * 0.46f, y + h * 0.67f, w * 0.62f, h * 0.095f);
            }
            // Distant hills fading into the blossom haze.
            using (SolidBrush hill = new SolidBrush(Color.FromArgb(74, 75, 48, 102)))
            using (GraphicsPath path = new GraphicsPath())
            {
                PointF[] ridge = new PointF[] {
                    new PointF(x - w * 0.02f, y + h * 0.775f), new PointF(x + w * 0.16f, y + h * 0.735f),
                    new PointF(x + w * 0.34f, y + h * 0.762f), new PointF(x + w * 0.52f, y + h * 0.720f),
                    new PointF(x + w * 0.72f, y + h * 0.748f), new PointF(x + w * 0.88f, y + h * 0.720f),
                    new PointF(x + w * 1.02f, y + h * 0.750f) };
                path.AddCurve(ridge, 0.55f);
                path.AddLine(ridge[ridge.Length - 1].X, ridge[ridge.Length - 1].Y, x + w, y + h);
                path.AddLine(x + w, y + h, x, y + h);
                path.CloseFigure();
                using (LinearGradientBrush haze = new LinearGradientBrush(
                    new RectangleF(x, y + h * 0.70f, w, h * 0.32f),
                    Color.FromArgb(90, 79, 51, 108), Color.FromArgb(35, 53, 39, 86), 90f))
                {
                    g.FillPath(haze, path);
                }
            }

            // Blossom branches in the near corners. Rendered once into the
            // static backdrop; the animation only adds drifting petals.
            using (Pen branch = new Pen(Color.FromArgb(142, 48, 30, 60), Math.Max(1.4f, 2.3f * dpi)))
            using (Pen twig = new Pen(Color.FromArgb(128, 67, 39, 75), Math.Max(1.1f, 1.35f * dpi)))
            using (SolidBrush flower = new SolidBrush(Color.FromArgb(110, 255, 207, 220)))
            {
                branch.StartCap = LineCap.Round; branch.EndCap = LineCap.Round;
                twig.StartCap = LineCap.Round; twig.EndCap = LineCap.Round;
                DrawBranch(g, branch, twig, flower, x - w * 0.025f, y + h * 0.09f,
                    x + w * 0.24f, y + h * 0.17f, 4.8f * dpi, 190);
                DrawBranch(g, branch, twig, flower, x + w * 1.02f, y + h * 0.055f,
                    x + w * 0.76f, y + h * 0.185f, 4.2f * dpi, 270);
                DrawBranch(g, branch, twig, flower, x + w * 1.035f, y + h * 0.58f,
                    x + w * 0.86f, y + h * 0.645f, 3.3f * dpi, 130);
            }
            // Warm rim light along the bottom.
            using (LinearGradientBrush rim = new LinearGradientBrush(
                new RectangleF(x, y + h * 0.84f, w, h * 0.16f + 1f),
                Color.FromArgb(0, 255, 219, 203), Color.FromArgb(34, 255, 228, 210), 90f))
            {
                g.FillRectangle(rim, x, y + h * 0.84f, w, h * 0.16f + 1f);
            }
        }

        private static void DrawBranch(Graphics g, Pen branch, Pen twig, SolidBrush flower,
            float x0, float y0, float x1, float y1, float unit, int seedBase)
        {
            float dx = x1 - x0, dy = y1 - y0;
            g.DrawBezier(branch, x0, y0,
                x0 + dx * 0.28f, y0 + dy * 0.15f - unit * 2.1f,
                x0 + dx * 0.70f, y0 + dy * 0.85f + unit * 1.6f, x1, y1);
            for (int i = 1; i <= 6; i++)
            {
                float p = i / 7f;
                float cx = x0 + dx * p;
                float cy = y0 + dy * p + (float)Math.Sin(p * 5f + seedBase * 0.02f) * unit * 0.8f;
                float dir = (i % 2 == 0) ? 1f : -1f;
                float tx = cx + dir * dx * (0.10f + 0.035f * i) + unit * (seedBase % 3 - 1);
                float ty = cy + dy * (0.12f + 0.06f * i) - dir * unit * (0.7f + i * 0.10f);
                g.DrawBezier(twig, cx, cy, cx + unit * 0.5f * dir, cy - unit * 0.4f, tx - unit * 0.2f, ty + unit * 0.4f, tx, ty);
                int n = 3 + (i + seedBase) % 3;
                for (int k = 0; k < n; k++)
                {
                    float a = (float)(seedBase * 0.19f + i * 1.71f + k * 2.03f);
                    float r = unit * (0.55f + 0.35f * Hash(seedBase + i * 13 + k));
                    float fx = tx + (float)Math.Cos(a) * r * 1.1f;
                    float fy = ty + (float)Math.Sin(a) * r * 0.75f;
                    flower.Color = Color.FromArgb(72 + (k * 19 + i * 7) % 80, 255, 196 + (i * 5) % 28, 211 + (k * 6) % 22);
                    g.FillEllipse(flower, fx - r, fy - r * 0.78f, r * 2f, r * 1.56f);
                    flower.Color = Color.FromArgb(95, 255, 231, 235);
                    g.FillEllipse(flower, fx - r * 0.28f, fy - r * 0.24f, r * 0.56f, r * 0.48f);
                }
            }
        }

        private void EnsureResources()
        {
            if (_petalBrush != null) return;
            _petalBrush = new SolidBrush(Color.FromArgb(190, 255, 178, 202));
            _bokehBrush = new SolidBrush(Color.FromArgb(22, 255, 207, 217));
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            EnsureResources();
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            float t = (float)seconds;

            // Large out-of-focus petals floating in front of the scene.
            for (int i = 0; i < BokehCount; i++)
            {
                float speed = 0.006f + Hash(i + 81) * 0.010f;
                float px = x + w * (((Hash(i * 5 + 1) + t * speed) % 1f) * 1.12f - 0.06f);
                float py = y + h * (((Hash(i * 5 + 2) + t * speed * 0.72f) % 1f) * 1.10f - 0.05f)
                    + (float)Math.Sin(t * 0.26f + i) * h * 0.025f;
                float r = (12f + 27f * Hash(i * 5 + 3)) * dpi;
                int a = 12 + (int)(Hash(i * 5 + 4) * 16f + 5f * (float)Math.Sin(t * 0.3f + i));
                _bokehBrush.Color = Color.FromArgb(Math.Max(5, a), 255, 210, 221);
                g.FillEllipse(_bokehBrush, px - r, py - r * 0.74f, r * 2f, r * 1.48f);
            }

            // Crisp drifting petals: 30 rotated soft petal polygons, with
            // staggered depth, fall speed and rotation.
            for (int i = 0; i < PetalCount; i++)
            {
                float r1 = Hash(i * 9 + 100), r2 = Hash(i * 9 + 101), r3 = Hash(i * 9 + 102);
                float speedX = 0.020f + r3 * 0.025f;
                float speedY = 0.016f + r1 * 0.022f;
                float u = (r2 + t * speedX) % 1f;
                float v = (r1 + t * speedY) % 1f;
                float px = x + w * (u * 1.08f - 0.04f) + (float)Math.Sin(t * (0.55f + r3 * 0.65f) + i * 1.4f) * w * 0.028f;
                float py = y + h * (v * 1.10f - 0.05f) + (float)Math.Sin(t * 0.37f + i * 2.1f) * h * 0.015f;
                float depth = 0.55f + 0.90f * r3;
                float size = (4.0f + 4.6f * r2) * depth * dpi;
                float angle = t * (0.45f + r1 * 0.55f) * ((i & 1) == 0 ? 1f : -1f) + i * 1.91f;
                float stretch = 1.55f + 0.35f * (float)Math.Sin(t * 1.2f + i);
                float ca = (float)Math.Cos(angle), sa = (float)Math.Sin(angle);
                for (int k = 0; k < _poly.Length; k++)
                {
                    float ang = k * (float)(Math.PI * 2.0 / _poly.Length);
                    float lx = (float)Math.Cos(ang) * size * stretch;
                    float ly = (float)Math.Sin(ang) * size * 0.62f;
                    _poly[k] = new PointF(px + lx * ca - ly * sa, py + lx * sa + ly * ca);
                }
                int alpha = (int)((52 + 120 * r3) * (0.75f + 0.25f * (float)Math.Sin(t * 1.1f + i)));
                _petalBrush.Color = Color.FromArgb(Math.Max(25, Math.Min(230, alpha)),
                    (i % 3 == 0) ? 255 : 255, (i % 3 == 0) ? 228 : (int)(165 + 42 * r2), (i % 3 == 0) ? 234 : (int)(190 + 36 * r1));
                g.FillPolygon(_petalBrush, _poly);
            }
        }

        private static float Hash(int n)
        {
            unchecked
            {
                uint v = (uint)n * 1103515245u + 12345u;
                v ^= v >> 16; v *= 2246822519u; v ^= v >> 13;
                return (v & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
