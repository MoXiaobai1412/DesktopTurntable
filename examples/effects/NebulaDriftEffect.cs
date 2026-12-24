using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: slow, layered radial-gradient clouds and sparkling stars.
    /// PaintStatic fills the opaque base; PaintFrame draws only translucent overlays.
    /// </summary>
    public sealed class NebulaDriftEffect : BackdropEffect
    {
        public override string Id { get { return "example-nebula"; } }
        public override string DisplayName { get { return "星云幻境"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
                Color.FromArgb(255, 12, 10, 30), Color.FromArgb(255, 3, 7, 19), 68f))
            {
                g.FillRectangle(bg, bounds);
            }
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            DrawGlow(g, w * 0.22f, h * 0.25f, min * 0.42f, Color.FromArgb(36, 44, 28, 104));
            DrawGlow(g, w * 0.80f, h * 0.72f, min * 0.46f, Color.FromArgb(28, 16, 74, 108));
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float t = (float)seconds;
            // Broad, low-alpha clouds. Drawing two passes per cloud gives a bright core and a soft halo.
            for (int pass = 0; pass < 2; pass++)
            {
                float scale = pass == 0 ? 1.0f : 0.56f;
                int alphaScale = pass == 0 ? 1 : 2;
                DrawCloud(g, w * (0.28f + 0.10f * Sin(t * 0.070f)), h * (0.36f + 0.09f * Cos(t * 0.061f)),
                    min * 0.43f * scale, Color.FromArgb(Math.Min(255, 26 * alphaScale), 84, 54, 210));
                DrawCloud(g, w * (0.72f + 0.11f * Cos(t * 0.052f + 1.2f)), h * (0.58f + 0.08f * Sin(t * 0.083f)),
                    min * 0.40f * scale, Color.FromArgb(Math.Min(255, 22 * alphaScale), 30, 124, 206));
                DrawCloud(g, w * (0.51f + 0.22f * Sin(t * 0.044f + 2.1f)), h * (0.20f + 0.07f * Cos(t * 0.068f)),
                    min * 0.29f * scale, Color.FromArgb(Math.Min(255, 20 * alphaScale), 228, 82, 150));
                DrawCloud(g, w * (0.88f + 0.07f * Cos(t * 0.047f)), h * (0.26f + 0.10f * Sin(t * 0.071f)),
                    min * 0.22f * scale, Color.FromArgb(Math.Min(255, 18 * alphaScale), 255, 166, 88));
            }
            // A dust lane of stars with individual shimmer. Kept deterministic so frames remain coherent.
            for (int i = 0; i < 96; i++)
            {
                float rx = Hash(i * 7 + 1);
                float ry = Hash(i * 7 + 2);
                float rr = Hash(i * 7 + 3);
                // Bend the star band diagonally across the frame.
                float x = w * (rx * 0.76f + ry * 0.24f);
                float y = h * (0.08f + ry * 0.86f);
                float twinkle = 0.50f + 0.50f * Sin(t * (0.7f + rr * 1.5f) + rr * 19f);
                int alpha = (int)((26 + 155 * rr) * twinkle);
                float size = (rr > 0.90f ? 1.8f : 0.95f) * Math.Max(0.8f, dpiScale);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Min(255, alpha), 224, 226, 255)))
                {
                    g.FillEllipse(b, x - size, y - size, size * 2f, size * 2f);
                }
            }
        }

        private static void DrawCloud(Graphics g, float cx, float cy, float r, Color color)
        {
            if (r <= 1f) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - r, cy - r * 0.72f, r * 2f, r * 1.44f);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(cx, cy);
                    brush.CenterColor = color;
                    int edge = 0;
                    brush.SurroundColors = new Color[] { Color.FromArgb(edge, color.R, color.G, color.B) };
                    g.FillPath(brush, path);
                }
            }
        }

        private static void DrawGlow(Graphics g, float cx, float cy, float r, Color color)
        {
            DrawCloud(g, cx, cy, r, color);
        }

        private static float Hash(int n)
        {
            unchecked
            {
                uint x = (uint)n * 2654435761u;
                x ^= x >> 13;
                x *= 1274126177u;
                x ^= x >> 16;
                return (x & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static float Sin(float x) { return (float)Math.Sin(x); }
        private static float Cos(float x) { return (float)Math.Cos(x); }
    }
}
