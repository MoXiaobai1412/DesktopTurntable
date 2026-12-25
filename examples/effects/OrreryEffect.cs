using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a living solar system — a glowing, granulated sun with
    /// slowly turning coronal streamers, all eight planets on tilted orbits, Saturn's
    /// banded rings, an asteroid belt, Earth's moon, a diagonal river of Milky Way dust
    /// and a twinkling star-filled sky.
    ///
    /// Quality is raised without large per-frame allocations: the planets and sun are
    /// baked once into tiny per-planet ARGB sprites, with procedural surface albedo,
    /// directional sun lighting, limb darkening, specular highlights and soft atmospheric
    /// limbs. Each planet's tiny pre-rotated copy is refreshed only when its lighting angle
    /// crosses a 2-degree step (the moon likewise), so ordinary frames just blit a small
    /// upright bitmap and reuse cached pens/brushes. There is no full-screen bitmap,
    /// per-pixel frame work or allocation in the steady-state render loop.
    /// </summary>
    public sealed class OrreryEffect : BackdropEffect
    {
        private const float OrbitTilt = 0.86f;
        private const int PlanetCount = 8;
        private const int HaloRings = 24;
        private const int TrailSteps = 12;
        private const int BeltCount = 170;
        private const int TwinkleCount = 32;
        private const float SunRadiusFactor = 0.030f;
        private const float SpriteExtent = 2.85f;
        // Light-direction quantization for the tiny pre-rotated sprites. Smaller steps mean
        // smoother terminator motion; 2 degrees still touches only a few scanlines at once.
        private const float RotationStepDeg = 2f;
        private const int MoonSlot = PlanetCount;

        // Local-space light direction: from the upper-left and slightly toward the viewer.
        private const float LightX = -0.84f;
        private const float LightY = -0.16f;
        private const float LightZ = 0.519f;
        // Normalized half vector between the light and view directions, for specular shading.
        private const float HalfX = -0.4817f;
        private const float HalfY = -0.0918f;
        private const float HalfZ = 0.8714f;
        private static readonly float LightAngleDeg = (float)(Math.Atan2(LightY, LightX) * 180.0 / Math.PI);

        // Orbit radii are fractions of min(width, height); speeds are radians per second.
        private static readonly float[] OrbitScale = new float[] { 0.088f, 0.126f, 0.168f, 0.210f, 0.272f, 0.332f, 0.386f, 0.432f };
        private static readonly float[] OrbitSpeed = new float[] { 0.42f, 0.30f, 0.205f, 0.135f, 0.075f, 0.052f, 0.036f, 0.027f };
        private static readonly float[] OrbitPhase = new float[] { 0.45f, 2.25f, 4.30f, 5.60f, 0.95f, 3.35f, 4.95f, 1.75f };
        private static readonly float[] BodyRadius = new float[] { 0.0062f, 0.0102f, 0.0108f, 0.0078f, 0.0220f, 0.0186f, 0.0126f, 0.0120f };
        // Mercury, Venus, Earth, Mars, Jupiter, Saturn, Uranus, Neptune.
        private static readonly Color[] PlanetColors = new Color[]
        {
            Color.FromArgb(212, 202, 189),
            Color.FromArgb(244, 205, 138),
            Color.FromArgb(74, 150, 226),
            Color.FromArgb(226, 112, 76),
            Color.FromArgb(222, 170, 118),
            Color.FromArgb(236, 214, 164),
            Color.FromArgb(144, 218, 230),
            Color.FromArgb(88, 126, 232)
        };
        private static readonly Color[] PlanetLights = new Color[]
        {
            Color.FromArgb(194, 202, 224),
            Color.FromArgb(255, 218, 146),
            Color.FromArgb(98, 174, 255),
            Color.FromArgb(255, 138, 94),
            Color.FromArgb(255, 212, 158),
            Color.FromArgb(255, 230, 174),
            Color.FromArgb(142, 226, 236),
            Color.FromArgb(102, 144, 250)
        };
        private static readonly float[] GlowStrength = new float[] { 0.10f, 0.22f, 0.24f, 0.15f, 0.15f, 0.17f, 0.22f, 0.25f };
        private static readonly float[] AmbientLevel = new float[] { 0.11f, 0.13f, 0.10f, 0.10f, 0.11f, 0.12f, 0.13f, 0.13f };
        private static readonly float[] SpecularStrength = new float[] { 0.10f, 0.12f, 0.46f, 0.09f, 0.15f, 0.12f, 0.24f, 0.20f };
        private static readonly float[] SpecularPower = new float[] { 14f, 24f, 70f, 16f, 22f, 18f, 34f, 30f };
        private static readonly float[] RimStrength = new float[] { 0.02f, 0.22f, 0.60f, 0.12f, 0.14f, 0.17f, 0.26f, 0.31f };

        private static readonly Pen[] TrailPens = new Pen[PlanetCount * TrailSteps];
        private static readonly SolidBrush[] HaloBrushes = new SolidBrush[HaloRings];
        private static readonly float[] HaloScales = new float[HaloRings];
        private static readonly SolidBrush[] TwinkleBrushes = new SolidBrush[4];
        private static readonly SolidBrush[] TwinkleHaloBrushes = new SolidBrush[4];
        private static readonly Pen[] TwinkleRayPens = new Pen[4];
        private static readonly SolidBrush[] BeltBrushes = new SolidBrush[3];
        private static readonly float[] BeltRadius = new float[BeltCount];
        private static readonly float[] BeltAngle = new float[BeltCount];
        private static readonly float[] BeltSize = new float[BeltCount];
        private static readonly float[] TwinkleX = new float[TwinkleCount];
        private static readonly float[] TwinkleY = new float[TwinkleCount];
        private static readonly float[] TwinklePhase = new float[TwinkleCount];
        private static readonly float[] TwinkleSpeed = new float[TwinkleCount];
        private static readonly float[] TwinkleSize = new float[TwinkleCount];

        private static readonly Pen[] RingPens = new Pen[7];
        private static readonly Pen[] RayPens = new Pen[4];
        private static readonly float[] RingRx = new float[] { 6.42f, 6.08f, 5.86f, 5.58f, 5.04f, 4.58f, 4.12f };
        private static readonly float[] RingRy = new float[] { 2.21f, 2.10f, 2.025f, 1.93f, 1.74f, 1.58f, 1.42f };
        private static readonly float[] RingWidth = new float[] { 0.06f, 0.19f, 0.065f, 0.30f, 0.28f, 0.24f, 0.14f };

        // Per-instance sprite caches: only a few hundred KB even on a 4K display.
        private readonly object _cacheLock = new object();
        private readonly Bitmap[] _planetSprites = new Bitmap[PlanetCount];
        private readonly Bitmap[] _rotatedSprites = new Bitmap[PlanetCount + 1];
        private readonly float[] _rotatedDegrees = new float[PlanetCount + 1];
        private Bitmap _moonSprite;
        private Bitmap _sunSprite;
        private readonly Bitmap[] _coronaSprites = new Bitmap[CoronaShapes];
        private float _cacheMinSide = -1f;

        static OrreryEffect()
        {
            for (int i = 0; i < PlanetCount; i++)
            {
                Color c = PlanetColors[i];
                int tr = Math.Min(255, c.R + 22);
                int tg = Math.Min(255, c.G + 22);
                int tb = Math.Min(255, c.B + 22);
                for (int j = 0; j < TrailSteps; j++)
                {
                    float f = (j + 1f) / TrailSteps;
                    Pen pen = new Pen(Color.FromArgb((int)(9 + 93 * f * f), tr, tg, tb), 1f);
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    TrailPens[i * TrailSteps + j] = pen;
                }
            }

            for (int i = 0; i < HaloRings; i++)
            {
                float f = i / (float)(HaloRings - 1);
                HaloScales[i] = 5.32f - 4.02f * f;
                HaloBrushes[i] = new SolidBrush(Color.FromArgb(3 + (int)(12 * f * f), 255, 205, 120));
            }

            int[] twinkleAlpha = new int[] { 28, 72, 124, 186 };
            int[] twinkleHaloAlpha = new int[] { 0, 10, 22, 38 };
            int[] twinkleRayAlpha = new int[] { 0, 36, 82, 140 };
            for (int i = 0; i < 4; i++)
            {
                TwinkleBrushes[i] = new SolidBrush(Color.FromArgb(twinkleAlpha[i], 218, 231, 255));
                TwinkleHaloBrushes[i] = new SolidBrush(Color.FromArgb(twinkleHaloAlpha[i], 190, 214, 255));
                Pen ray = new Pen(Color.FromArgb(twinkleRayAlpha[i], 208, 226, 255), 1f);
                ray.StartCap = LineCap.Round;
                ray.EndCap = LineCap.Round;
                TwinkleRayPens[i] = ray;
            }

            BeltBrushes[0] = new SolidBrush(Color.FromArgb(82, 142, 136, 128));
            BeltBrushes[1] = new SolidBrush(Color.FromArgb(128, 184, 174, 158));
            BeltBrushes[2] = new SolidBrush(Color.FromArgb(165, 214, 200, 176));

            for (int i = 0; i < BeltCount; i++)
            {
                BeltRadius[i] = 0.226f + 0.036f * Hash01(i, 11);
                BeltAngle[i] = Hash01(i, 12) * 6.2831853f;
                BeltSize[i] = 0.50f + 1.28f * Hash01(i, 13);
            }
            for (int i = 0; i < TwinkleCount; i++)
            {
                TwinkleX[i] = Hash01(i + 400, 21);
                TwinkleY[i] = Hash01(i + 400, 22);
                TwinkleSize[i] = 0.9f + 1.55f * Hash01(i + 400, 23);
                TwinklePhase[i] = Hash01(i + 400, 25) * 6.2831853f;
                TwinkleSpeed[i] = 0.6f + 1.6f * Hash01(i + 400, 24);
            }

            RingPens[0] = new Pen(Color.FromArgb(72, 238, 230, 212), 1f);
            RingPens[1] = new Pen(Color.FromArgb(105, 222, 204, 166), 1f);
            RingPens[2] = new Pen(Color.FromArgb(54, 230, 216, 188), 1f);
            RingPens[3] = new Pen(Color.FromArgb(178, 248, 226, 176), 1f);
            RingPens[4] = new Pen(Color.FromArgb(150, 224, 196, 140), 1f);
            RingPens[5] = new Pen(Color.FromArgb(62, 196, 178, 150), 1f);
            RingPens[6] = new Pen(Color.FromArgb(38, 180, 170, 160), 1f);
            for (int i = 0; i < RingPens.Length; i++)
            {
                RingPens[i].StartCap = LineCap.Round;
                RingPens[i].EndCap = LineCap.Round;
            }
            for (int i = 0; i < RayPens.Length; i++)
            {
                // Dedicated warm-gold streamer pens (never borrow the planets' trail pens).
                RayPens[i] = new Pen(Color.FromArgb(24 + i * 18, 255, 202 + i * 4, 118 + i * 6), 1f);
                RayPens[i].StartCap = LineCap.Round;
                RayPens[i].EndCap = LineCap.Round;
            }
        }

        public override string Id { get { return "example-orrery"; } }
        public override string DisplayName { get { return "太阳系仪"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float cx = HasOrigin ? OriginX : w * 0.5f;
            float cy = HasOrigin ? OriginY : h * 0.5f;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            EnsureCaches(min);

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
            DrawGlow(g, w * 0.58f, h * 0.39f, min * 0.24f, Color.FromArgb(15, 108, 144, 204));
            DrawGlow(g, w * 0.39f, h * 0.57f, min * 0.20f, Color.FromArgb(12, 176, 124, 176));

            // Rich deterministic starfield (painted once into the cached static layer).
            using (SolidBrush star = new SolidBrush(Color.White))
            {
                for (int i = 0; i < 520; i++)
                {
                    float x = Hash01(i, 31) * w;
                    float y = Hash01(i, 32) * h;
                    float mag = Hash01(i, 33);
                    float r = (0.36f + 1.55f * mag * mag) * dpi;
                    int alpha = 60 + (int)(175 * Hash01(i, 34));
                    int kind = i % 4;
                    if (kind == 0) star.Color = Color.FromArgb(alpha, 232, 238, 255);
                    else if (kind == 1) star.Color = Color.FromArgb(alpha, 164, 198, 255);
                    else if (kind == 2) star.Color = Color.FromArgb(alpha, 255, 226, 190);
                    else star.Color = Color.FromArgb(alpha, 214, 224, 255);
                    g.FillEllipse(star, x - r, y - r, r * 2f, r * 2f);
                    if (mag > 0.93f && i % 7 == 0)
                    {
                        star.Color = Color.FromArgb(18, 180, 206, 255);
                        g.FillEllipse(star, x - r * 3.4f, y - r * 3.4f, r * 6.8f, r * 6.8f);
                    }
                }
                // A faint diagonal river of Milky Way dust and fine stars.
                for (int i = 0; i < 260; i++)
                {
                    float u = Hash01(i, 51);
                    float bandCenter = h * (0.68f - 0.38f * u);
                    float spread = Hash01(i, 52) + Hash01(i, 53) + Hash01(i, 54) - 1.5f;
                    float x = u * w + (Hash01(i, 57) - 0.5f) * w * 0.025f;
                    float y = bandCenter + spread * h * 0.105f;
                    if (x < 0f || x >= w || y < 0f || y >= h) continue;
                    float radius = (0.22f + 0.62f * Hash01(i, 55)) * dpi;
                    int alpha = 24 + (int)(70 * Hash01(i, 56));
                    if (i % 3 == 0) star.Color = Color.FromArgb(alpha + 20, 196, 214, 255);
                    else if (i % 3 == 1) star.Color = Color.FromArgb(alpha, 255, 230, 204);
                    else star.Color = Color.FromArgb(alpha, 224, 234, 255);
                    g.FillEllipse(star, x - radius, y - radius, radius * 2f, radius * 2f);
                }
            }

            // Orbit paths: faint glow plus a crisp hairline, shared by every planet.
            using (Pen orbitGlow = new Pen(Color.FromArgb(12, 100, 154, 245), Math.Max(1.5f, 2.6f * dpi)))
            using (Pen orbit = new Pen(Color.FromArgb(34, 150, 190, 245), Math.Max(1f, 1.0f * dpi)))
            {
                for (int i = 0; i < PlanetCount; i++)
                {
                    float rx = min * OrbitScale[i];
                    float ry = rx * OrbitTilt;
                    orbitGlow.Color = i >= 4 ? Color.FromArgb(12, 112, 164, 250) : Color.FromArgb(10, 100, 156, 232);
                    orbit.Color = i >= 4 ? Color.FromArgb(36, 150, 190, 245) : Color.FromArgb(28, 168, 200, 236);
                    g.DrawEllipse(orbitGlow, cx - rx, cy - ry, rx * 2f, ry * 2f);
                    g.DrawEllipse(orbit, cx - rx, cy - ry, rx * 2f, ry * 2f);
                }
            }

            // Broad warm corona behind the baked sun surface.
            float sunR = min * SunRadiusFactor;
            DrawGlow(g, cx, cy, sunR * 6.4f, Color.FromArgb(44, 255, 196, 104));
            DrawGlow(g, cx, cy, sunR * 3.7f, Color.FromArgb(64, 255, 208, 126));
            DrawCentered(g, _sunSprite, cx, cy);
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float cx = HasOrigin ? OriginX : w * 0.5f;
            float cy = HasOrigin ? OriginY : h * 0.5f;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            EnsureCaches(min);
            float t = (float)(seconds % 36000.0);
            if (t < 0f) t += 36000f;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1) Pulsing solar halo. The 24 nested translucent discs are composited once
            //    into five premultiplied pulse-shape sprites (the eight sine phases only
            //    contain five distinct radii). Frames pick the nearest phase and blit it
            //    1:1; scaled transparent DrawImage is a GDI+ slow path on 2K/4K canvases.
            float sunR = min * SunRadiusFactor;
            const double tau = Math.PI * 2.0;
            double haloPhase = ((seconds * 1.15) % tau + tau) % tau;
            int haloIndex = ((int)Math.Round(haloPhase / tau * CoronaPhases)) % CoronaPhases;
            Bitmap corona = _coronaSprites[CoronaShapeForPhase[haloIndex]];
            if (corona != null)
            {
                float chalf = (corona.Width - 1) * 0.5f;
                g.DrawImageUnscaled(corona, (int)Math.Round(cx - chalf), (int)Math.Round(cy - chalf));
            }

            // Slowly turning coronal streamers, drawn beneath the re-stamped crisp sun disc.
            for (int k = 0; k < 20; k++)
            {
                float wobble = 0.5f + 0.5f * (float)Math.Sin(t * (0.21f + 0.013f * (k % 5)) + k * 1.71f);
                float angle = k * 0.31415927f + t * 0.018f + 0.055f * (float)Math.Sin(t * 0.16f + k);
                float inner = sunR * (1.10f + 0.025f * wobble);
                float outer = sunR * (1.42f + 0.95f * wobble + ((k % 4 == 0) ? 0.48f : 0f));
                float ca = (float)Math.Cos(angle), sa = (float)Math.Sin(angle);
                int rayKind = k % 4;
                Pen ray = RayPens[rayKind];
                ray.Width = Math.Max(1f, (0.85f + rayKind * 0.58f) * dpi);
                g.DrawLine(ray, cx + ca * inner, cy + sa * inner, cx + ca * outer, cy + sa * outer);
            }
            DrawCentered(g, _sunSprite, cx, cy);

            // 2) Twinkling foreground stars, with soft halos and four-point sparkles at their peak.
            for (int i = 0; i < TwinkleCount; i++)
            {
                float tw = 0.5f + 0.5f * (float)Math.Sin(t * TwinkleSpeed[i] + TwinklePhase[i]);
                int level = (int)(tw * 3.999f);
                if (level < 0) level = 0;
                if (level > 3) level = 3;
                float r = TwinkleSize[i] * dpi;
                float sx = TwinkleX[i] * w;
                float sy = TwinkleY[i] * h;
                if (level > 0)
                {
                    float hr = r * 3.3f;
                    g.FillEllipse(TwinkleHaloBrushes[level], sx - hr, sy - hr, hr * 2f, hr * 2f);
                }
                g.FillEllipse(TwinkleBrushes[level], sx - r, sy - r, r * 2f, r * 2f);
                if (level >= 2)
                {
                    float len = r * (level == 2 ? 2.6f : 4.1f);
                    Pen ray = TwinkleRayPens[level];
                    ray.Width = Math.Max(1f, 0.9f * dpi);
                    g.DrawLine(ray, sx - len, sy, sx + len, sy);
                    g.DrawLine(ray, sx, sy - len, sx, sy + len);
                    if (level == 3 && (i & 1) == 0)
                    {
                        float d = len * 0.48f;
                        g.DrawLine(ray, sx - d, sy - d, sx + d, sy + d);
                        g.DrawLine(ray, sx - d, sy + d, sx + d, sy - d);
                    }
                }
            }

            // 3) Asteroid belt between Mars and Jupiter, with varied brightness and size.
            float beltSpin = t * 0.050f;
            for (int i = 0; i < BeltCount; i++)
            {
                float a = BeltAngle[i] + beltSpin;
                float rr = BeltRadius[i] * min;
                float bx = cx + (float)Math.Cos(a) * rr;
                float by = cy + (float)Math.Sin(a) * rr * OrbitTilt;
                float bs = BeltSize[i] * dpi;
                g.FillEllipse(BeltBrushes[i % 3], bx - bs, by - bs, bs * 2f, bs * 2f);
            }

            // 4) Planets from the outside in. Each is a tiny pre-shaded, textured sprite rotated
            //    so its baked directional light points back toward the sun.
            for (int i = PlanetCount - 1; i >= 0; i--)
            {
                float rx = min * OrbitScale[i];
                float ry = rx * OrbitTilt;
                float a = OrbitPhase[i] + t * OrbitSpeed[i];
                float pr = min * BodyRadius[i];

                for (int j = 0; j < TrailSteps; j++)
                {
                    float a1 = a - (j + 1) * 0.044f;
                    float a2 = a - j * 0.044f;
                    Pen pen = TrailPens[i * TrailSteps + j];
                    pen.Width = Math.Max(1f, (0.72f + 2.25f * (j + 1f) / TrailSteps) * dpi);
                    g.DrawLine(pen, cx + (float)Math.Cos(a1) * rx, cy + (float)Math.Sin(a1) * ry,
                        cx + (float)Math.Cos(a2) * rx, cy + (float)Math.Sin(a2) * ry);
                }

                float px = cx + (float)Math.Cos(a) * rx;
                float py = cy + (float)Math.Sin(a) * ry;

                if (i == 5) DrawSaturnRings(g, px, py, pr, true);
                DrawLitSprite(g, i, _planetSprites[i], px, py, cx, cy);
                if (i == 5) DrawSaturnRings(g, px, py, pr, false);

                if (i == 2)
                {
                    // Earth's cratered moon on a small, faster orbit.
                    float ma = a * 2.6f + 1.2f;
                    float mr = pr * 2.55f;
                    float mx = px + (float)Math.Cos(ma) * mr;
                    float my = py + (float)Math.Sin(ma) * mr * 0.82f;
                    DrawLitSprite(g, MoonSlot, _moonSprite, mx, my, cx, cy);
                }
            }
        }

        private void EnsureCaches(float minSide)
        {
            float key = Math.Max(1f, minSide);
            lock (_cacheLock)
            {
                if (_sunSprite != null && Math.Abs(_cacheMinSide - key) < 0.01f) return;
                DisposeCaches();
                for (int i = 0; i < PlanetCount; i++)
                    _planetSprites[i] = BuildPlanetSprite(i, key * BodyRadius[i]);
                _moonSprite = BuildMoonSprite(key * BodyRadius[2] * 0.32f);
                _sunSprite = BuildSunSprite(key * SunRadiusFactor);
                float[] pulseShapes = new float[] { 0f, 0.70710678f, 1f, -0.70710678f, -1f };
                for (int i = 0; i < CoronaShapes; i++)
                {
                    float pulse = 1f + 0.045f * pulseShapes[i];
                    _coronaSprites[i] = BuildCoronaSprite(key * SunRadiusFactor, pulse);
                }
                for (int i = 0; i < _rotatedDegrees.Length; i++) _rotatedDegrees[i] = float.NaN;
                _cacheMinSide = key;
            }
        }

        private void DisposeCaches()
        {
            for (int i = 0; i < PlanetCount; i++)
            {
                if (_planetSprites[i] != null) { _planetSprites[i].Dispose(); _planetSprites[i] = null; }
            }
            if (_moonSprite != null) { _moonSprite.Dispose(); _moonSprite = null; }
            if (_sunSprite != null) { _sunSprite.Dispose(); _sunSprite = null; }
            for (int i = 0; i < _coronaSprites.Length; i++)
            {
                if (_coronaSprites[i] != null) { _coronaSprites[i].Dispose(); _coronaSprites[i] = null; }
            }
            for (int i = 0; i < _rotatedSprites.Length; i++)
            {
                if (_rotatedSprites[i] != null) { _rotatedSprites[i].Dispose(); _rotatedSprites[i] = null; }
                _rotatedDegrees[i] = float.NaN;
            }
            _cacheMinSide = -1f;
        }

        private Bitmap GetRotatedSprite(int slot, Bitmap source, float rotationDeg)
        {
            float snapped = (float)Math.Round(rotationDeg / RotationStepDeg) * RotationStepDeg;
            Bitmap rotated = _rotatedSprites[slot];
            if (rotated == null || rotated.Width != source.Width || rotated.Height != source.Height)
            {
                if (rotated != null) rotated.Dispose();
                rotated = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
                _rotatedSprites[slot] = rotated;
                _rotatedDegrees[slot] = float.NaN;
            }
            if (float.IsNaN(_rotatedDegrees[slot]) || Math.Abs(_rotatedDegrees[slot] - snapped) > 0.01f)
            {
                float half = (source.Width - 1) * 0.5f;
                using (Graphics rg = Graphics.FromImage(rotated))
                {
                    rg.Clear(Color.FromArgb(0, 0, 0, 0));
                    rg.CompositingMode = CompositingMode.SourceCopy;
                    rg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    rg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    rg.SmoothingMode = SmoothingMode.AntiAlias;
                    rg.TranslateTransform(half, half);
                    rg.RotateTransform(snapped);
                    rg.DrawImage(source, -half, -half, source.Width, source.Height);
                }
                _rotatedDegrees[slot] = snapped;
            }
            return rotated;
        }

        private void DrawLitSprite(Graphics g, int slot, Bitmap sprite, float px, float py, float cx, float cy)
        {
            if (sprite == null) return;
            float half = (sprite.Width - 1) * 0.5f;
            float rotation = (float)(Math.Atan2(cy - py, cx - px) * 180.0 / Math.PI) - LightAngleDeg;
            Bitmap upright = GetRotatedSprite(slot, sprite, rotation);
            // Pre-rotated sprites are blitted 1:1. DrawImageUnscaled avoids the expensive
            // resampling path that made GDI+ consume ~4 ms/frame for just eight tiny planets.
            g.DrawImageUnscaled(upright, (int)Math.Round(px - half), (int)Math.Round(py - half));
        }

        private static void DrawCentered(Graphics g, Bitmap sprite, float px, float py)
        {
            if (sprite == null) return;
            float half = (sprite.Width - 1) * 0.5f;
            g.DrawImageUnscaled(sprite, (int)Math.Round(px - half), (int)Math.Round(py - half));
        }

        private static Bitmap BuildCoronaSprite(float sunRadius, float pulse)
        {
            // The baked disc radii range from 5.32*sunRadius inward. Keep two spare pixels
            // around the largest ring for antialiased edges and the 4.5% pulse expansion.
            // Every shape shares this size so per-frame DrawImageUnscaled is a pure 1:1
            // copy with no resampling (and the phase never changes apparent size).
            float baseOuter = sunRadius * 5.32f;
            int half = (int)Math.Ceiling(baseOuter * 1.045f) + 2;
            int size = half * 2 + 1;
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics cg = Graphics.FromImage(bmp))
            {
                cg.Clear(Color.FromArgb(0, 0, 0, 0));
                cg.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = 0; i < HaloRings; i++)
                {
                    float rr = sunRadius * HaloScales[i] * pulse;
                    cg.FillEllipse(HaloBrushes[i], half - rr, half - rr, rr * 2f, rr * 2f);
                }
            }
            return bmp;
        }

        private const int CoronaPhases = 8;
        private const int CoronaShapes = 5;
        private static readonly int[] CoronaShapeForPhase = new int[] { 0, 1, 2, 1, 0, 3, 4, 3 };

        private static void DrawSaturnRings(Graphics g, float px, float py, float pr, bool front)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(px, py);
            g.RotateTransform(-16f);
            for (int k = 0; k < RingPens.Length; k++)
            {
                Pen pen = RingPens[k];
                pen.Width = Math.Max(0.8f, pr * RingWidth[k]);
                float rw = pr * RingRx[k];
                float rh = pr * RingRy[k];
                g.DrawArc(pen, -rw * 0.5f, -rh * 0.5f, rw, rh, front ? 0f : 180f, 180f);
            }
            g.Restore(state);
        }

        private static Bitmap BuildPlanetSprite(int index, float radius)
        {
            int half = (int)Math.Ceiling(radius * SpriteExtent) + 1;
            int size = half * 2 + 1;
            int[] pixels = new int[size * size];
            float inv = 1f / radius;
            float glowMax = GlowStrength[index];
            Color glow = PlanetLights[index];
            float amb = AmbientLevel[index];
            float specStrength = SpecularStrength[index];
            float specPower = SpecularPower[index];
            float rimStrength = RimStrength[index];

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) * inv;
                float ny2 = ny * ny;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) * inv;
                    float d2 = nx * nx + ny2;
                    float dist = (float)Math.Sqrt(d2);
                    float bodyA = Clamp01((1f - dist) * radius + 0.5f);
                    if (bodyA <= 0f)
                    {
                        if (dist >= SpriteExtent) continue;
                        float gt = Clamp01((SpriteExtent - dist) / (SpriteExtent - 1f));
                        float ga = glowMax * (float)Math.Pow(gt, 2.6f);
                        if (ga < 0.002f) continue;
                        int gai = ToByte(ga * 255f);
                        int gr = ToByte(glow.R * ga);
                        int gg = ToByte(glow.G * ga);
                        int gb = ToByte(glow.B * ga);
                        pixels[y * size + x] = unchecked((gai << 24) | (gr << 16) | (gg << 8) | gb);
                        continue;
                    }

                    float nz = d2 >= 1f ? 0f : (float)Math.Sqrt(1f - d2);
                    float ndl = nx * LightX + ny * LightY + nz * LightZ;
                    float wrap = Clamp01((ndl + 0.10f) / 1.10f);
                    float lit = amb + (1f - amb) * (float)Math.Pow(wrap, 1.32f);
                    float limb = 0.68f + 0.32f * (float)Math.Pow(Math.Max(0f, nz), 0.58f);
                    float shade = lit * limb;

                    float tr, tg, tb;
                    SurfaceColor(index, nx, ny, out tr, out tg, out tb);
                    float r = tr * shade;
                    float gcol = tg * shade;
                    float b = tb * shade;

                    // Tinted atmospheric rim, brightest on the sun-lit limb.
                    if (rimStrength > 0.001f)
                    {
                        float rim = (float)Math.Pow(1f - nz, 3.4f) * rimStrength * Clamp01(0.30f + ndl * 0.85f);
                        r += glow.R * rim;
                        gcol += glow.G * rim;
                        b += glow.B * rim;
                    }

                    // A compact specular glint (bright oceans/cloud tops, subtle on rock and gas).
                    float ndh = nx * HalfX + ny * HalfY + nz * HalfZ;
                    if (ndh > 0f)
                    {
                        float spec = (float)Math.Pow(ndh, specPower) * specStrength;
                        r += 255f * spec;
                        gcol += 248f * spec;
                        b += 236f * spec;
                    }

                    float outA = bodyA;
                    float outR = r * bodyA;
                    float outG = gcol * bodyA;
                    float outB = b * bodyA;
                    if (dist > 0.985f && glowMax > 0.001f)
                    {
                        float gt = Clamp01((SpriteExtent - dist) / (SpriteExtent - 1f));
                        float ga = glowMax * (float)Math.Pow(gt, 2.6f) * (1f - bodyA);
                        outA += ga;
                        outR += glow.R * ga;
                        outG += glow.G * ga;
                        outB += glow.B * ga;
                    }
                    int ai = ToByte(outA * 255f);
                    int ri = ToByte(outR);
                    int gi = ToByte(outG);
                    int bi = ToByte(outB);
                    pixels[y * size + x] = unchecked((ai << 24) | (ri << 16) | (gi << 8) | bi);
                }
            }

            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            WritePixels(bmp, pixels, size);
            return bmp;
        }

        private static Bitmap BuildMoonSprite(float radius)
        {
            const float extent = 2.65f;
            const float moonGlow = 0.20f;
            int half = (int)Math.Ceiling(radius * extent) + 1;
            int size = half * 2 + 1;
            int[] pixels = new int[size * size];
            float inv = 1f / radius;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) * inv;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) * inv;
                    float d2 = nx * nx + ny * ny;
                    float dist = (float)Math.Sqrt(d2);
                    float bodyA = Clamp01((1f - dist) * radius + 0.5f);
                    if (bodyA <= 0f)
                    {
                        if (dist >= extent) continue;
                        float gt = Clamp01((extent - dist) / (extent - 1f));
                        float ga = moonGlow * (float)Math.Pow(gt, 2.5f);
                        int gai = ToByte(ga * 255f);
                        int gri = ToByte(190f * ga);
                        int ggi = ToByte(208f * ga);
                        int gbi = ToByte(246f * ga);
                        pixels[y * size + x] = unchecked((gai << 24) | (gri << 16) | (ggi << 8) | gbi);
                        continue;
                    }
                    float nz = d2 >= 1f ? 0f : (float)Math.Sqrt(1f - d2);
                    float ndl = nx * LightX + ny * LightY + nz * LightZ;
                    float lit = 0.065f + 0.935f * (float)Math.Pow(Clamp01((ndl + 0.08f) / 1.08f), 1.3f);
                    float alb = Fbm2(nx * 4.0f + 2.3f, ny * 4.0f - 1.1f, 201, 3);
                    float cr = Fbm2(nx * 10.5f + 0.7f, ny * 10.5f + 3.2f, 202, 2);
                    float v = 0.60f + 0.46f * alb + 0.24f * (cr - 0.5f);
                    float shade = lit * (0.68f + 0.32f * (float)Math.Pow(Math.Max(0f, nz), 0.55f)) * v;
                    float r = 238f * shade;
                    float gcol = 230f * shade;
                    float b = 218f * shade;
                    int ai = ToByte(bodyA * 255f);
                    float outA = bodyA;
                    float outR = r * bodyA, outG = gcol * bodyA, outB = b * bodyA;
                    if (dist > 0.985f)
                    {
                        float gt = Clamp01((extent - dist) / (extent - 1f));
                        float ga = moonGlow * (float)Math.Pow(gt, 2.5f) * (1f - bodyA);
                        outA += ga;
                        outR += 190f * ga;
                        outG += 208f * ga;
                        outB += 246f * ga;
                    }
                    pixels[y * size + x] = unchecked((ToByte(outA * 255f) << 24) | (ToByte(outR) << 16) | (ToByte(outG) << 8) | ToByte(outB));
                }
            }
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            WritePixels(bmp, pixels, size);
            return bmp;
        }

        private static Bitmap BuildSunSprite(float radius)
        {
            int half = (int)Math.Ceiling(radius * 1.10f) + 1;
            int size = half * 2 + 1;
            int[] pixels = new int[size * size];
            float inv = 1f / radius;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) * inv;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) * inv;
                    float d2 = nx * nx + ny * ny;
                    float dist = (float)Math.Sqrt(d2);
                    float cov = Clamp01((1f - dist) * radius + 0.5f);
                    if (cov <= 0f) continue;

                    float n1 = Fbm2(nx * 4.6f + 3.1f, ny * 4.6f - 1.7f, 71, 3);
                    float n2 = Fbm2(nx * 12.0f + ny * 3.4f, ny * 12.0f - nx * 2.6f, 72, 2);
                    float cells = 0.66f * n1 + 0.34f * n2;
                    float mott = 0.80f + 0.36f * cells + 0.04f * (float)Math.Sin(nx * 22f + ny * 18f + cells * 9f);

                    // White-gold core, amber mid zone, orange-red limb.
                    float cr, cg, cb;
                    if (dist < 0.58f)
                    {
                        float u = dist / 0.58f;
                        cr = Lerp(255f, 255f, u);
                        cg = Lerp(252f, 228f, u);
                        cb = Lerp(228f, 140f, u);
                    }
                    else
                    {
                        float u = (dist - 0.58f) / 0.42f;
                        cr = Lerp(255f, 255f, u);
                        cg = Lerp(228f, 158f, u);
                        cb = Lerp(140f, 44f, u);
                    }
                    float r = cr * mott;
                    float gcol = cg * mott;
                    float b = cb * mott;
                    float hot = Clamp01((cells - 0.56f) * 2.8f) * Clamp01(1f - dist * 0.45f);
                    r += (255f - r) * hot * 0.34f;
                    gcol += (246f - gcol) * hot * 0.34f;
                    b += (206f - b) * hot * 0.34f;
                    float outA = cov;
                    pixels[y * size + x] = unchecked((ToByte(outA * 255f) << 24) | (ToByte(r * cov) << 16) | (ToByte(gcol * cov) << 8) | ToByte(b * cov));
                }
            }
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            WritePixels(bmp, pixels, size);
            return bmp;
        }

        private static void WritePixels(Bitmap bmp, int[] pixels, int size)
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static void SurfaceColor(int index, float nx, float ny, out float r, out float g, out float b)
        {
            r = 180f; g = 180f; b = 180f;
            switch (index)
            {
                case 0: // Mercury: warm grey rock with darker maria and fine crater mottling.
                {
                    float m = Fbm2(nx * 3.2f + 1.4f, ny * 3.2f - 2.1f, 101, 3);
                    float cr = Fbm2(nx * 8.6f + 4.0f, ny * 8.6f - 1.3f, 102, 2);
                    float v = 0.70f + 0.42f * m + 0.20f * (cr - 0.5f);
                    r = 212f * v; g = 202f * v * (0.97f + 0.05f * cr); b = 189f * v * (0.95f + 0.08f * cr);
                    return;
                }
                case 1: // Venus: sweeping golden cloud bands.
                {
                    float wav = 0.075f * (float)Math.Sin(nx * 4.8f + ny * 7.7f) + 0.045f * (float)Math.Sin(nx * 9.1f - ny * 10.4f);
                    float band = (float)Math.Sin(ny * 15.5f + wav * 7f + 1.25f * (float)Math.Sin(ny * 5.2f + 0.6f));
                    float n = Fbm2(nx * 2.4f + wav * 2f, ny * 4.4f, 111, 3);
                    float t = Clamp01(0.53f + 0.26f * band + 0.36f * (n - 0.5f));
                    r = Lerp(208f, 253f, t); g = Lerp(160f, 231f, t); b = Lerp(92f, 174f, t);
                    return;
                }
                case 2: // Earth: deep oceans, evolving continents, cloud swirls and polar ice.
                {
                    float n1 = Fbm2(nx * 1.55f + 3.7f, ny * 1.95f + 1.1f, 121, 4);
                    float n2 = Fbm2(nx * 3.8f + 1.3f, ny * 4.4f - 2.2f, 122, 3);
                    float field = n1 * 0.72f + n2 * 0.28f;
                    float land = SmoothStep(0.53f, 0.59f, field);
                    float oceanR = Lerp(12f, 40f, n2), oceanG = Lerp(64f, 128f, n2), oceanB = Lerp(166f, 228f, n2);
                    float dry = Clamp01(0.25f + 0.55f * (n2 - 0.45f) + 0.30f * Math.Abs(ny));
                    float landR = Lerp(48f, 176f, dry), landG = Lerp(126f, 148f, dry), landB = Lerp(80f, 96f, dry);
                    r = Lerp(oceanR, landR, land); g = Lerp(oceanG, landG, land); b = Lerp(oceanB, landB, land);
                    float cloud = Fbm2(nx * 3.1f + 2.1f, ny * 4.0f - 1.3f, 123, 3);
                    float cl = SmoothStep(0.55f, 0.74f, cloud) * 0.72f;
                    r = Lerp(r, 246f, cl); g = Lerp(g, 249f, cl); b = Lerp(b, 252f, cl);
                    float ice = SmoothStep(0.80f, 0.92f, Math.Abs(ny) + 0.06f * (n2 - 0.5f) * 2f) * 0.90f;
                    r = Lerp(r, 232f, ice); g = Lerp(g, 243f, ice); b = Lerp(b, 252f, ice);
                    return;
                }
                case 3: // Mars: rust deserts, dark basalt patches and a small northern ice cap.
                {
                    float n = Fbm2(nx * 3.5f + 2.3f, ny * 4.1f - 1.7f, 131, 3);
                    float n2 = Fbm2(nx * 8.2f + 1.2f, ny * 8.8f + 2.6f, 132, 2);
                    float t = Clamp01(0.42f + 0.52f * n + 0.24f * (n2 - 0.5f));
                    r = Lerp(132f, 238f, t); g = Lerp(64f, 134f, t); b = Lerp(48f, 84f, t);
                    float cap = SmoothStep(0.79f, 0.94f, -ny + 0.06f * (n2 - 0.5f) * 2f) * 0.88f;
                    r = Lerp(r, 246f, cap); g = Lerp(g, 230f, cap); b = Lerp(b, 218f, cap);
                    return;
                }
                case 4: // Jupiter: turbulent cream zones, rust belts, polar haze and the Great Red Spot.
                {
                    float warp = 0.09f * (float)Math.Sin(nx * 4.2f + ny * 7.3f) + 0.045f * (float)Math.Sin(nx * 8.1f - ny * 11.2f);
                    float band = (float)Math.Sin((ny + warp) * 19.5f + 1.15f * (float)Math.Sin(ny * 8.4f + 0.4f));
                    float fine = (float)Math.Sin((ny - warp * 0.4f) * 43f + 0.85f * (float)Math.Sin(nx * 3.1f + ny * 5f));
                    float wisp = Fbm2(nx * 3.4f + (float)Math.Sin(ny * 9f) * 1.1f, ny * 9.5f, 141, 3);
                    float t = Clamp01(0.52f + 0.265f * band + 0.11f * fine + 0.24f * (wisp - 0.5f));
                    if (t < 0.5f)
                    {
                        float u = t * 2f;
                        r = Lerp(152f, 214f, u); g = Lerp(95f, 160f, u); b = Lerp(62f, 110f, u);
                    }
                    else
                    {
                        float u = (t - 0.5f) * 2f;
                        r = Lerp(214f, 248f, u); g = Lerp(160f, 225f, u); b = Lerp(110f, 187f, u);
                    }
                    float gx = (nx + 0.23f) / 0.255f;
                    float gy = (ny - 0.25f) / 0.15f;
                    float gd = (float)Math.Sqrt(gx * gx + gy * gy);
                    float spot = 1f - SmoothStep(0.55f, 1.0f, gd);
                    if (spot > 0.001f)
                    {
                        float swirl = 0.5f + 0.5f * (float)Math.Sin(gd * 10f + 0.4f);
                        float sr = Lerp(164f, 214f, swirl), sg = Lerp(78f, 118f, swirl), sb = Lerp(52f, 78f, swirl);
                        float a = spot * 0.86f;
                        r = Lerp(r, sr, a); g = Lerp(g, sg, a); b = Lerp(b, sb, a);
                    }
                    float polar = SmoothStep(0.78f, 0.98f, Math.Abs(ny)) * 0.20f;
                    r = Lerp(r, 126f, polar); g = Lerp(g, 134f, polar); b = Lerp(b, 152f, polar);
                    return;
                }
                case 5: // Saturn: buttery pastel bands with cool polar shading.
                {
                    float warp = 0.055f * (float)Math.Sin(nx * 3.5f + ny * 5.1f);
                    float band = (float)Math.Sin((ny + warp) * 13.5f + 1.05f * (float)Math.Sin(ny * 5.4f + 0.2f));
                    float fine = (float)Math.Sin(ny * 35f + nx * 1.2f + warp * 15f);
                    float haze = Fbm2(nx * 2.3f, ny * 5.2f, 151, 2);
                    float t = Clamp01(0.55f + 0.20f * band + 0.055f * fine + 0.26f * (haze - 0.5f));
                    r = Lerp(184f, 250f, t); g = Lerp(150f, 231f, t); b = Lerp(104f, 184f, t);
                    float polar = SmoothStep(0.78f, 0.98f, Math.Abs(ny)) * 0.26f;
                    r = Lerp(r, 146f, polar); g = Lerp(g, 160f, polar); b = Lerp(b, 170f, polar);
                    return;
                }
                case 6: // Uranus: tranquil ice giant with soft cyan methane bands and high wisps.
                {
                    float band = (float)Math.Sin(ny * 9.5f + 0.6f * (float)Math.Sin(nx * 2.2f + ny * 3.1f));
                    float wisp = Fbm2(nx * 2.4f, ny * 4.2f, 161, 3);
                    float t = Clamp01(0.55f + 0.09f * band + 0.22f * (wisp - 0.5f));
                    r = Lerp(118f, 184f, t); g = Lerp(204f, 242f, t); b = Lerp(220f, 244f, t);
                    float cloud = SmoothStep(0.68f, 0.82f, wisp) * 0.30f;
                    r = Lerp(r, 230f, cloud); g = Lerp(g, 250f, cloud); b = Lerp(b, 250f, cloud);
                    return;
                }
                default: // Neptune: deep cobalt, dark storm, bright methane cirrus streaks.
                {
                    float warp = 0.05f * (float)Math.Sin(nx * 3.2f + ny * 5f);
                    float band = (float)Math.Sin((ny + warp) * 12f + 0.9f * (float)Math.Sin(nx * 2.3f - ny * 4f));
                    float wisp = Fbm2(nx * 2.8f, ny * 5.5f, 171, 3);
                    float t = Clamp01(0.52f + 0.16f * band + 0.22f * (wisp - 0.5f));
                    r = Lerp(32f, 104f, t); g = Lerp(80f, 154f, t); b = Lerp(198f, 247f, t);
                    float sx = (nx + 0.22f) / 0.24f;
                    float sy = (ny - 0.10f) / 0.13f;
                    float storm = 1f - SmoothStep(0.55f, 1.0f, (float)Math.Sqrt(sx * sx + sy * sy));
                    if (storm > 0f)
                    {
                        float a = storm * 0.58f;
                        r = Lerp(r, 18f, a); g = Lerp(g, 44f, a); b = Lerp(b, 138f, a);
                    }
                    float streakY = ny + 0.34f + 0.06f * (float)Math.Sin(nx * 4f);
                    float streak = Clamp01(1f - Math.Abs(streakY) / 0.04f) * 0.26f;
                    r = Lerp(r, 225f, streak); g = Lerp(g, 240f, streak); b = Lerp(b, 255f, streak);
                    return;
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

        private static float Noise2(float x, float y, int seed)
        {
            int ix = (int)Math.Floor(x);
            int iy = (int)Math.Floor(y);
            float fx = x - ix;
            float fy = y - iy;
            float u = fx * fx * (3f - 2f * fx);
            float v = fy * fy * (3f - 2f * fy);
            int salt = (seed & 0xFFFF) * 2 + 1;
            float a = Hash01(ix, iy + salt);
            float b = Hash01(ix + 1, iy + salt);
            float c = Hash01(ix, iy + 1 + salt);
            float d = Hash01(ix + 1, iy + 1 + salt);
            return Lerp(Lerp(a, b, u), Lerp(c, d, u), v);
        }

        private static float Fbm2(float x, float y, int seed, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Noise2(x, y, seed + o * 37);
                norm += amp;
                x = x * 2.03f + 17.1f;
                y = y * 2.03f - 9.2f;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static int ToByte(float v)
        {
            int i = (int)(v + 0.5f);
            if (i < 0) return 0;
            if (i > 255) return 255;
            return i;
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
