using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Warm dusk over layered mountain ridges. Purely procedural: only a few
    /// reusable GDI+ objects are kept, never a full-screen backing bitmap.
    /// </summary>
    public sealed class DuskRidgeEffect : BackdropEffect
    {
        public override string Id { get { return "example-dusk-ridge"; } }
        public override string DisplayName { get { return "暮色山岚"; } }
        public override bool Animated { get { return true; } }

        private SolidBrush _starBrush;
        private SolidBrush _hazeBrush;
        private Pen _waterPen;
        private float _resourceDpi;

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            RectangleF full = new RectangleF(x, y, w, h);

            using (LinearGradientBrush sky = new LinearGradientBrush(full,
                Color.FromArgb(14, 17, 43), Color.FromArgb(244, 190, 133), 90f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.30f, 0.55f, 0.72f, 1f };
                blend.Colors = new Color[] {
                    Color.FromArgb(14, 17, 43), Color.FromArgb(44, 37, 84),
                    Color.FromArgb(121, 69, 110), Color.FromArgb(211, 119, 111),
                    Color.FromArgb(247, 197, 142) };
                sky.InterpolationColors = blend;
                g.FillRectangle(sky, bounds);
            }

            // A low sun with a soft, multi-ring halo: cheap concentric fills,
            // no PathGradientBrush and no bitmap allocations.
            float sunX = x + w * 0.69f, sunY = y + h * 0.565f;
            float sunR = Math.Min(w, h) * 0.068f;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(18, 255, 205, 130)))
            {
                g.FillEllipse(glow, sunX - sunR * 5.2f, sunY - sunR * 3.2f, sunR * 10.4f, sunR * 6.4f);
                glow.Color = Color.FromArgb(30, 255, 214, 146);
                g.FillEllipse(glow, sunX - sunR * 2.8f, sunY - sunR * 2.2f, sunR * 5.6f, sunR * 4.4f);
                glow.Color = Color.FromArgb(70, 255, 222, 160);
                g.FillEllipse(glow, sunX - sunR * 1.55f, sunY - sunR * 1.35f, sunR * 3.1f, sunR * 2.7f);
                glow.Color = Color.FromArgb(235, 255, 232, 186);
                g.FillEllipse(glow, sunX - sunR, sunY - sunR, sunR * 2f, sunR * 2f);
            }
            using (SolidBrush haze = new SolidBrush(Color.FromArgb(20, 255, 220, 175)))
            {
                g.FillEllipse(haze, x, y + h * 0.56f, w, h * 0.15f);
            }

            // Tiny warm stars above the horizon.
            using (SolidBrush star = new SolidBrush(Color.FromArgb(130, 255, 232, 206)))
            {
                for (int i = 0; i < 34; i++)
                {
                    float sx = x + w * Hash(i * 3 + 1);
                    float sy = y + h * (0.035f + 0.43f * Hash(i * 3 + 2));
                    float sr = (0.65f + Hash(i * 3 + 3) * 1.1f) * dpi;
                    star.Color = Color.FromArgb(55 + (int)(Hash(i * 7 + 4) * 110f), 255, 232, 205);
                    g.FillEllipse(star, sx - sr, sy - sr, sr * 2f, sr * 2f);
                }
            }

            // Three ridge layers, back to front. Curved paths give soft,
            // organic silhouettes while costing only a handful of GDI+ points.
            DrawRidge(g, bounds, 0.648f, 0.060f, 11, Color.FromArgb(102, 67, 103), 0.9f, 0);
            DrawRidge(g, bounds, 0.705f, 0.078f, 9, Color.FromArgb(61, 46, 86), 0, 0.55f);
            DrawRidge(g, bounds, 0.772f, 0.054f, 7, Color.FromArgb(26, 25, 54), 0, 0);

            // The lake mirrors the warmest part of the sky.
            RectangleF lake = new RectangleF(x, y + h * 0.790f, w, h * 0.210f + 1f);
            using (LinearGradientBrush water = new LinearGradientBrush(lake,
                Color.FromArgb(118, 78, 104), Color.FromArgb(16, 17, 40), 90f))
            {
                g.FillRectangle(water, lake);
            }
            // Foreground banks frame the water.
            using (SolidBrush bank = new SolidBrush(Color.FromArgb(18, 19, 39)))
            {
                g.FillPolygon(bank, new PointF[] {
                    new PointF(x, y + h * 0.842f), new PointF(x + w * 0.16f, y + h * 0.818f),
                    new PointF(x + w * 0.31f, y + h * 0.856f), new PointF(x + w * 0.41f, y + h * 0.910f),
                    new PointF(x + w * 0.47f, y + h), new PointF(x, y + h) });
                g.FillPolygon(bank, new PointF[] {
                    new PointF(x + w, y + h * 0.815f), new PointF(x + w * 0.875f, y + h * 0.830f),
                    new PointF(x + w * 0.758f, y + h * 0.882f), new PointF(x + w * 0.684f, y + h),
                    new PointF(x + w, y + h) });
            }
            // A small flock in the distance.
            using (Pen birds = new Pen(Color.FromArgb(145, 41, 30, 62), Math.Max(1.1f, dpi * 1.25f)))
            {
                birds.StartCap = LineCap.Round;
                birds.EndCap = LineCap.Round;
                DrawBird(g, birds, x + w * 0.31f, y + h * 0.285f, 9f * dpi);
                DrawBird(g, birds, x + w * 0.345f, y + h * 0.32f, 6.5f * dpi);
                DrawBird(g, birds, x + w * 0.385f, y + h * 0.275f, 5f * dpi);
                DrawBird(g, birds, x + w * 0.42f, y + h * 0.312f, 4f * dpi);
            }
        }

        private static void DrawRidge(Graphics g, Rectangle bounds, float height, float amplitude,
            int peaks, Color color, float skew, float seed)
        {
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            PointF[] points = new PointF[peaks + 2];
            for (int i = 0; i < points.Length; i++)
            {
                float u = i / (float)(points.Length - 1);
                float wave = (float)Math.Sin(u * peaks * 2.1f + seed * 9f + 0.7f);
                float fine = (float)Math.Sin(u * peaks * 5.3f + seed * 17f);
                float rise = (0.52f + 0.48f * wave) * amplitude + fine * amplitude * 0.12f;
                rise *= 0.55f + 0.45f * (float)Math.Abs(u - 0.50f) * 2f;
                rise -= skew * u * 0.032f;
                // Extend slightly past both edges so the filled ridge never
                // leaves a thin wedge of sky uncovered at the right border.
                points[i] = new PointF(x + w * (u * 1.08f - 0.04f), y + h * (height - rise));
            }
            using (GraphicsPath path = new GraphicsPath())
            using (SolidBrush brush = new SolidBrush(color))
            {
                path.AddCurve(points, 0.42f);
                path.AddLine(points[points.Length - 1].X, points[points.Length - 1].Y, x + w, y + h);
                path.AddLine(x + w, y + h, x, y + h);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
        }

        private static void DrawBird(Graphics g, Pen pen, float x, float y, float s)
        {
            g.DrawBezier(pen, x - s, y, x - s * 0.55f, y - s * 0.55f, x - s * 0.12f, y - s * 0.22f, x, y);
            g.DrawBezier(pen, x, y, x + s * 0.20f, y - s * 0.54f, x + s * 0.62f, y - s * 0.58f, x + s, y - s * 0.18f);
        }

        private void EnsureResources(float dpi)
        {
            if (_starBrush != null && Math.Abs(_resourceDpi - dpi) < 0.001f) return;
            if (_starBrush != null) _starBrush.Dispose();
            if (_hazeBrush != null) _hazeBrush.Dispose();
            if (_waterPen != null) _waterPen.Dispose();
            _resourceDpi = dpi;
            _starBrush = new SolidBrush(Color.FromArgb(150, 255, 232, 205));
            _hazeBrush = new SolidBrush(Color.FromArgb(16, 255, 218, 180));
            _waterPen = new Pen(Color.FromArgb(120, 255, 203, 142), Math.Max(1f, 1.6f * dpi));
            _waterPen.StartCap = LineCap.Round;
            _waterPen.EndCap = LineCap.Round;
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            EnsureResources(dpi);
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            float t = (float)seconds;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Stars breathe gently.
            for (int i = 0; i < 20; i++)
            {
                float sx = x + w * Hash(i * 11 + 61);
                float sy = y + h * (0.05f + 0.40f * Hash(i * 11 + 62));
                float pulse = 0.5f + 0.5f * (float)Math.Sin(t * (0.55f + Hash(i + 3) * 0.85f) + i * 1.73f);
                float sr = (1.3f + 2.2f * pulse) * dpi;
                _starBrush.Color = Color.FromArgb((int)(55 + 110 * pulse), 255, 235, 210);
                g.FillEllipse(_starBrush, sx - sr, sy - sr, sr * 2f, sr * 2f);
            }

            // Soft mist glides above the valley.
            float drift = (float)Math.Sin(t * 0.07f);
            _hazeBrush.Color = Color.FromArgb(14, 255, 222, 190);
            g.FillEllipse(_hazeBrush, x + w * (0.10f + drift * 0.035f), y + h * 0.625f, w * 0.44f, h * 0.080f);
            _hazeBrush.Color = Color.FromArgb(11, 235, 205, 230);
            g.FillEllipse(_hazeBrush, x + w * (0.52f - drift * 0.045f), y + h * 0.645f, w * 0.46f, h * 0.072f);
            _hazeBrush.Color = Color.FromArgb(10, 255, 213, 170);
            g.FillEllipse(_hazeBrush, x + w * (0.25f + drift * 0.025f), y + h * 0.684f, w * 0.55f, h * 0.055f);

            // Broken golden light on the lake.
            float sunX = x + w * 0.69f;
            for (int i = 0; i < 22; i++)
            {
                float p = i / 21f;
                float yy = y + h * (0.799f + p * 0.182f);
                float sway = (float)Math.Sin(t * (0.8f + p * 1.35f) + i * 1.71f);
                float half = w * (0.016f + p * 0.060f) * (0.55f + 0.45f * (float)Math.Sin(t * 1.3f + i * 0.9f));
                float shift = sway * w * (0.008f + p * 0.025f);
                float a = (1f - p * 0.45f) * (0.5f + 0.5f * (float)Math.Sin(t * 0.85f + i * 2.1f));
                _waterPen.Color = Color.FromArgb((int)(24 + a * 112f), 255, 204, 149);
                _waterPen.Width = (1.05f + p * 1.9f) * dpi;
                g.DrawLine(_waterPen, sunX + shift - half, yy, sunX + shift + half, yy);
            }

            // A pair of late birds crosses the sun.
            float bx = x + w * (0.20f + ((t * 0.008f) % 0.56f));
            float by = y + h * (0.30f - 0.025f * (float)Math.Sin(t * 0.16f));
            using (Pen bird = new Pen(Color.FromArgb(165, 39, 29, 58), Math.Max(1.1f, dpi * 1.45f)))
            {
                bird.StartCap = LineCap.Round;
                bird.EndCap = LineCap.Round;
                float flap = 0.75f + 0.25f * (float)Math.Sin(t * 4.2f);
                DrawBird(g, bird, bx, by, 7f * dpi * flap);
                DrawBird(g, bird, bx + 16f * dpi, by + 7f * dpi, 5f * dpi * flap);
            }
        }

        private static float Hash(int n)
        {
            unchecked
            {
                uint v = (uint)n * 2654435761u + 2246822519u;
                v ^= v >> 15; v *= 3266489917u; v ^= v >> 13;
                return (v & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
