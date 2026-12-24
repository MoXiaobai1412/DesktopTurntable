using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: layered translucent sine waves and glimmering tide lines.
    /// </summary>
    public sealed class OceanTidesEffect : BackdropEffect
    {
        public override string Id { get { return "example-tides"; } }
        public override string DisplayName { get { return "深海潮汐"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
                Color.FromArgb(255, 5, 21, 36), Color.FromArgb(255, 2, 8, 17), 90f))
            {
                g.FillRectangle(bg, bounds);
            }
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            DrawGlow(g, w * 0.74f, h * 0.20f, min * 0.30f, Color.FromArgb(46, 44, 154, 190));
            DrawGlow(g, w * 0.72f, h * 0.20f, min * 0.085f, Color.FromArgb(82, 120, 226, 228));
            DrawGlow(g, w * 0.30f, h * 0.82f, min * 0.38f, Color.FromArgb(34, 15, 110, 139));
            // A quiet moon: a warm pale disc partly diffused by the night haze.
            float moon = min * 0.056f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(86, 207, 236, 244)))
            {
                g.FillEllipse(b, w * 0.72f - moon, h * 0.20f - moon, moon * 2f, moon * 2f);
            }
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float t = (float)seconds;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Light scattered across the water beneath the moon.
            for (int i = 0; i < 18; i++)
            {
                float p = i / 17f;
                float y = h * (0.25f + p * 0.60f);
                float x = w * 0.72f + (float)Math.Sin(t * (0.5f + p) + i * 1.9f) * w * (0.012f + p * 0.038f);
                float len = w * (0.012f + 0.040f * p) * (0.60f + 0.40f * (float)Math.Sin(t * 1.7f + i * 0.8f));
                int alpha = (int)((40f - p * 14f) * (0.6f + 0.4f * (float)Math.Sin(t * 1.1f + i * 1.3f)));
                using (Pen glint = new Pen(Color.FromArgb(Math.Max(0, alpha), 168, 229, 250), Math.Max(1f, (1f + p * 1.8f) * dpi)))
                {
                    glint.StartCap = LineCap.Round; glint.EndCap = LineCap.Round;
                    g.DrawLine(glint, x - len, y, x + len, y + 0.5f * dpi);
                }
            }
            // Four overlapping wave layers. The far waves are brighter; foreground waves are deep and translucent.
            for (int layer = 3; layer >= 0; layer--)
            {
                float baseY = h * (0.605f + layer * 0.078f);
                float amp = h * (0.020f + 0.006f * layer);
                float speed = 0.42f + 0.13f * layer;
                float phase = layer * 1.47f + 0.4f;
                using (GraphicsPath path = new GraphicsPath())
                {
                    PointF[] points = new PointF[66];
                    for (int i = 0; i < 65; i++)
                    {
                        float x = bounds.X + (bounds.Width * i / 64f);
                        float u = i / 64f;
                        float y = baseY
                            + (float)Math.Sin(u * 9.2f + t * speed + phase) * amp
                            + (float)Math.Sin(u * 19.0f - t * speed * 0.63f + phase * 1.8f) * amp * 0.36f
                            + (float)Math.Sin(u * 4.1f + t * speed * 0.31f) * amp * 0.25f;
                        points[i] = new PointF(x, y);
                    }
                    points[65] = new PointF(bounds.Right, bounds.Bottom + 2f);
                    // The closing point at bottom-left is appended through a second array-free segment.
                    path.AddLines(points);
                    path.AddLine(points[65].X, points[65].Y, bounds.X, bounds.Bottom + 2f);
                    path.CloseFigure();
                    Color deep = layer == 0 ? Color.FromArgb(76, 18, 105, 137)
                        : (layer == 1 ? Color.FromArgb(80, 13, 76, 108)
                        : (layer == 2 ? Color.FromArgb(92, 10, 55, 88) : Color.FromArgb(138, 8, 35, 64)));
                    using (LinearGradientBrush waveBrush = new LinearGradientBrush(
                        new Rectangle(bounds.X, (int)(baseY - amp * 2f), Math.Max(bounds.Width, 1), Math.Max((int)(bounds.Bottom - baseY + amp * 2f), 2)),
                        deep, Color.FromArgb(Math.Min(255, deep.A + 36), 3, 17, 38), LinearGradientMode.Vertical))
                    {
                        g.FillPath(waveBrush, path);
                    }
                    // Luminous crest line.
                    using (Pen crest = new Pen(Color.FromArgb(layer == 0 ? 90 : 46, 117, 219, 241), Math.Max(1f, (1.25f + layer * 0.15f) * dpi)))
                    {
                        crest.StartCap = LineCap.Round; crest.EndCap = LineCap.Round;
                        for (int i = 0; i < 64; i++) g.DrawLine(crest, points[i], points[i + 1]);
                    }
                }
            }
            // A few foam bubbles rise and fade near the foreground.
            for (int i = 0; i < 20; i++)
            {
                float r1 = Hash(i * 5 + 31), r2 = Hash(i * 5 + 32), r3 = Hash(i * 5 + 33);
                float life = ((t * (0.035f + r3 * 0.035f) + r2) % 1f);
                float x = w * (0.08f + 0.84f * r1) + (float)Math.Sin(t * 0.29f + i * 2.3f) * w * 0.012f;
                float y = h * (0.96f - life * 0.28f);
                float radius = (1.3f + 2.5f * r3) * dpi;
                int alpha = (int)((1f - life) * 54f);
                using (Pen bubble = new Pen(Color.FromArgb(Math.Max(0, alpha), 166, 229, 250), Math.Max(1f, dpi)))
                {
                    g.DrawEllipse(bubble, x - radius, y - radius, radius * 2f, radius * 2f);
                }
            }
        }

        private static void DrawGlow(Graphics g, float cx, float cy, float r, Color color)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(cx, cy);
                    brush.CenterColor = color;
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, color.R, color.G, color.B) };
                    g.FillPath(brush, path);
                }
            }
        }

        private static float Hash(int n)
        {
            unchecked
            {
                uint x = (uint)n * 1597334677u + 3812015801u;
                x ^= x >> 15; x *= 2246822519u; x ^= x >> 13;
                return (x & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
