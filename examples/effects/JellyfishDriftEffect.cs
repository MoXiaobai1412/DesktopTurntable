using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Bioluminescent jellyfish rising through a deep teal current. Everything
    /// is drawn from a handful of reusable GDI+ pens/brushes; no backing image,
    /// no lookup textures, tiny resident memory even on 4K displays.
    /// </summary>
    public sealed class JellyfishDriftEffect : BackdropEffect
    {
        public override string Id { get { return "example-jellyfish-drift"; } }
        public override string DisplayName { get { return "碧渊水母"; } }
        public override bool Animated { get { return true; } }

        private const int JellyCount = 5;
        private SolidBrush _brush;
        private Pen _linePen;

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            using (LinearGradientBrush sea = new LinearGradientBrush(
                new RectangleF(x, y, w, h), Color.FromArgb(3, 13, 30), Color.FromArgb(5, 62, 75), 90f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.30f, 0.66f, 1f };
                blend.Colors = new Color[] {
                    Color.FromArgb(2, 12, 29), Color.FromArgb(6, 30, 53),
                    Color.FromArgb(7, 57, 73), Color.FromArgb(11, 85, 88) };
                sea.InterpolationColors = blend;
                g.FillRectangle(sea, bounds);
            }
            // Slanting columns of light from the surface.
            using (SolidBrush shaft = new SolidBrush(Color.FromArgb(11, 112, 225, 219)))
            {
                for (int i = 0; i < 7; i++)
                {
                    float u = 0.08f + i * 0.135f + Hash(i + 21) * 0.035f;
                    float topW = w * (0.022f + Hash(i + 41) * 0.035f);
                    float bottomW = topW * (2.3f + Hash(i + 53) * 0.7f);
                    PointF[] beam = new PointF[] {
                        new PointF(x + w * u, y),
                        new PointF(x + w * u + topW, y),
                        new PointF(x + w * (u + 0.045f) + bottomW, y + h * (0.64f + 0.18f * Hash(i + 3))),
                        new PointF(x + w * (u + 0.035f) - bottomW * 0.5f, y + h * (0.60f + 0.12f * Hash(i + 5))) };
                    g.FillPolygon(shaft, beam);
                }
            }
            // Deep-water haze and tiny suspended matter.
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(20, 34, 204, 203)))
            {
                g.FillEllipse(glow, x + w * 0.05f, y + h * 0.57f, w * 0.54f, h * 0.36f);
                glow.Color = Color.FromArgb(22, 96, 122, 235);
                g.FillEllipse(glow, x + w * 0.47f, y + h * 0.29f, w * 0.48f, h * 0.44f);
            }
            using (SolidBrush speck = new SolidBrush(Color.FromArgb(62, 150, 240, 230)))
            {
                for (int i = 0; i < 70; i++)
                {
                    float sx = x + w * Hash(i * 4 + 1);
                    float sy = y + h * Hash(i * 4 + 2);
                    float sr = (0.55f + Hash(i * 4 + 3) * 1.6f) * (dpiScale <= 0f ? 1f : dpiScale);
                    speck.Color = Color.FromArgb(24 + (int)(Hash(i * 4 + 4) * 70f), 132, 232, 229);
                    g.FillEllipse(speck, sx - sr, sy - sr, sr * 2f, sr * 2f);
                }
            }
            // Soft silhouettes of kelp at the bottom edge.
            using (Pen kelp = new Pen(Color.FromArgb(82, 4, 24, 37), Math.Max(1.5f, 4f * (dpiScale <= 0f ? 1f : dpiScale))))
            {
                kelp.StartCap = LineCap.Round; kelp.EndCap = LineCap.Round;
                for (int i = 0; i < 14; i++)
                {
                    float u = -0.02f + i * 0.08f + Hash(i + 190) * 0.04f;
                    float bend = (Hash(i + 230) - 0.5f) * w * 0.05f;
                    float height = h * (0.10f + Hash(i + 260) * 0.16f);
                    float bx = x + w * u, by = y + h + h * 0.01f;
                    for (int j = 0; j < 3; j++)
                    {
                        float o = (j - 1) * 4.5f;
                        g.DrawBezier(kelp, bx + o, by,
                            bx + o + bend * 0.6f, by - height * 0.35f,
                            bx + o - bend * 0.7f, by - height * 0.68f,
                            bx + o + bend, by - height * (0.9f + j * 0.05f));
                    }
                }
            }
            // Dim seabed.
            using (LinearGradientBrush bed = new LinearGradientBrush(
                new RectangleF(x, y + h * 0.90f, w, h * 0.10f + 1f),
                Color.FromArgb(0, 2, 15, 25), Color.FromArgb(190, 2, 14, 24), 90f))
            {
                g.FillRectangle(bed, x, y + h * 0.90f, w, h * 0.10f + 1f);
            }
        }

        private void EnsureResources()
        {
            if (_brush != null) return;
            _brush = new SolidBrush(Color.FromArgb(100, 130, 239, 245));
            _linePen = new Pen(Color.FromArgb(100, 130, 239, 245), 1.2f);
            _linePen.StartCap = LineCap.Round;
            _linePen.EndCap = LineCap.Round;
        }

        private static readonly Color[] Palette = new Color[] {
            Color.FromArgb(139, 239, 248), Color.FromArgb(160, 170, 255), Color.FromArgb(255, 178, 225),
            Color.FromArgb(130, 248, 221), Color.FromArgb(150, 206, 255) };

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            EnsureResources();
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            float t = (float)seconds;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Drifting marine snow, cheap filled dots with slow upward drift.
            for (int i = 0; i < 26; i++)
            {
                float phase = Hash(i * 3 + 12);
                float yy = y + h * (1.04f - ((phase + t * (0.006f + Hash(i + 90) * 0.010f)) % 1.04f));
                float xx = x + w * Hash(i * 3 + 11) + (float)Math.Sin(t * 0.22f + i * 1.9f) * w * 0.012f;
                float rr = (1.0f + Hash(i * 3 + 13) * 2.1f) * dpi;
                int a = 28 + (int)(24f + 24f * (float)Math.Sin(t * 0.7f + i));
                _brush.Color = Color.FromArgb(Math.Max(6, a), 135, 232, 231);
                g.FillEllipse(_brush, xx - rr, yy - rr, rr * 2f, rr * 2f);
            }

            // Three large jellyfish pass in front, two smaller deep ones behind.
            for (int layer = 0; layer < 2; layer++)
            {
                int count = layer == 0 ? 3 : 2;
                for (int i = 0; i < count; i++)
                {
                    int idx = layer * 3 + i;
                    float depth = layer == 0 ? 1f : 0.58f;
                    float r = (32f + 31f * Hash(idx * 7 + 2)) * depth * dpi;
                    float speed = layer == 0 ? (0.033f + Hash(idx + 31) * 0.019f) : (0.024f + Hash(idx + 37) * 0.010f);
                    float phase = Hash(idx * 7 + 3);
                    float progress = (phase + t * speed) % 1f;
                    float yy = y + h * (1.10f - progress * 1.20f);
                    float baseX = x + w * (0.10f + 0.80f * Hash(idx * 7 + 1));
                    float xx = baseX + (float)Math.Sin(t * (0.21f + 0.08f * i) + idx * 1.8f) * w * 0.036f;
                    DrawJelly(g, xx, yy, r, t, idx, depth, (float)(0.5f + 0.5f * Math.Sin(t * 0.8f + idx)));
                }
            }
        }

        private void DrawJelly(Graphics g, float cx, float cy, float r, float t, int idx, float depth, float pulse)
        {
            Color baseColor = Palette[idx % Palette.Length];
            float beat = 0.5f + 0.5f * (float)Math.Sin(t * (1.25f + 0.12f * idx) + idx * 1.7f);
            float squash = 0.88f + 0.10f * beat;
            float bodyW = r * (2.15f + 0.10f * beat);
            float bodyH = r * (1.28f - 0.14f * beat) * squash;
            float bellTop = cy - bodyH * 0.58f;
            int dim = depth < 0.8f ? 44 : 68;

            // Layered ellipses give a soft halo without any gradient allocation.
            _brush.Color = Color.FromArgb(7, baseColor.R, baseColor.G, baseColor.B);
            g.FillEllipse(_brush, cx - bodyW * 0.95f, bellTop - bodyH * 0.80f, bodyW * 1.90f, bodyH * 2.30f);
            _brush.Color = Color.FromArgb(13, baseColor.R, baseColor.G, baseColor.B);
            g.FillEllipse(_brush, cx - bodyW * 0.72f, bellTop - bodyH * 0.48f, bodyW * 1.44f, bodyH * 1.74f);
            _brush.Color = Color.FromArgb(22, baseColor.R, baseColor.G, baseColor.B);
            g.FillEllipse(_brush, cx - bodyW * 0.57f, bellTop - bodyH * 0.22f, bodyW * 1.14f, bodyH * 1.32f);

            // Trailing tentacles: arc-like Bezier ribbons, drawn before the bell.
            int tentacles = depth > 0.8f ? 6 : 4;
            float tentacleLen = r * (3.4f + 0.8f * (idx % 3));
            for (int k = 0; k < tentacles; k++)
            {
                float u = tentacles == 1 ? 0f : (k / (float)(tentacles - 1) - 0.5f) * 2f;
                float rootX = cx + u * bodyW * 0.33f;
                float rootY = cy + bodyH * 0.30f;
                float wave = (float)Math.Sin(t * (1.5f + 0.07f * idx) + k * 1.26f + idx) * r * 0.46f;
                float sway = (float)Math.Sin(t * 0.9f + idx * 1.33f) * r * 0.72f;
                float len = tentacleLen * (0.64f + 0.45f * Hash(idx * 19 + k + 1));
                _linePen.Color = Color.FromArgb(dim - 18, baseColor.R, baseColor.G, baseColor.B);
                _linePen.Width = Math.Max(0.9f, r * 0.075f);
                g.DrawBezier(_linePen, rootX, rootY,
                    rootX - wave, rootY + len * 0.30f,
                    rootX + wave + sway, rootY + len * 0.62f,
                    rootX + sway * 0.72f, rootY + len);
            }
            // A few thicker curled oral arms in the middle.
            for (int k = 0; k < 3; k++)
            {
                float u = (k - 1) * 0.38f;
                float rootX = cx + u * bodyW * 0.24f;
                float rootY = cy + bodyH * 0.24f;
                float wave = (float)Math.Sin(t * (1.8f + idx * 0.08f) + k * 2.05f) * r * 0.28f;
                _linePen.Color = Color.FromArgb(Math.Min(150, dim + 25), baseColor.R, baseColor.G, baseColor.B);
                _linePen.Width = Math.Max(1.2f, r * 0.12f);
                g.DrawBezier(_linePen, rootX, rootY,
                    rootX + wave, rootY + r * 0.62f,
                    rootX - wave * 1.4f, rootY + r * 1.12f,
                    rootX + wave * 0.4f, rootY + r * 1.55f);
            }

            // The bell: a translucent dome with a brighter rim and inner core.
            RectangleF bell = new RectangleF(cx - bodyW * 0.50f, bellTop, bodyW, bodyH * 1.16f);
            _brush.Color = Color.FromArgb(dim + 34, baseColor.R, baseColor.G, baseColor.B);
            g.FillEllipse(_brush, bell);
            _brush.Color = Color.FromArgb(dim + 38, Math.Min(255, baseColor.R + 45), Math.Min(255, baseColor.G + 22), Math.Min(255, baseColor.B + 12));
            g.FillEllipse(_brush, cx - bodyW * 0.31f, bellTop + bodyH * 0.10f, bodyW * 0.50f, bodyH * 0.48f);
            _brush.Color = Color.FromArgb(Math.Min(210, dim + 74), 248, 252, 255);
            g.FillEllipse(_brush, cx - bodyW * 0.19f, bellTop + bodyH * 0.20f, bodyW * 0.21f, bodyH * 0.20f);
            _linePen.Color = Color.FromArgb(Math.Min(175, dim + 70), baseColor.R, Math.Min(255, baseColor.G + 10), baseColor.B);
            _linePen.Width = Math.Max(1.1f, r * 0.085f);
            g.DrawArc(_linePen, bell, 186f, 168f);
            // Scalloped lower edge of the bell.
            for (int k = 0; k < 3; k++)
            {
                float lx = cx - bodyW * 0.35f + k * bodyW * 0.29f;
                g.DrawArc(_linePen, lx, bellTop + bodyH * 0.70f, bodyW * 0.25f, bodyH * 0.50f, 12f, 155f);
            }
            // A faint cyan outline pulse travelling around the dome.
            if (depth > 0.8f)
            {
                _linePen.Color = Color.FromArgb((int)(18 + 42 * pulse), baseColor.R, baseColor.G, baseColor.B);
                _linePen.Width = Math.Max(1f, r * 0.055f);
                g.DrawEllipse(_linePen, bell.X - r * 0.15f, bell.Y - r * 0.12f, bell.Width + r * 0.30f, bell.Height + r * 0.30f);
            }
        }

        private static float Hash(int n)
        {
            unchecked
            {
                uint v = (uint)n * 747796405u + 2891336453u;
                v = ((v >> (int)((v >> 28) + 4u)) ^ v) * 277803737u;
                v = (v >> 22) ^ v;
                return (v & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
