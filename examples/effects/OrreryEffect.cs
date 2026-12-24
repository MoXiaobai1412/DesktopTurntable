using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a compact solar-system orrery with fine dial ticks, a glowing sun and orbiting planets.
    /// </summary>
    public sealed class OrreryEffect : BackdropEffect
    {
        private static readonly Color[] PlanetColors = new Color[]
        {
            Color.FromArgb(255, 255, 198, 112),   // gold
            Color.FromArgb(255, 112, 219, 255),   // ice blue
            Color.FromArgb(255, 255, 139, 177),   // rose
            Color.FromArgb(255, 143, 242, 205),   // jade
            Color.FromArgb(255, 186, 155, 255)    // amethyst
        };
        private static readonly float[] OrbitScale = new float[] { 0.165f, 0.245f, 0.335f, 0.435f, 0.560f };
        private static readonly float[] OrbitSpeed = new float[] { 0.27f, -0.18f, 0.12f, -0.085f, 0.055f };
        private static readonly float[] OrbitPhase = new float[] { 32f, 158f, 272f, 74f, 215f };
        private static readonly float[] OrbitRadius = new float[] { 4.6f, 6.8f, 5.8f, 8.2f, 4.0f };

        public override string Id { get { return "example-orrery"; } }
        public override string DisplayName { get { return "太阳系仪"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
                Color.FromArgb(255, 8, 13, 32), Color.FromArgb(255, 3, 6, 15), 72f))
            {
                g.FillRectangle(bg, bounds);
            }
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            DrawGlow(g, w * 0.5f, h * 0.5f, min * 0.45f, Color.FromArgb(46, 38, 70, 155));
            DrawGlow(g, w * 0.5f, h * 0.5f, min * 0.16f, Color.FromArgb(58, 163, 144, 117));
            // Faint engraved dial circles are static; sweeping arcs animate on top.
            using (Pen p = new Pen(Color.FromArgb(24, 146, 184, 235), Math.Max(1f, dpiScale)))
            {
                for (int i = 0; i < OrbitScale.Length; i++)
                {
                    float r = min * OrbitScale[i];
                    g.DrawEllipse(p, w * 0.5f - r, h * 0.5f - r, r * 2f, r * 2f);
                }
            }
            using (Pen p = new Pen(Color.FromArgb(34, 213, 185, 122), Math.Max(1f, dpiScale)))
            {
                float r = min * 0.588f;
                g.DrawEllipse(p, w * 0.5f - r, h * 0.5f - r, r * 2f, r * 2f);
            }
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float cx = w * 0.5f, cy = h * 0.5f;
            float t = (float)seconds;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Slow rotating outer gradiometer with alternating long and short tick marks.
            float dial = min * 0.60f;
            using (Pen tick = new Pen(Color.FromArgb(84, 197, 182, 133), Math.Max(1f, dpiScale)))
            {
                for (int i = 0; i < 60; i++)
                {
                    float a = i * 6f * (float)Math.PI / 180f + t * 0.040f;
                    float inner = dial - (i % 5 == 0 ? 11f : 5f) * dpi;
                    g.DrawLine(tick, cx + (float)Math.Cos(a) * inner, cy + (float)Math.Sin(a) * inner,
                        cx + (float)Math.Cos(a) * dial, cy + (float)Math.Sin(a) * dial);
                }
            }
            // A sweeping arc with a brighter comet-like head on the inner calibration ring.
            for (int k = 0; k < 3; k++)
            {
                float r = min * (0.095f + k * 0.020f);
                float sweep = 78f + k * 31f;
                float start = -(t * (39f + k * 17f)) + k * 117f;
                for (int j = 0; j < 12; j++)
                {
                    int alpha = 12 + j * 4 - k * 3;
                    if (alpha <= 0) continue;
                    using (Pen arc = new Pen(Color.FromArgb(Math.Min(255, alpha), 153, 209, 255), Math.Max(1f, 1.3f * dpi)))
                    {
                        arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                        g.DrawArc(arc, cx - r, cy - r, r * 2f, r * 2f, start + j * sweep / 12f, sweep / 12f + 0.5f);
                    }
                }
            }

            // Each planet travels along its orbit. A segmented arc behind it fades like a brief star trail.
            for (int i = 0; i < OrbitScale.Length; i++)
            {
                Color c = PlanetColors[i];
                float r = min * OrbitScale[i];
                float deg = OrbitPhase[i] + t * OrbitSpeed[i] * 360f / (float)(Math.PI * 2);
                // Draw a 62-degree tail behind the body (direction follows orbit orientation).
                float dir = OrbitSpeed[i] >= 0f ? 1f : -1f;
                for (int j = 0; j < 15; j++)
                {
                    float alpha = (j + 1) / 15f;
                    using (Pen trail = new Pen(Color.FromArgb((int)(5 + 55 * alpha * alpha), c.R, c.G, c.B), Math.Max(1f, (1.0f + 2.0f * alpha) * dpi)))
                    {
                        trail.StartCap = LineCap.Round; trail.EndCap = LineCap.Round;
                        float arcLen = 4.4f;
                        float from = dir > 0f ? deg - (j + 1) * arcLen : deg + j * arcLen;
                        g.DrawArc(trail, cx - r, cy - r, r * 2f, r * 2f, from, arcLen + 1.1f);
                    }
                }
                float rad = deg * (float)Math.PI / 180f;
                float px = cx + (float)Math.Cos(rad) * r;
                float py = cy + (float)Math.Sin(rad) * r;
                float pr = OrbitRadius[i] * dpi;
                float pulse = 0.80f + 0.20f * (float)Math.Sin(t * (0.8f + i * 0.13f) + i);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(20 * pulse), c.R, c.G, c.B)))
                {
                    g.FillEllipse(b, px - pr * 4.6f, py - pr * 4.6f, pr * 9.2f, pr * 9.2f);
                    b.Color = Color.FromArgb((int)(52 * pulse), c.R, c.G, c.B);
                    g.FillEllipse(b, px - pr * 2.2f, py - pr * 2.2f, pr * 4.4f, pr * 4.4f);
                    // Lit crescent highlight opposite a darker limb for a small spherical feel.
                    using (LinearGradientBrush sphere = new LinearGradientBrush(
                        new RectangleF(px - pr, py - pr, pr * 2f, pr * 2f),
                        Color.FromArgb(255, Math.Min(255, c.R + 35), Math.Min(255, c.G + 35), Math.Min(255, c.B + 35)),
                        Color.FromArgb(255, (int)(c.R * 0.55f), (int)(c.G * 0.55f), (int)(c.B * 0.55f)), 125f))
                    {
                        g.FillEllipse(sphere, px - pr, py - pr, pr * 2f, pr * 2f);
                    }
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
    }
}
