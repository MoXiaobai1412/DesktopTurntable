using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a living solar system — a glowing sun, all eight planets on
    /// tilted orbits, Saturn's rings, an asteroid belt, a moon and a twinkling star-filled sky.
    /// Static layers (sky, stars, orbit lines, sun) are painted once; only the moving bodies
    /// and soft light pulses are redrawn each frame, using cached GDI+ brushes and pens.
    /// </summary>
    public sealed class OrreryEffect : BackdropEffect
    {
        private const float OrbitTilt = 0.86f;
        private const int PlanetCount = 8;
        private const int HaloRings = 16;
        private const int TrailSteps = 8;
        private const int BeltCount = 120;
        private const int TwinkleCount = 28;

        // Orbit radii are fractions of min(width, height); speeds are radians per second.
        private static readonly float[] OrbitScale = new float[] { 0.088f, 0.126f, 0.168f, 0.210f, 0.272f, 0.332f, 0.386f, 0.432f };
        private static readonly float[] OrbitSpeed = new float[] { 0.42f, 0.30f, 0.205f, 0.135f, 0.075f, 0.052f, 0.036f, 0.027f };
        private static readonly float[] OrbitPhase = new float[] { 0.45f, 2.25f, 4.30f, 5.60f, 0.95f, 3.35f, 4.95f, 1.75f };
        private static readonly float[] BodyRadius = new float[] { 0.0062f, 0.0102f, 0.0108f, 0.0078f, 0.0220f, 0.0186f, 0.0126f, 0.0120f };
        // Mercury, Venus, Earth, Mars, Jupiter, Saturn, Uranus, Neptune.
        private static readonly Color[] PlanetColors = new Color[]
        {
            Color.FromArgb(255, 186, 176, 164),
            Color.FromArgb(255, 238, 196, 124),
            Color.FromArgb(255, 72, 150, 224),
            Color.FromArgb(255, 222, 106, 72),
            Color.FromArgb(255, 216, 164, 112),
            Color.FromArgb(255, 228, 206, 144),
            Color.FromArgb(255, 140, 212, 224),
            Color.FromArgb(255, 82, 112, 224)
        };
        private static readonly Color[] PlanetLights = new Color[]
        {
            Color.FromArgb(255, 226, 220, 210),
            Color.FromArgb(255, 255, 232, 180),
            Color.FromArgb(255, 150, 205, 250),
            Color.FromArgb(255, 255, 164, 122),
            Color.FromArgb(255, 248, 206, 158),
            Color.FromArgb(255, 250, 236, 190),
            Color.FromArgb(255, 200, 240, 248),
            Color.FromArgb(255, 150, 172, 250)
        };

        private static readonly SolidBrush[] PlanetBrushes = new SolidBrush[PlanetCount];
        private static readonly SolidBrush[] LightBrushes = new SolidBrush[PlanetCount];
        private static readonly SolidBrush[] SpecularBrushes = new SolidBrush[PlanetCount];
        private static readonly SolidBrush[] GlowBrushes = new SolidBrush[PlanetCount];
        private static readonly Pen[] TrailPens = new Pen[PlanetCount * TrailSteps];
        private static readonly SolidBrush[] HaloBrushes = new SolidBrush[HaloRings];
        private static readonly float[] HaloScales = new float[HaloRings];
        private static readonly SolidBrush[] TwinkleBrushes = new SolidBrush[4];
        private static readonly float[] BeltRadius = new float[BeltCount];
        private static readonly float[] BeltAngle = new float[BeltCount];
        private static readonly float[] BeltSize = new float[BeltCount];
        private static readonly float[] TwinkleX = new float[TwinkleCount];
        private static readonly float[] TwinkleY = new float[TwinkleCount];
        private static readonly float[] TwinklePhase = new float[TwinkleCount];
        private static readonly float[] TwinkleSpeed = new float[TwinkleCount];
        private static readonly float[] TwinkleSize = new float[TwinkleCount];
        private static readonly Pen SaturnRingPen;
        private static readonly Pen SaturnThinPen;
        private static readonly SolidBrush BeltBrush;
        private static readonly SolidBrush MoonBrush;
        private static readonly SolidBrush StormBrush;

        static OrreryEffect()
        {
            for (int i = 0; i < PlanetCount; i++)
            {
                Color c = PlanetColors[i];
                Color l = PlanetLights[i];
                PlanetBrushes[i] = new SolidBrush(c);
                LightBrushes[i] = new SolidBrush(Color.FromArgb(190, l));
                SpecularBrushes[i] = new SolidBrush(Color.FromArgb(160, 255, 255, 255));
                GlowBrushes[i] = new SolidBrush(Color.FromArgb(30, c.R, c.G, c.B));
                for (int j = 0; j < TrailSteps; j++)
                {
                    float f = (j + 1f) / TrailSteps;
                    TrailPens[i * TrailSteps + j] = new Pen(Color.FromArgb((int)(10 + 82 * f * f), c.R, c.G, c.B), 1f);
                }
            }
            for (int i = 0; i < HaloRings; i++)
            {
                float f = i / (float)(HaloRings - 1);
                HaloScales[i] = 4.9f - 3.55f * f;
                HaloBrushes[i] = new SolidBrush(Color.FromArgb(3 + (int)(11 * f * f), 255, 204, 118));
            }
            int[] twinkleAlpha = new int[] { 28, 70, 120, 175 };
            for (int i = 0; i < 4; i++) TwinkleBrushes[i] = new SolidBrush(Color.FromArgb(twinkleAlpha[i], 214, 228, 255));
            for (int i = 0; i < BeltCount; i++)
            {
                BeltRadius[i] = 0.226f + 0.034f * Hash01(i, 11);
                BeltAngle[i] = Hash01(i, 12) * 6.2831853f;
                BeltSize[i] = 0.55f + 1.05f * Hash01(i, 13);
            }
            for (int i = 0; i < TwinkleCount; i++)
            {
                TwinkleX[i] = Hash01(i, 21);
                TwinkleY[i] = Hash01(i, 22);
                TwinkleSize[i] = 0.9f + 1.4f * Hash01(i, 23);
                TwinklePhase[i] = Hash01(i, 25) * 6.2831853f;
                TwinkleSpeed[i] = 0.6f + 1.6f * Hash01(i, 24);
            }
            SaturnRingPen = new Pen(Color.FromArgb(150, 232, 214, 160), 2f);
            SaturnRingPen.StartCap = LineCap.Round;
            SaturnRingPen.EndCap = LineCap.Round;
            SaturnThinPen = new Pen(Color.FromArgb(90, 250, 236, 200), 1f);
            SaturnThinPen.StartCap = LineCap.Round;
            SaturnThinPen.EndCap = LineCap.Round;
            BeltBrush = new SolidBrush(Color.FromArgb(140, 188, 178, 160));
            MoonBrush = new SolidBrush(Color.FromArgb(230, 214, 220, 232));
            StormBrush = new SolidBrush(Color.FromArgb(170, 190, 120, 84));
        }

        public override string Id { get { return "example-orrery"; } }
        public override string DisplayName { get { return "太阳系仪"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            // Centre the solar system on the long-press position (falls back to screen centre).
            float cx = HasOrigin ? OriginX : w * 0.5f;
            float cy = HasOrigin ? OriginY : h * 0.5f;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;

            // Deep-space gradient: always opaque so the desktop never bleeds through.
            // Fill before enabling anti-aliasing so the bitmap border stays fully opaque.
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(0f, 0f, w, h + 1f), Color.FromArgb(255, 7, 11, 28), Color.FromArgb(255, 3, 5, 14), 62f))
            {
                g.FillRectangle(bg, 0f, 0f, w, h);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Soft nebula patches far from the sun.
            DrawGlow(g, w * 0.16f, h * 0.22f, min * 0.42f, Color.FromArgb(26, 56, 96, 180));
            DrawGlow(g, w * 0.84f, h * 0.78f, min * 0.46f, Color.FromArgb(22, 120, 70, 170));
            DrawGlow(g, w * 0.72f, h * 0.16f, min * 0.30f, Color.FromArgb(16, 190, 140, 120));

            // Starfield (deterministic so every repaint of the static layer is identical).
            using (SolidBrush star = new SolidBrush(Color.White))
            {
                for (int i = 0; i < 320; i++)
                {
                    float x = Hash01(i, 31) * w;
                    float y = Hash01(i, 32) * h;
                    float r = (0.45f + 1.25f * Hash01(i, 33)) * dpi;
                    int alpha = 70 + (int)(160 * Hash01(i, 34));
                    int kind = i % 3;
                    if (kind == 0) star.Color = Color.FromArgb(alpha, 232, 238, 255);
                    else if (kind == 1) star.Color = Color.FromArgb(alpha, 170, 202, 255);
                    else star.Color = Color.FromArgb(alpha, 255, 228, 196);
                    g.FillEllipse(star, x - r, y - r, r * 2f, r * 2f);
                }
            }

            // Orbit paths: tilted ellipses shared by every planet.
            using (Pen orbit = new Pen(Color.FromArgb(26, 150, 186, 240), Math.Max(1f, 1.0f * dpi)))
            {
                for (int i = 0; i < PlanetCount; i++)
                {
                    float rx = min * OrbitScale[i];
                    float ry = rx * OrbitTilt;
                    orbit.Color = i >= 4 ? Color.FromArgb(36, 150, 186, 240) : Color.FromArgb(24, 150, 186, 240);
                    g.DrawEllipse(orbit, cx - rx, cy - ry, rx * 2f, ry * 2f);
                }
            }

            // The sun: broad warm corona plus a radial white-to-amber core.
            float sunR = min * 0.030f;
            DrawGlow(g, cx, cy, sunR * 5.6f, Color.FromArgb(52, 255, 196, 104));
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - sunR, cy - sunR, sunR * 2f, sunR * 2f);
                using (PathGradientBrush pb = new PathGradientBrush(path))
                {
                    pb.CenterPoint = new PointF(cx - sunR * 0.12f, cy - sunR * 0.12f);
                    pb.CenterColor = Color.FromArgb(255, 255, 252, 232);
                    pb.SurroundColors = new Color[] { Color.FromArgb(255, 255, 176, 74) };
                    g.FillPath(pb, path);
                }
            }
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float cx = HasOrigin ? OriginX : w * 0.5f;
            float cy = HasOrigin ? OriginY : h * 0.5f;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            // Keep the phase well-conditioned even after the screen has been open for a long time.
            float t = (float)(seconds % 36000.0);
            if (t < 0f) t += 36000f;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1) Pulsing solar halo: nested translucent discs accumulate into a soft corona.
            float sunR = min * 0.030f;
            float pulse = 1f + 0.045f * (float)Math.Sin(seconds * 1.15);
            for (int i = 0; i < HaloRings; i++)
            {
                float rr = sunR * HaloScales[i] * pulse;
                g.FillEllipse(HaloBrushes[i], cx - rr, cy - rr, rr * 2f, rr * 2f);
            }

            // 2) Twinkling foreground stars.
            for (int i = 0; i < TwinkleCount; i++)
            {
                float tw = 0.5f + 0.5f * (float)Math.Sin(t * TwinkleSpeed[i] + TwinklePhase[i]);
                int level = (int)(tw * 3.999f);
                if (level < 0) level = 0;
                if (level > 3) level = 3;
                float r = TwinkleSize[i] * dpi;
                g.FillEllipse(TwinkleBrushes[level], TwinkleX[i] * w - r, TwinkleY[i] * h - r, r * 2f, r * 2f);
            }

            // 3) Asteroid belt between Mars and Jupiter, slowly drifting around the sun.
            float beltSpin = t * 0.050f;
            for (int i = 0; i < BeltCount; i++)
            {
                float a = BeltAngle[i] + beltSpin;
                float rr = BeltRadius[i] * min;
                float bx = cx + (float)Math.Cos(a) * rr;
                float by = cy + (float)Math.Sin(a) * rr * OrbitTilt;
                float bs = BeltSize[i] * dpi;
                g.FillEllipse(BeltBrush, bx - bs, by - bs, bs * 2f, bs * 2f);
            }

            // 4) Planets from the outside in, each with a fading trail and a sun-lit face.
            for (int i = PlanetCount - 1; i >= 0; i--)
            {
                float rx = min * OrbitScale[i];
                float ry = rx * OrbitTilt;
                float a = OrbitPhase[i] + t * OrbitSpeed[i];
                float pr = min * BodyRadius[i];

                for (int j = 0; j < TrailSteps; j++)
                {
                    float a1 = a - (j + 1) * 0.048f;
                    float a2 = a - j * 0.048f;
                    Pen pen = TrailPens[i * TrailSteps + j];
                    pen.Width = Math.Max(1f, (0.9f + 2.1f * (j + 1f) / TrailSteps) * dpi);
                    g.DrawLine(pen, cx + (float)Math.Cos(a1) * rx, cy + (float)Math.Sin(a1) * ry,
                        cx + (float)Math.Cos(a2) * rx, cy + (float)Math.Sin(a2) * ry);
                }

                float px = cx + (float)Math.Cos(a) * rx;
                float py = cy + (float)Math.Sin(a) * ry;

                // Soft outer glow around the body.
                g.FillEllipse(GlowBrushes[i], px - pr * 2.6f, py - pr * 2.6f, pr * 5.2f, pr * 5.2f);

                bool saturn = i == 5;
                if (saturn)
                {
                    GraphicsState back = g.Save();
                    g.TranslateTransform(px, py);
                    g.RotateTransform(-16f);
                    float rw = pr * 5.6f, rh = pr * 1.9f;
                    SaturnRingPen.Width = Math.Max(1f, pr * 0.62f);
                    SaturnThinPen.Width = Math.Max(1f, pr * 0.12f);
                    g.DrawArc(SaturnRingPen, -rw * 0.5f, -rh * 0.5f, rw, rh, 180f, 180f);
                    g.DrawArc(SaturnThinPen, -rw * 0.38f, -rh * 0.38f, rw * 0.76f, rh * 0.76f, 180f, 180f);
                    g.Restore(back);
                }

                // Body, a lighter face turned toward the sun, then a small specular highlight.
                g.FillEllipse(PlanetBrushes[i], px - pr, py - pr, pr * 2f, pr * 2f);
                float dx = cx - px, dy = cy - py;
                float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                if (dist > 0.001f) { dx /= dist; dy /= dist; } else { dx = -0.6f; dy = -0.6f; }
                float lr = pr * 0.62f;
                float lx = px + dx * pr * 0.30f;
                float ly = py + dy * pr * 0.30f;
                g.FillEllipse(LightBrushes[i], lx - lr, ly - lr, lr * 2f, lr * 2f);
                float sr = pr * 0.20f;
                float sx = px + dx * pr * 0.42f;
                float sy = py + dy * pr * 0.42f;
                g.FillEllipse(SpecularBrushes[i], sx - sr, sy - sr, sr * 2f, sr * 2f);

                if (i == 4)
                {
                    // Jupiter's Great Red Spot.
                    float grs = pr * 0.20f;
                    g.FillEllipse(StormBrush, px + pr * 0.16f - grs, py + pr * 0.26f - grs * 0.75f, grs * 2f, grs * 1.5f);
                }

                if (saturn)
                {
                    // Front half of the rings passes in front of the planet.
                    GraphicsState front = g.Save();
                    g.TranslateTransform(px, py);
                    g.RotateTransform(-16f);
                    float rw = pr * 5.6f, rh = pr * 1.9f;
                    SaturnRingPen.Width = Math.Max(1f, pr * 0.62f);
                    SaturnThinPen.Width = Math.Max(1f, pr * 0.12f);
                    g.DrawArc(SaturnRingPen, -rw * 0.5f, -rh * 0.5f, rw, rh, 0f, 180f);
                    g.DrawArc(SaturnThinPen, -rw * 0.38f, -rh * 0.38f, rw * 0.76f, rh * 0.76f, 0f, 180f);
                    g.Restore(front);
                }

                if (i == 2)
                {
                    // Earth's moon on a small, faster orbit.
                    float ma = a * 2.6f + 1.2f;
                    float mr = pr * 2.35f;
                    float mx = px + (float)Math.Cos(ma) * mr;
                    float my = py + (float)Math.Sin(ma) * mr * 0.82f;
                    float ms = pr * 0.30f;
                    g.FillEllipse(MoonBrush, mx - ms, my - ms, ms * 2f, ms * 2f);
                }
            }
        }

        private static float Hash01(int i, int salt)
        {
            unchecked
            {
                uint x = (uint)(i * 374761393 + salt * 668265263);
                x ^= x >> 13;
                x *= 1274126177u;
                x ^= x >> 16;
                return (x & 0xFFFFFFu) / 16777215f;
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
