using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a black hole with a golden accretion disk and a gravitationally
    /// lensed photon halo. The heavy static emission is rendered once into a compact additive
    /// premultiplied sprite. Per frame, PaintFrame draws only thin orbiting plasma streaks,
    /// sparks and a softly pulsing photon ring using cached GDI+ pens.
    /// The event horizon follows the long-press position, falling back to screen centre.
    /// </summary>
    public sealed class BlackHoleEffect : BackdropEffect
    {
        private const float ShadowRadius = 0.335f;   // units of half the short screen side
        private const float DiskInner = 0.362f;
        private const float DiskOuter = 1.075f;
        private const float DiskProjection = 0.292f;
        private const float DiskTiltDegrees = -6.2f;
        private const float SpriteExtent = 1.38f;
        private const int SpriteSize = 1024;
        private const int FieldCount = 132;
        private const int StreakCount = 34;
        private const int SparkCount = 76;
        private const float TwoPi = 6.283185307f;

        private static readonly float TiltRad = DiskTiltDegrees * (float)Math.PI / 180f;
        private static readonly float CosTilt = (float)Math.Cos(TiltRad);
        private static readonly float SinTilt = (float)Math.Sin(TiltRad);

        private static readonly float[] FieldX = new float[FieldCount];
        private static readonly float[] FieldY = new float[FieldCount];
        private static readonly float[] FieldSize = new float[FieldCount];
        private static readonly float[] FieldAlpha = new float[FieldCount];
        private static readonly float[] FieldSpeed = new float[FieldCount];
        private static readonly float[] FieldPhase = new float[FieldCount];
        private static readonly int[] FieldColor = new int[FieldCount];

        private static readonly float[] StreakRadius = new float[StreakCount];
        private static readonly float[] StreakAngle = new float[StreakCount];
        private static readonly float[] StreakSpeed = new float[StreakCount];
        private static readonly float[] StreakSweep = new float[StreakCount];
        private static readonly float[] StreakWidth = new float[StreakCount];
        private static readonly float[] StreakBrightness = new float[StreakCount];
        private static readonly float[] StreakPhase = new float[StreakCount];
        private static readonly int[] StreakColor = new int[StreakCount];

        private static readonly float[] SparkRadius = new float[SparkCount];
        private static readonly float[] SparkAngle = new float[SparkCount];
        private static readonly float[] SparkSpeed = new float[SparkCount];
        private static readonly float[] SparkSize = new float[SparkCount];
        private static readonly float[] SparkAlpha = new float[SparkCount];
        private static readonly float[] SparkPhase = new float[SparkCount];
        private static readonly int[] SparkColor = new int[SparkCount];

        private static readonly Color[] FieldPalette = new Color[]
        {
            Color.FromArgb(196, 216, 255), Color.FromArgb(224, 231, 255),
            Color.FromArgb(255, 222, 229), Color.FromArgb(255, 235, 199)
        };
        private static readonly Color[] PlasmaPalette = new Color[]
        {
            Color.FromArgb(255, 247, 224), Color.FromArgb(255, 224, 162), Color.FromArgb(255, 193, 106),
            Color.FromArgb(255, 146, 74), Color.FromArgb(255, 112, 57), Color.FromArgb(255, 249, 237)
        };

        private Bitmap _holeSprite;
        private SolidBrush _brush;
        private Pen[] _streakPens;
        private Pen _haloPen;
        private Pen _photonPen;

        static BlackHoleEffect()
        {
            for (int i = 0; i < FieldCount; i++)
            {
                FieldX[i] = 0.06f + 0.88f * Hash01(i, 211);
                FieldY[i] = 0.055f + 0.89f * Hash01(i, 212);
                float roll = Hash01(i, 213);
                FieldSize[i] = 0.45f + 1.25f * roll * roll * roll * roll + (roll > 0.948f ? 0.72f : 0f);
                FieldAlpha[i] = 75f + 155f * Hash01(i, 214);
                FieldSpeed[i] = 0.36f + 0.9f * Hash01(i, 215);
                FieldPhase[i] = Hash01(i, 216) * TwoPi;
                float pal = Hash01(i, 217);
                FieldColor[i] = pal < 0.52f ? 0 : (pal < 0.78f ? 1 : (pal < 0.9f ? 2 : 3));
            }

            // Hot filaments in the front of the disk. Each is a short elliptical arc; its
            // angular speed falls with radius, creating believable differential rotation.
            for (int i = 0; i < StreakCount; i++)
            {
                float u = Hash01(i, 301);
                float r = DiskInner + 0.030f + u * (DiskOuter - DiskInner - 0.085f);
                StreakRadius[i] = r;
                StreakAngle[i] = Hash01(i, 302) * TwoPi;
                StreakSpeed[i] = 0.47f * (float)Math.Pow(DiskInner / r, 1.36f) * (0.80f + 0.40f * Hash01(i, 303));
                float big = Hash01(i, 304);
                StreakSweep[i] = 0.045f + 0.25f * big * big;
                StreakWidth[i] = (0.68f + 1.65f * Hash01(i, 305) * (0.55f + 0.45f * u)) * (1f - 0.25f * u);
                StreakBrightness[i] = 95f + 135f * Hash01(i, 306);
                StreakPhase[i] = Hash01(i, 307) * TwoPi;
                StreakColor[i] = Hash01(i, 308) < 0.28f ? 5 : (Hash01(i, 309) < 0.52f ? 0 : (Hash01(i, 310) < 0.76f ? 1 : (Hash01(i, 311) < 0.88f ? 2 : 3)));
            }

            for (int i = 0; i < SparkCount; i++)
            {
                float u = (float)Math.Pow(Hash01(i, 341), 1.22f);
                float r = DiskInner + 0.045f + u * (DiskOuter - DiskInner - 0.11f);
                SparkRadius[i] = r;
                SparkAngle[i] = Hash01(i, 342) * TwoPi;
                SparkSpeed[i] = 0.55f * (float)Math.Pow(DiskInner / r, 1.45f) * (0.75f + 0.50f * Hash01(i, 343));
                SparkSize[i] = (0.48f + 1.45f * Hash01(i, 344) * Hash01(i, 344)) * (1.05f - 0.24f * u);
                SparkAlpha[i] = 115f + 140f * Hash01(i, 345);
                SparkPhase[i] = Hash01(i, 346) * TwoPi;
                SparkColor[i] = Hash01(i, 347) < 0.30f ? 5 : (Hash01(i, 348) < 0.56f ? 0 : (Hash01(i, 349) < 0.80f ? 1 : 2));
            }
        }

        public override string Id { get { return "example-black-hole"; } }
        public override string DisplayName { get { return "黑洞"; } }
        public override bool Animated { get { return true; } }

        // ---------------------------------------------------------------------------------
        // Per-pixel optical model, baked once into the premultiplied sprite
        // ---------------------------------------------------------------------------------

        private static Bitmap BuildBlackHoleSprite()
        {
            Bitmap bmp = new Bitmap(SpriteSize, SpriteSize, PixelFormat.Format32bppPArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, SpriteSize, SpriteSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            byte[] pixels = new byte[SpriteSize * SpriteSize * 4];
            try
            {
                for (int py = 0; py < SpriteSize; py++)
                {
                    float sy = ((py + 0.5f) / SpriteSize * 2f - 1f) * SpriteExtent;
                    int row = py * SpriteSize * 4;
                    for (int px = 0; px < SpriteSize; px++)
                    {
                        float sx = ((px + 0.5f) / SpriteSize * 2f - 1f) * SpriteExtent;
                        float er, eg, eb, occlusion;
                        HolePixel(sx, sy, out er, out eg, out eb, out occlusion);
                        float cr = ToByteCurve(er), cg = ToByteCurve(eg), cb = ToByteCurve(eb);
                        // Quantize tiny deterministic dither to keep large amber gradients smooth.
                        float dith = (Hash01(py * 7919 + px, 421) - 0.5f) / 255f;
                        int r = (int)((cr + dith) * 255f + 0.5f);
                        int g = (int)((cg + dith) * 255f + 0.5f);
                        int b = (int)((cb + dith) * 255f + 0.5f);
                        if (r < 0) r = 0; if (g < 0) g = 0; if (b < 0) b = 0;
                        if (r > 255) r = 255; if (g > 255) g = 255; if (b > 255) b = 255;
                        float brightest = Math.Max(cr, Math.Max(cg, cb));
                        // A black occlusion layer (the event horizon) is composed underneath
                        // the additive emission. This lets the horizon cover background stars
                        // while foreground plasma and the photon ring still pass over it.
                        float alpha = occlusion + (1f - occlusion) * brightest;
                        int a = (int)(alpha * 255f + 0.5f);
                        if (a > 255) a = 255;
                        if (a <= 0 && r == 0 && g == 0 && b == 0) continue;
                        // Premultiplied colour: emission is already attenuated, alpha carries
                        // the occlusion. Guard against rounding making a channel exceed alpha.
                        if (r > a) r = a; if (g > a) g = a; if (b > a) b = a;
                        int idx = row + px * 4;
                        pixels[idx] = (byte)b;
                        pixels[idx + 1] = (byte)g;
                        pixels[idx + 2] = (byte)r;
                        pixels[idx + 3] = (byte)a;
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        private static void HolePixel(float x, float y, out float er, out float eg, out float eb, out float occlusion)
        {
            float R = (float)Math.Sqrt(x * x + y * y);
            float pixel = SpriteExtent * 2f / SpriteSize;
            float aa = pixel * 0.86f;
            // The event horizon's edge is antialiased analytically in the sprite.
            occlusion = 1f - Smooth(ShadowRadius - aa, ShadowRadius + aa, R);
            // Absorb the faint remainder of the software edge, then feather the outer sprite.
            occlusion *= 1f - Smooth(1.22f, SpriteExtent - 0.015f, R);
            er = eg = eb = 0f;

            // Tilted disk coordinates. dx points along the apparent major axis, dy > 0 is
            // the near/front half of the accretion flow.
            float dx = x * CosTilt + y * SinTilt;
            float dy = -x * SinTilt + y * CosTilt;
            float rd = (float)Math.Sqrt(dx * dx + (dy / DiskProjection) * (dy / DiskProjection));
            float angle = (float)Math.Atan2(dy / DiskProjection, dx);
            float t01 = angle / TwoPi + 0.5f;

            if (rd > DiskInner - 0.026f && rd < DiskOuter + 0.05f)
            {
                float radial = (rd - DiskInner) / (DiskOuter - DiskInner);
                if (radial < 0f) radial = 0f;
                if (radial > 1.24f) radial = 1.24f;
                float frontVisibility = dy >= 0f ? 1f : (1f - occlusion);
                if (frontVisibility > 0.0005f)
                {
                    float body = (float)Math.Pow(Math.Max(0f, 1f - radial), 1.07f);
                    float rise = Smooth(0f, 0.055f, radial);
                    float profile = body * rise;
                    if (radial > 1f) profile *= (float)Math.Exp(-(radial - 1f) * 19f);
                    if (profile > 0.0003f)
                    {
                        float m1 = MildNoise(t01, (float)Math.Log(Math.Max(rd, 0.03f)) * 8.5f, 6, 11, 4);
                        float m2 = MildNoise(t01, (float)Math.Log(Math.Max(rd, 0.03f)) * 23f, 11, 37, 3);
                        float m3 = PolarNoise(t01, (float)Math.Log(Math.Max(rd, 0.03f)) * 45f, 17, 71, 2);
                        float mm1 = Clamp01((m1 - 0.25f) * 2.0f);
                        float mm2 = Clamp01((m2 - 0.25f) * 2.0f);
                        float mm3 = Clamp01((m3 - 0.30f) * 2.2f);
                        // Broad convection cells + thinner sheared filaments. The valleys are
                        // deliberately dark; they give the plasma a turbulent, flowing look.
                        float turbulence = 0.19f + 1.05f * mm1 + 0.62f * mm2 * (0.50f + 0.50f * mm1);
                        float fineHot = (float)Math.Pow(Math.Max(0f, mm2 - 0.50f) * 2f, 2f) * 0.62f
                                      + (float)Math.Pow(Math.Max(0f, mm3 - 0.70f) * 3.3f, 2.0f) * 0.85f;
                        float side = 1f - 0.115f * dx + 0.055f * (float)Math.Sin(angle + 0.6f);
                        float I = profile * turbulence * side * 1.62f;

                        // Temperature falls from a white-gold inner rim through amber to a
                        // smoky copper outer edge. Hot filaments whiten locally.
                        float cr, cg, cb;
                        if (radial < 0.32f)
                        {
                            float f = radial / 0.32f;
                            cr = Lerp(1.00f, 1.00f, f); cg = Lerp(0.88f, 0.66f, f); cb = Lerp(0.64f, 0.25f, f);
                        }
                        else if (radial < 0.72f)
                        {
                            float f = (radial - 0.32f) / 0.40f;
                            cr = 1.00f; cg = Lerp(0.66f, 0.40f, f); cb = Lerp(0.25f, 0.085f, f);
                        }
                        else
                        {
                            float f = Clamp01((radial - 0.72f) / 0.32f);
                            cr = Lerp(1.00f, 0.80f, f); cg = Lerp(0.42f, 0.18f, f); cb = Lerp(0.10f, 0.035f, f);
                        }
                        float hot = (0.15f + fineHot) * profile * side * 1.35f;
                        er += frontVisibility * (I * cr + hot * 1.0f);
                        eg += frontVisibility * (I * cg + hot * 0.87f);
                        eb += frontVisibility * (I * cb + hot * 0.64f);
                    }
                }
            }

            // Lensed light from the far side of the disk bends over (and under) the horizon.
            // The upper crown is a bright warm ribbon whose apparent radius is ~1.34 rs.
            if (R > ShadowRadius * 0.997f && R < 1.22f)
            {
                float safeR = Math.Max(R, 0.001f);
                float topness = -y / safeR; // +1 at the top, -1 at the bottom
                float upperW = Smooth(-0.035f, 0.25f, topness);
                float lowerW = Smooth(0.02f, 0.40f, -topness) * (1f - upperW);
                float angleScreen = (float)Math.Atan2(y, x);
                float ts01 = angleScreen / TwoPi + 0.5f;
                float riseFromRing = Smooth(ShadowRadius * 0.997f, ShadowRadius * 1.085f, R);
                if (upperW > 0.0005f)
                {
                    float crown = ShadowRadius * 1.345f;
                    float delta = R - crown;
                    float sigma = delta < 0f ? 0.039f : 0.075f;
                    float band = (float)Math.Exp(-(delta * delta) / (2f * sigma * sigma));
                    float broad = (float)Math.Exp(-(delta * delta) / (2f * 0.115f * 0.115f));
                    float h1 = MildNoise(ts01, R * 16f, 12, 53, 3);
                    float h2 = PolarNoise(ts01, R * 42f, 19, 97, 2);
                    float hm1 = Clamp01((h1 - 0.25f) * 2.0f);
                    float hm2 = Clamp01((h2 - 0.26f) * 2.05f);
                    float shimmer = 0.48f + 0.86f * hm1 + 0.28f * hm2 * hm1;
                    // The brightest, whitest part hugs the inside of the arch.
                    float warm = Clamp01((R - ShadowRadius * 1.11f) / (ShadowRadius * 0.56f));
                    float cr = Lerp(1.00f, 1.00f, warm), cg = Lerp(0.84f, 0.56f, warm), cb = Lerp(0.57f, 0.21f, warm);
                    float haloI = upperW * riseFromRing * shimmer * (band * 1.58f + broad * 0.105f);
                    // Thin bright veins running along the lensed plasma.
                    float veins = (float)Math.Pow(Math.Max(0f, hm2 - 0.53f) * 2f, 2f) * upperW * riseFromRing * band;
                    er += haloI * cr + veins * 0.93f;
                    eg += haloI * cg + veins * 0.71f;
                    eb += haloI * cb + veins * 0.35f;
                }
                if (lowerW > 0.0005f)
                {
                    float lowR = ShadowRadius * 1.205f;
                    float d = (R - lowR) / 0.028f;
                    float band = (float)Math.Exp(-d * d * 0.5f);
                    float shimmer = 0.70f + 0.30f * MildNoise(ts01, R * 24f, 10, 193, 2);
                    float haloI = lowerW * riseFromRing * band * shimmer * 0.64f;
                    er += haloI * 1.00f; eg += haloI * 0.46f; eb += haloI * 0.17f;
                }
                // The photon ring: a nearly circular, extremely thin incandescent edge hugging
                // the event horizon. It is brightest on the lensed upper arc.
                float ringR = ShadowRadius * 1.036f;
                float ringD = (R - ringR) / 0.0105f;
                float photon = (float)Math.Exp(-ringD * ringD * 0.5f);
                float photonMod = 0.70f + 0.16f * topness + 0.12f * MildNoise(ts01, R * 38f, 8, 251, 2);
                float pI = photon * photonMod * 1.35f;
                er += pI * 1.00f; eg += pI * 0.83f; eb += pI * 0.55f;

                // Volumetric amber bloom around the whole hot region, fading long before the
                // square sprite boundary. No hard alpha edge is ever visible.
                float glowR = (float)Math.Exp(-Math.Max(0f, R - ShadowRadius) / 0.235f);
                float outerFade = 1f - Smooth(0.85f, 1.25f, R);
                float glow = glowR * outerFade * (0.082f + 0.030f * upperW);
                er += glow * 1.00f; eg += glow * 0.55f; eb += glow * 0.24f;
            }

            // A faint dust-red halo in the surrounding vacuum adds depth without turning the
            // space background grey. It is only a few 8-bit steps above black at its edge.
            float outerGlow = (float)Math.Exp(-Math.Max(0f, R - ShadowRadius) / 0.155f) * (1f - occlusion);
            er += outerGlow * 0.021f; eg += outerGlow * 0.010f; eb += outerGlow * 0.005f;

            float edge = 1f - Smooth(1.23f, SpriteExtent - 0.01f, R);
            er *= edge; eg *= edge; eb *= edge;
        }

        private static float ToByteCurve(float emission)
        {
            if (emission <= 0f) return 0f;
            return 1f - (float)Math.Exp(-emission * 0.86f);
        }

        // ---------------------------------------------------------------------------------
        // Periodic polar noise: x is periodic in whole revolutions, y is radial log-radius.
        // This produces convection cells and fine filaments that wrap seamlessly around the disk.
        // ---------------------------------------------------------------------------------

        private static float PolarNoise(float t01, float y, int period, int seed, int octaves)
        {
            float total = 0f, amp = 0.52f, norm = 0f, yy = y;
            int p = period;
            for (int o = 0; o < octaves; o++)
            {
                total += PeriodicValue(t01 * p, yy, p, seed + o * 29) * amp;
                norm += amp;
                p *= 2; yy = yy * 2.07f + 11.3f; amp *= 0.5f;
            }
            return total / norm;
        }

        private static float MildNoise(float t01, float y, int period, int seed, int octaves)
        {
            return PolarNoise(t01, y, period, seed, octaves);
        }

        private static float PeriodicValue(float x, float y, int period, int seed)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int x0 = ix % period; if (x0 < 0) x0 += period;
            int x1 = (x0 + 1) % period;
            float a = Hash2P(x0, iy, seed), b = Hash2P(x1, iy, seed);
            float c = Hash2P(x0, iy + 1, seed), d = Hash2P(x1, iy + 1, seed);
            float top = a + (b - a) * fx;
            float bottom = c + (d - c) * fx;
            return top + (bottom - top) * fy;
        }

        private static float Hash2P(int x, int y, int seed)
        {
            unchecked
            {
                uint v = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 1442695041u + 0x9e3779b9u;
                v = (v ^ (v >> 13)) * 1274126177u;
                v ^= v >> 16;
                return (v & 0x00FFFFFFu) / 16777215f;
            }
        }

        // ---------------------------------------------------------------------------------
        // Cached opaque background and additive black-hole sprite
        // ---------------------------------------------------------------------------------

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float w = bounds.Width, h = bounds.Height;
            float x = bounds.X, y = bounds.Y;
            float min = Math.Min(w, h);
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float cx = HasOrigin ? OriginX : x + w * 0.5f;
            float cy = HasOrigin ? OriginY : y + h * 0.5f;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // Keep default GDI+ source-over compositing here. HighQuality compositing
            // gamma-adjusts every sprite sample and visibly fringes this additive PArgb layer.
            g.CompositingQuality = CompositingQuality.Default;

            using (LinearGradientBrush sky = new LinearGradientBrush(
                new RectangleF(x, y, w, h + 1f), Color.FromArgb(255, 2, 4, 11), Color.FromArgb(255, 9, 6, 18), 62f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.45f, 0.77f, 1f };
                blend.Colors = new Color[] {
                    Color.FromArgb(255, 2, 3, 10), Color.FromArgb(255, 4, 6, 17),
                    Color.FromArgb(255, 10, 7, 19), Color.FromArgb(255, 3, 6, 15) };
                sky.InterpolationColors = blend;
                g.FillRectangle(sky, x, y, w, h + 1f);
            }

            // Sparse cold dust clouds. They stay deliberately understated so the amber
            // accretion flow is the only warm light in the scene.
            DrawGlow(g, x + w * 0.13f, y + h * 0.18f, min * 0.56f, min * 0.40f, Color.FromArgb(40, 27, 47, 138));
            DrawGlow(g, x + w * 0.88f, y + h * 0.85f, min * 0.58f, min * 0.43f, Color.FromArgb(32, 83, 34, 125));
            DrawGlow(g, x + w * 0.79f, y + h * 0.12f, min * 0.36f, min * 0.28f, Color.FromArgb(22, 20, 80, 134));
            DrawGlow(g, x + w * 0.21f, y + h * 0.89f, min * 0.37f, min * 0.30f, Color.FromArgb(16, 78, 27, 78));

            DrawFieldStars(g, bounds, dpi, false);
            DrawFieldStars(g, bounds, dpi, true);

            if (_holeSprite == null) _holeSprite = BuildBlackHoleSprite();
            GraphicsState state = g.Save();
            try
            {
                // Bilinear, not bicubic: GDI+ bicubic rings around the high-contrast
                // premultiplied alpha of the horizon and fringes the faint amber glow.
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float side = min * SpriteExtent;
                g.DrawImage(_holeSprite, new RectangleF(cx - side * 0.5f, cy - side * 0.5f, side, side));
            }
            finally { g.Restore(state); }

        }

        private static void DrawGlow(Graphics g, float cx, float cy, float rx, float ry, Color color)
        {
            const int n = 144;
            using (Bitmap glow = new Bitmap(n, n, PixelFormat.Format32bppPArgb))
            {
                BitmapData d = glow.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                byte[] bytes = new byte[n * n * 4];
                try
                {
                    for (int py = 0; py < n; py++)
                    {
                        float yy = (py + 0.5f) / n * 2f - 1f;
                        for (int px = 0; px < n; px++)
                        {
                            float xx = (px + 0.5f) / n * 2f - 1f;
                            float rr = xx * xx + yy * yy;
                            if (rr >= 1f) continue;
                            float soft = (1f - rr);
                            soft = soft * soft * (float)Math.Exp(-2.8f * rr);
                            int a = (int)(color.A * soft + 0.5f);
                            if (a <= 0) continue;
                            int idx = (py * n + px) * 4;
                            bytes[idx] = (byte)(color.B * a / 255);
                            bytes[idx + 1] = (byte)(color.G * a / 255);
                            bytes[idx + 2] = (byte)(color.R * a / 255);
                            bytes[idx + 3] = (byte)a;
                        }
                    }
                    Marshal.Copy(bytes, 0, d.Scan0, bytes.Length);
                }
                finally { glow.UnlockBits(d); }
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                ImageAttributes attrs = new ImageAttributes();
                try
                {
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(glow, new Rectangle((int)Math.Round(cx - rx), (int)Math.Round(cy - ry),
                        (int)Math.Round(rx * 2f), (int)Math.Round(ry * 2f)), 0, 0, n, n, GraphicsUnit.Pixel, attrs);
                }
                finally { attrs.Dispose(); }
            }
        }

        private static void DrawFieldStars(Graphics g, Rectangle bounds, float dpi, bool foregroundOnly)
        {
            using (SolidBrush brush = new SolidBrush(Color.Black))
            {
                for (int i = 0; i < FieldCount; i++)
                {
                    bool foreground = (i % 6) == 0;
                    if (foreground != foregroundOnly) continue;
                    float px = bounds.X + bounds.Width * FieldX[i];
                    float py = bounds.Y + bounds.Height * FieldY[i];
                    float radius = FieldSize[i] * dpi;
                    Color c = FieldPalette[FieldColor[i]];
                    brush.Color = Color.FromArgb(foregroundOnly ? 142 : 106, c.R, c.G, c.B);
                    g.FillEllipse(brush, px - radius, py - radius, radius * 2f, radius * 2f);
                    if (FieldSize[i] > 1.48f)
                    {
                        brush.Color = Color.FromArgb(28, c.R, c.G, c.B);
                        g.FillEllipse(brush, px - radius * 2.0f, py - radius * 0.52f, radius * 4.0f, radius * 1.04f);
                        g.FillEllipse(brush, px - radius * 0.52f, py - radius * 2.0f, radius * 1.04f, radius * 4.0f);
                    }
                }
            }
        }

        // ---------------------------------------------------------------------------------
        // Per-frame vector plasma layer (no allocation, no clearing)
        // ---------------------------------------------------------------------------------

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float x = bounds.X, y = bounds.Y;
            float min = Math.Min(w, h);
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float cx = HasOrigin ? OriginX : x + w * 0.5f;
            float cy = HasOrigin ? OriginY : y + h * 0.5f;
            float U = min * 0.5f;
            float t = (float)(seconds % 36000.0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (_brush == null)
            {
                _brush = new SolidBrush(Color.Black);
                _streakPens = new Pen[StreakCount];
                for (int i = 0; i < StreakCount; i++)
                {
                    _streakPens[i] = new Pen(Color.Black, 1f);
                    _streakPens[i].StartCap = LineCap.Round;
                    _streakPens[i].EndCap = LineCap.Round;
                    _streakPens[i].LineJoin = LineJoin.Round;
                }
                _haloPen = new Pen(Color.Black, 1f);
                _haloPen.StartCap = LineCap.Round; _haloPen.EndCap = LineCap.Round;
                _photonPen = new Pen(Color.Black, 1f);
            }

            // Twinkles are kept outside the lensing region; dynamic light must never appear
            // on top of the opaque event-horizon shadow.
            float safeRadius = U * 1.20f;
            for (int i = 0; i < FieldCount; i++)
            {
                float px = x + w * FieldX[i];
                float py = y + h * FieldY[i];
                float dxp = px - cx, dyp = py - cy;
                if (dxp * dxp + dyp * dyp < safeRadius * safeRadius) continue;
                float pulse = 0.5f + 0.5f * (float)Math.Sin(t * FieldSpeed[i] + FieldPhase[i]);
                int alpha = (int)(FieldAlpha[i] * (0.24f + 0.76f * pulse * pulse) * 0.82f);
                Color c = FieldPalette[FieldColor[i]];
                _brush.Color = Color.FromArgb(Math.Max(1, alpha), c.R, c.G, c.B);
                float radius = FieldSize[i] * dpi * (0.83f + 0.29f * pulse);
                g.FillEllipse(_brush, px - radius, py - radius, radius * 2f, radius * 2f);
                if (FieldSize[i] > 1.30f && pulse > 0.70f)
                {
                    float arm = radius * (2.1f + 1.7f * pulse);
                    _haloPen.Color = Color.FromArgb((int)(46f * pulse), c.R, c.G, c.B);
                    _haloPen.Width = Math.Max(0.70f, dpi * 0.70f);
                    g.DrawLine(_haloPen, px - arm, py, px + arm, py);
                    g.DrawLine(_haloPen, px, py - arm, px, py + arm);
                }
            }

            // Draw the moving plasma in the same tilted disk plane as the baked sprite.
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(DiskTiltDegrees);
                float q = DiskProjection;
                for (int i = 0; i < StreakCount; i++)
                {
                    float r = StreakRadius[i] * U;
                    float sweep = StreakSweep[i];
                    float a = StreakAngle[i] + t * StreakSpeed[i];
                    float mid = a + sweep * 0.5f;
                    if ((float)Math.Sin(mid) <= 0.025f) continue; // only the near/front half overlays the sprite
                    float breath = 0.58f + 0.42f * (float)Math.Sin(t * (0.93f + Hash01(i, 313) * 0.80f) + StreakPhase[i]);
                    int alpha = (int)(StreakBrightness[i] * breath);
                    if (alpha < 3) continue; if (alpha > 235) alpha = 235;
                    Color c = PlasmaPalette[StreakColor[i]];
                    Pen p = _streakPens[i];
                    p.Color = Color.FromArgb(alpha, c.R, c.G, c.B);
                    p.Width = StreakWidth[i] * dpi;
                    float startDeg = a * 180f / (float)Math.PI;
                    float sweepDeg = sweep * 180f / (float)Math.PI;
                    RectangleF rf = new RectangleF(-r, -r * q, r * 2f, r * 2f * q);
                    g.DrawArc(p, rf, startDeg, sweepDeg);
                }

                // Glowing fireflies of infalling matter. Their tiny halos are translucent and
                // the bright cores stay small, so they read as sparks rather than bubbles.
                for (int i = 0; i < SparkCount; i++)
                {
                    float a = SparkAngle[i] + t * SparkSpeed[i];
                    float front = (float)Math.Sin(a);
                    if (front <= 0.035f) continue;
                    float r = SparkRadius[i] * U;
                    float px = r * (float)Math.Cos(a);
                    float py = r * q * front;
                    float tw = 0.50f + 0.50f * (float)Math.Sin(t * (1.3f + Hash01(i, 351) * 1.6f) + SparkPhase[i]);
                    int alpha = (int)(SparkAlpha[i] * tw * (0.68f + 0.32f * front));
                    Color c = PlasmaPalette[SparkColor[i]];
                    float radius = SparkSize[i] * dpi;
                    if (SparkSize[i] > 1.35f)
                    {
                        _brush.Color = Color.FromArgb(Math.Max(1, alpha / 6), c.R, c.G, c.B);
                        g.FillEllipse(_brush, px - radius * 2.9f, py - radius * 2.9f, radius * 5.8f, radius * 5.8f);
                    }
                    _brush.Color = Color.FromArgb(Math.Min(245, Math.Max(1, alpha)), c.R, c.G, c.B);
                    g.FillEllipse(_brush, px - radius, py - radius, radius * 2f, radius * 2f);
                }
            }
            finally { g.Restore(state); }

            // A gentle flicker travels along the lensed upper arch, and the razor-thin photon
            // ring breathes a little. These are translucent overlays only; the baked ring stays.
            float centerRingR = ShadowRadius * 1.036f * U;
            float breathe = 0.5f + 0.5f * (float)Math.Sin(t * 1.28f);
            _photonPen.Color = Color.FromArgb((int)(26f + 44f * breathe), 255, 224, 165);
            _photonPen.Width = Math.Max(0.85f, 1.05f * dpi);
            g.DrawEllipse(_photonPen, cx - centerRingR, cy - centerRingR, centerRingR * 2f, centerRingR * 2f);

            // Three slow, short highlights drifting around the crown. They fade with absolute
            // time and are subtle enough never to look like rigid rotating rings.
            float crownR = ShadowRadius * 1.325f * U;
            for (int i = 0; i < 4; i++)
            {
                float baseA = -2.62f + i * 0.56f + 0.125f * (float)Math.Sin(t * (0.21f + i * 0.035f) + i * 1.7f);
                float span = 0.20f + 0.10f * (float)Math.Sin(t * 0.28f + i * 1.3f);
                float cr = crownR * (1f + 0.018f * i - 0.016f);
                float alpha = 44f + 24f * (float)Math.Sin(t * (0.52f + i * 0.06f) + i * 2.11f);
                if (alpha < 4f) alpha = 4f;
                _haloPen.Color = Color.FromArgb((int)alpha, 255, 231, 184);
                _haloPen.Width = Math.Max(0.8f, dpi * (1.25f - i * 0.14f));
                g.DrawArc(_haloPen, new RectangleF(cx - cr, cy - cr, cr * 2f, cr * 2f),
                    baseA * 180f / (float)Math.PI, span * 180f / (float)Math.PI);
            }
        }

        private static float Smooth(float a, float b, float x)
        {
            if (a == b) return x < a ? 0f : 1f;
            float t = Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        private static float Lerp(float a, float b, float f) { return a + (b - a) * f; }
        private static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }

        private static float Hash01(int index, int salt)
        {
            unchecked
            {
                uint v = (uint)(index + 1) * 747796405u + (uint)salt * 2891336453u + 0x9e3779b9u;
                v = ((v >> (int)((v >> 28) + 4u)) ^ v) * 277803737u;
                v = (v >> 22) ^ v;
                return (v & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
