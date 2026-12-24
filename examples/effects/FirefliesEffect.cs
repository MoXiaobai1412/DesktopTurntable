using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: 34 warm fireflies drifting through a dark summer night.
    /// </summary>
    public sealed class FirefliesEffect : BackdropEffect
    {
        public override string Id { get { return "example-fireflies"; } }
        public override string DisplayName { get { return "仲夏流萤"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
                Color.FromArgb(255, 7, 25, 28), Color.FromArgb(255, 2, 8, 13), 62f))
            {
                g.FillRectangle(bg, bounds);
            }
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            DrawGlow(g, w * 0.20f, h * 0.24f, min * 0.42f, Color.FromArgb(32, 20, 96, 80));
            DrawGlow(g, w * 0.82f, h * 0.72f, min * 0.38f, Color.FromArgb(24, 22, 108, 104));
            // Distant reeds: subtle silhouettes that give the fireflies some depth.
            using (Pen stem = new Pen(Color.FromArgb(46, 5, 18, 19), Math.Max(1f, 1.1f * dpiScale)))
            {
                for (int i = 0; i < 26; i++)
                {
                    float rx = Hash(i * 5 + 1);
                    float lean = (Hash(i * 5 + 2) - 0.5f) * 70f;
                    float x = w * rx;
                    float baseY = h + 2f;
                    float tipY = h * (0.58f + 0.27f * Hash(i * 5 + 3));
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddBezier(x, baseY, x + lean * 0.05f, baseY - (baseY - tipY) * 0.35f,
                            x + lean * 0.7f, baseY - (baseY - tipY) * 0.72f, x + lean, tipY);
                        g.DrawPath(stem, path);
                    }
                }
            }
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float t = (float)seconds;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            for (int i = 0; i < 34; i++)
            {
                float r1 = Hash(i * 11 + 11), r2 = Hash(i * 11 + 12), r3 = Hash(i * 11 + 13), r4 = Hash(i * 11 + 14);
                float phase = i * 1.93f;
                float x = w * (0.05f + 0.90f * r1)
                    + (float)Math.Sin(t * (0.17f + 0.24f * r3) + phase) * w * (0.018f + 0.050f * r4)
                    + (float)Math.Sin(t * 0.73f + phase * 2.1f) * w * 0.008f;
                float y = h * (0.10f + 0.82f * r2)
                    + (float)Math.Cos(t * (0.21f + 0.20f * r4) + phase) * h * (0.026f + 0.060f * r3)
                    + (float)Math.Sin(t * 0.50f + i) * h * 0.012f;
                float breathe = 0.42f + 0.58f * (0.5f + 0.5f * (float)Math.Sin(t * (0.8f + 1.3f * r3) + phase * 0.7f));
                float radius = (1.5f + 2.6f * r4) * dpi;
                // Some are tiny emerald glints, most are warm chartreuse / amber.
                Color core = i % 5 == 0 ? Color.FromArgb(255, 165, 255, 216)
                    : (i % 3 == 0 ? Color.FromArgb(255, 255, 224, 132) : Color.FromArgb(255, 222, 255, 138));
                int a1 = (int)(10f * breathe);
                int a2 = (int)(30f * breathe);
                int a3 = (int)(200f * breathe);
                if (a3 < 4) continue;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a1, core.R, core.G, core.B)))
                {
                    g.FillEllipse(b, x - radius * 5.2f, y - radius * 5.2f, radius * 10.4f, radius * 10.4f);
                    b.Color = Color.FromArgb(a2, core.R, core.G, core.B);
                    g.FillEllipse(b, x - radius * 2.6f, y - radius * 2.6f, radius * 5.2f, radius * 5.2f);
                    b.Color = Color.FromArgb(a3, core.R, core.G, core.B);
                    g.FillEllipse(b, x - radius, y - radius, radius * 2f, radius * 2f);
                    b.Color = Color.FromArgb(Math.Min(255, (int)(235f * breathe)), 255, 255, 238);
                    g.FillEllipse(b, x - radius * 0.45f, y - radius * 0.45f, radius * 0.9f, radius * 0.9f);
                }
            }
            // Tiny drifting pollen motes add motion between the brighter fireflies.
            for (int i = 0; i < 56; i++)
            {
                float r1 = Hash(i * 13 + 201), r2 = Hash(i * 13 + 202), r3 = Hash(i * 13 + 203);
                float x = w * r1 + (float)Math.Sin(t * (0.09f + r3 * 0.08f) + i * 2.7f) * w * 0.018f;
                float y = h * (0.28f + 0.70f * r2) + (float)Math.Cos(t * (0.08f + r3 * 0.10f) + i * 1.3f) * h * 0.022f;
                int alpha = 22 + (int)(38f * (0.5f + 0.5f * (float)Math.Sin(t * (0.4f + r3) + i)));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 178, 235, 190)))
                {
                    g.FillEllipse(b, x, y, 1.6f * dpi, 1.6f * dpi);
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
                uint x = (uint)n * 747796405u + 2891336453u;
                x = ((x >> ((int)(x >> 28) + 4)) ^ x) * 277803737u;
                x = (x >> 22) ^ x;
                return (x & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
