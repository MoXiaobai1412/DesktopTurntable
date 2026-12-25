using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a luminous barred spiral galaxy floating in deep space.
    /// The galaxy itself is rasterised once into a compact premultiplied sprite using a
    /// procedural density model (logarithmic spiral arms, dust noise, HII knots and a warm
    /// bulge). It is deliberately cached by the plugin rather than painted per frame.
    /// PaintFrame only layers a few hundred vector stars and two small breathing glows.
    /// The galaxy follows the long-press position, falling back to the screen centre.
    /// </summary>
    public sealed class GalaxyEffect : BackdropEffect
    {
        private const int OrbitStarCount = 172;
        private const int TwinkleCount = 58;
        private const float TiltDegrees = -17f;
        private const float Projection = 0.60f;
        private const float SpiralStart = 0.085f;
        private const float SpiralWind = 0.238f;
        private const float InvWind = 4.2016807f;
        private const float ArmPhaseZero = 0.35f;
        private const float SpriteExtent = 1.24f;
        private const int SpriteSize = 896;
        private const int DustStarCount = 2300;
        private const int MaxOrbitStar = OrbitStarCount;

        private static readonly float[] ArmStart = new float[] { 0.35f, 1.9207963f, 3.4915927f, 5.062389f };
        private static readonly float[] ArmWeight = new float[] { 1.00f, 0.57f, 0.91f, 0.63f };

        private static readonly float[] OrbitRadius = new float[OrbitStarCount];
        private static readonly float[] OrbitAngle = new float[OrbitStarCount];
        private static readonly float[] OrbitSpeed = new float[OrbitStarCount];
        private static readonly float[] OrbitSize = new float[OrbitStarCount];
        private static readonly float[] OrbitAlpha = new float[OrbitStarCount];
        private static readonly float[] OrbitPhase = new float[OrbitStarCount];
        private static readonly int[] OrbitColor = new int[OrbitStarCount];

        private static readonly float[] DustX = new float[DustStarCount];
        private static readonly float[] DustY = new float[DustStarCount];
        private static readonly float[] DustSize = new float[DustStarCount];
        private static readonly int[] DustColor = new int[DustStarCount];

        private static readonly float[] FieldX = new float[TwinkleCount];
        private static readonly float[] FieldY = new float[TwinkleCount];
        private static readonly float[] FieldSize = new float[TwinkleCount];
        private static readonly float[] FieldBaseAlpha = new float[TwinkleCount];
        private static readonly float[] FieldSpeed = new float[TwinkleCount];
        private static readonly float[] FieldPhase = new float[TwinkleCount];
        private static readonly int[] FieldColor = new int[TwinkleCount];

        // Cool blue-white, lilac, rose and warm gold. The last colour is for the brightest stars.
        private static readonly Color[] StarPalette = new Color[]
        {
            Color.FromArgb(188, 214, 255), Color.FromArgb(214, 204, 255),
            Color.FromArgb(255, 196, 224), Color.FromArgb(255, 226, 178),
            Color.FromArgb(255, 250, 238)
        };
        private static readonly Color[] FieldPalette = new Color[]
        {
            Color.FromArgb(206, 220, 255), Color.FromArgb(224, 230, 255),
            Color.FromArgb(255, 216, 226), Color.FromArgb(255, 232, 188)
        };

        private Bitmap _galaxySprite;
        private SolidBrush _brush;
        private Pen _glintPen;

        static GalaxyEffect()
        {
            // Fine stellar dust following the four logarithmic arms. Tiny points are painted
            // as vectors after the soft sprite, which keeps them crisp at every resolution.
            for (int i = 0; i < DustStarCount; i++)
            {
                float pick = Hash01(i, 31);
                int arm = pick < 0.355f ? 0 : (pick < 0.50f ? 1 : (pick < 0.88f ? 2 : 3));
                float uRaw = Hash01(i, 32);
                float u = 0.035f + 0.93f * (float)Math.Pow(uRaw, 0.90f);
                float r = ArmRadius(u);
                float angle = ArmStart[arm] + u * (float)(Math.Log(1.0 / SpiralStart) * InvWind);
                // The outer arms become a little broader and more diffuse.
                float spread = 0.018f + 0.080f * u;
                angle += (Hash01(i, 33) + Hash01(i, 34) - 1f) * spread;
                r *= 1f + (Hash01(i, 35) + Hash01(i, 36) - 1f) * (0.028f + 0.065f * u);
                if (r > 1.04f) r = 1.04f - Hash01(i, 39) * 0.08f;
                DustX[i] = r * (float)Math.Cos(angle);
                DustY[i] = r * (float)Math.Sin(angle);
                float sizeRoll = Hash01(i, 37);
                DustSize[i] = 0.56f + 1.75f * sizeRoll * sizeRoll * sizeRoll + (sizeRoll > 0.963f ? 1.0f : 0f);
                float pal = Hash01(i, 38);
                DustColor[i] = pal < 0.43f ? 0 : (pal < 0.61f ? 1 : (pal < 0.79f ? 2 : (pal < 0.92f ? 3 : 4)));
            }

            // Luminous stars that orbit at slightly different angular speeds.
            for (int i = 0; i < OrbitStarCount; i++)
            {
                float pick = Hash01(i, 67);
                int arm = pick < 0.30f ? 0 : (pick < 0.44f ? 1 : (pick < 0.84f ? 2 : 3));
                float u = 0.09f + 0.88f * (float)Math.Sqrt(Hash01(i, 68));
                float r = ArmRadius(u);
                float angle = ArmStart[arm] + u * (float)(Math.Log(1.0 / SpiralStart) * InvWind);
                angle += (Hash01(i, 69) + Hash01(i, 70) - 1f) * (0.055f + 0.075f * u);
                r *= 1f + (Hash01(i, 71) + Hash01(i, 72) - 1f) * (0.05f + 0.035f * u);
                if (r > 1.04f) r = 1.02f;
                OrbitRadius[i] = r;
                OrbitAngle[i] = angle;
                // A nearly flat rotation curve with a little inner shear and a gentle breathing sway.
                OrbitSpeed[i] = 0.058f - 0.032f * u + 0.010f * (Hash01(i, 73) - 0.5f);
                float big = Hash01(i, 74);
                OrbitSize[i] = (big > 0.92f ? 1.52f : 0.70f + 1.02f * big) * (0.86f + 0.36f * u);
                OrbitAlpha[i] = 108f + 146f * Hash01(i, 75);
                OrbitPhase[i] = Hash01(i, 76) * 6.2831853f;
                float pal = Hash01(i, 77);
                OrbitColor[i] = big > 0.925f ? 4 : (pal < 0.44f ? 0 : (pal < 0.62f ? 1 : (pal < 0.82f ? 2 : 3)));
            }

            // Distant field stars outside the bright disc.
            for (int i = 0; i < TwinkleCount; i++)
            {
                FieldX[i] = Hash01(i, 96);
                FieldY[i] = Hash01(i, 97);
                float roll = Hash01(i, 98);
                FieldSize[i] = 0.62f + 1.42f * roll * roll + (roll > 0.945f ? 0.9f : 0f);
                FieldBaseAlpha[i] = 52f + 142f * Hash01(i, 99);
                FieldSpeed[i] = 0.44f + 1.13f * Hash01(i, 100);
                FieldPhase[i] = Hash01(i, 101) * 6.2831853f;
                float pal = Hash01(i, 102);
                FieldColor[i] = pal < 0.55f ? 0 : (pal < 0.77f ? 1 : (pal < 0.90f ? 2 : 3));
            }
        }

        public override string Id { get { return "example-galaxy"; } }
        public override string DisplayName { get { return "银河"; } }
        public override bool Animated { get { return true; } }

        private static float ArmRadius(float u)
        {
            // u is arc length in radians along the logarithmic spiral from the inner start.
            return SpiralStart * (float)Math.Exp(u * (float)Math.Log(1.0 / SpiralStart));
        }

        // ---------------------------------------------------------------------------------
        // One-time procedural galaxy sprite
        // ---------------------------------------------------------------------------------

        private static Bitmap BuildGalaxySprite()
        {
            Bitmap bmp = new Bitmap(SpriteSize, SpriteSize, PixelFormat.Format32bppPArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, SpriteSize, SpriteSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            byte[] pixels = new byte[SpriteSize * SpriteSize * 4];
            try
            {
                for (int py = 0; py < SpriteSize; py++)
                {
                    float y = ((py + 0.5f) / SpriteSize * 2f - 1f) * SpriteExtent;
                    int row = py * SpriteSize * 4;
                    for (int px = 0; px < SpriteSize; px++)
                    {
                        float x = ((px + 0.5f) / SpriteSize * 2f - 1f) * SpriteExtent;
                        float r2 = x * x + y * y;
                        float r = (float)Math.Sqrt(r2);
                        if (r >= SpriteExtent - 0.006f) continue;
                        float er, eg, eb;
                        GalaxyPixel(x, y, r, out er, out eg, out eb);
                        // Adobe-style screen tone curve. Emission is additive: the sprite's
                        // alpha is its brightest channel, so dark space stays faintly visible
                        // through the outer arms and the bright core remains incandescent.
                        float cr = Tone(er), cg = Tone(eg), cb = Tone(eb);
                        int b = (int)(cb * 255f + 0.5f);
                        int g = (int)(cg * 255f + 0.5f);
                        int rr = (int)(cr * 255f + 0.5f);
                        if (rr > 255) rr = 255; if (g > 255) g = 255; if (b > 255) b = 255;
                        int a = Math.Max(rr, Math.Max(g, b));
                        if (a <= 0) continue;
                        int idx = row + px * 4;
                        // All colour channels are <= alpha, which is exactly premultiplied ARGB.
                        pixels[idx] = (byte)b;
                        pixels[idx + 1] = (byte)g;
                        pixels[idx + 2] = (byte)rr;
                        pixels[idx + 3] = (byte)a;
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        private static void GalaxyPixel(float x, float y, float r, out float er, out float eg, out float eb)
        {
            // Two independent fractal fields: one bends and breaks up the arms, the other
            // sprinkles star-forming knots through them.
            float n1 = Fbm(x * 3.1f + 1.7f, y * 3.1f - 2.2f, 11, 4);
            float n2 = Fbm(x * 7.3f - 4.0f, y * 7.3f + 3.3f, 37, 3);
            float n3 = Fbm(x * 17f + 8.1f, y * 17f - 1.4f, 71, 3);
            // fBm clusters tightly around its mean. Expand the useful range so the arm
            // contains real bright cloud banks, dark gaps, blue clusters and pink knots.
            float m1 = Clamp01((n1 - 0.27f) * 2.17f);
            float m2 = Clamp01((n2 - 0.27f) * 2.17f);
            float m3 = Clamp01((n3 - 0.29f) * 2.25f);

            float theta = (float)Math.Atan2(y, x);
            float lr = (float)Math.Log(Math.Max(r, 0.024f) / SpiralStart);
            // A little angular and radial perturbation makes the arms flutter organically.
            float phi = theta - lr * InvWind - ArmPhaseZero + (n1 - 0.5f) * 0.29f + (n2 - 0.5f) * 0.105f;
            float c2 = (float)Math.Cos(2f * phi);
            float inMajor = Math.Max(0f, c2);
            float inMinor = Math.Max(0f, -c2);

            float innerFade = Smooth(0.055f, 0.19f, r);
            float outerFade = 1f - Smooth(0.72f, 1.10f, r);
            float env = innerFade * outerFade;

            // Broad misty ribbon plus a narrower, brighter luminous spine. The secondary
            // arm pair uses a colder colour and noticeably lower surface brightness.
            float broad = (float)Math.Pow(inMajor, 2.25f) * 1.05f + (float)Math.Pow(inMinor, 2.9f) * 0.265f;
            float ridge = (float)Math.Pow(inMajor, 7.5f) * (0.15f + 1.00f * m2 * m2) + (float)Math.Pow(inMinor, 10f) * 0.12f;
            float wisps = (float)Math.Pow(inMajor, 3.8f) * (float)Math.Pow(m3, 2.15f) * 0.58f;
            float mottled = 0.17f + 1.62f * m2 * m2;
            // Thin dust lanes spiral slightly inside the bright major arms, breaking the
            // smooth glow into clouds with dark channels between them.
            float laneArg = 2f * (phi + 0.065f + 0.022f * (n1 - 0.5f));
            float lane = (float)Math.Pow(Math.Max(0f, (float)Math.Cos(laneArg)), 3.2f);
            float arm = (broad + ridge + wisps) * env * (0.44f + 0.90f * m1) * mottled * 1.28f;
            arm *= 1f - 0.47f * lane * Smooth(0.075f, 0.24f, r);
            // Faint young blue clusters, picked out by the high-frequency field.
            float blueClusters = (float)Math.Pow(inMajor, 3.2f) * env * Math.Max(0f, m2 - 0.54f) * Math.Max(0f, m3 - 0.46f) * 2.55f;

            // Colours shift from a rose-violet core through amethyst to electric blue tips.
            float tr = Clamp01(r);
            float ar, ag, ab;
            if (tr < 0.30f)
            {
                float f = tr / 0.30f;
                ar = Lerp(1.00f, 0.65f, f); ag = Lerp(0.56f, 0.40f, f); ab = Lerp(0.68f, 1.00f, f);
            }
            else if (tr < 0.66f)
            {
                float f = (tr - 0.30f) / 0.36f;
                ar = Lerp(0.65f, 0.25f, f); ag = Lerp(0.40f, 0.43f, f); ab = Lerp(1.00f, 1.00f, f);
            }
            else
            {
                float f = Clamp01((tr - 0.66f) / 0.34f);
                ar = Lerp(0.25f, 0.16f, f); ag = Lerp(0.43f, 0.52f, f); ab = Lerp(1.00f, 0.94f, f);
            }
            float mr = 0.42f, mg = 0.39f, mb = 0.92f;
            float majorShare = broad * 1.46f / Math.Max(0.0001f, broad);
            float mainColorMix = (float)Math.Pow(inMajor, 1.95f) / Math.Max(0.0001f, (float)Math.Pow(inMajor, 1.95f) + (float)Math.Pow(inMinor, 2.55f) + 0.0001f);
            float colR = Lerp(mr, ar, mainColorMix), colG = Lerp(mg, ag, mainColorMix), colB = Lerp(mb, ab, mainColorMix);

            // Soft exponential stellar disc: thin in the gaps but never completely empty.
            float disc = (float)Math.Exp(-r / 0.37f) * (0.125f + 0.115f * m1) * innerFade * (1f - Smooth(0.82f, 1.16f, r));
            float dr = Lerp(0.44f, 0.23f, tr), dg = Lerp(0.26f, 0.26f, tr), db = Lerp(0.70f, 0.70f, tr);

            // Warm central bulge and its elongated bar.
            float bulge = (float)Math.Exp(-(r * r) / (0.105f * 0.105f)) * 3.35f
                        + (float)Math.Exp(-(r * r) / (0.205f * 0.205f)) * 1.08f;
            float bx = x * 0.9703f + y * 0.2419f; // rotate the bar slightly relative to the disk
            float by = -x * 0.2419f + y * 0.9703f;
            float bar = (float)Math.Exp(-((bx * bx) / (0.276f * 0.276f) + (by * by) / (0.090f * 0.090f))) * 1.18f;
            // A broad warm halo behind the bulge.
            float halo = (float)Math.Exp(-r / 0.185f) * 0.40f;
            float warmBlend = Clamp01(1f - r / 0.28f);

            er = arm * colR + disc * dr + (bulge + bar + halo)
               + blueClusters * 0.22f;
            eg = arm * colG + disc * dg + (bulge + bar + halo) * (0.63f + 0.20f * warmBlend)
               + blueClusters * 0.44f;
            eb = arm * colB + disc * db + (bulge + bar + halo) * (0.69f - 0.03f * warmBlend)
               + blueClusters * 0.96f;

            // Rose-coloured emission knots (HII regions) sit mostly on the major arms.
            float knotSeed = Math.Max(0f, m2 - 0.49f) * Math.Max(0f, m3 - 0.39f);
            float knots = knotSeed * env * ((float)Math.Pow(inMajor, 2.3f) * 3.0f + (float)Math.Pow(inMinor, 2.6f) * 0.85f);
            er += knots * 0.94f;
            eg += knots * 0.24f;
            eb += knots * 0.46f;

            // Gentle turquoise tint on the far outer rim, where young blue stars dominate.
            float rim = env * Smooth(0.60f, 0.96f, r) * (0.35f + 0.65f * inMajor) * (0.10f + 0.38f * m2);
            er += rim * 0.03f; eg += rim * 0.13f; eb += rim * 0.22f;

            // Soft fade at the edge of the sprite so its square boundary is never visible.
            float edge = 1f - Smooth(1.03f, SpriteExtent - 0.012f, r);
            er *= edge; eg *= edge; eb *= edge;
        }

        private static float Tone(float emission)
        {
            if (emission <= 0f) return 0f;
            return 1f - (float)Math.Exp(-emission * 1.32f);
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash2(ix, iy, seed), b = Hash2(ix + 1, iy, seed);
            float c = Hash2(ix, iy + 1, seed), d = Hash2(ix + 1, iy + 1, seed);
            float top = a + (b - a) * fx;
            float bottom = c + (d - c) * fx;
            return top + (bottom - top) * fy;
        }

        private static float Fbm(float x, float y, int seed, int octaves)
        {
            float total = 0f, amp = 0.52f, norm = 0f, fx = x, fy = y;
            for (int i = 0; i < octaves; i++)
            {
                total += ValueNoise(fx, fy, seed + i * 23) * amp;
                norm += amp;
                fx = fx * 2.07f + 13.1f;
                fy = fy * 2.07f - 7.7f;
                amp *= 0.5f;
            }
            return total / norm;
        }

        private static float Hash2(int x, int y, int seed)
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
        // Cached static layer
        // ---------------------------------------------------------------------------------

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            float w = bounds.Width, h = bounds.Height;
            float x = bounds.X, y = bounds.Y;
            float min = Math.Min(w, h);
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float cx = HasOrigin ? OriginX : x + w * 0.5f;
            float cy = HasOrigin ? OriginY : y + h * 0.5f;
            float R = min * 0.435f;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // Default source-over avoids gamma-fringed edges when the additive PArgb sprite
            // is filtered. HighQuality compositing produced a bright halo around the galaxy.
            g.CompositingQuality = CompositingQuality.Default;

            // Always cover the whole target with an opaque deep-space canvas.
            using (LinearGradientBrush sky = new LinearGradientBrush(
                new RectangleF(x, y, w, h + 1f), Color.FromArgb(255, 4, 7, 22), Color.FromArgb(255, 12, 8, 28), 58f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.40f, 0.72f, 1f };
                blend.Colors = new Color[] {
                    Color.FromArgb(255, 3, 6, 19), Color.FromArgb(255, 6, 8, 26),
                    Color.FromArgb(255, 14, 8, 30), Color.FromArgb(255, 5, 9, 24) };
                sky.InterpolationColors = blend;
                g.FillRectangle(sky, x, y, w, h + 1f);
            }

            // Smooth radial interstellar clouds, painted once. PathGradientBrush is too
            // expensive per frame, but here it is ideal for large, band-free atmospheric dust.
            DrawGlow(g, x + w * 0.13f, y + h * 0.22f, min * 0.57f, min * 0.43f, Color.FromArgb(58, 29, 50, 152));
            DrawGlow(g, x + w * 0.88f, y + h * 0.82f, min * 0.57f, min * 0.44f, Color.FromArgb(48, 106, 35, 139));
            DrawGlow(g, x + w * 0.78f, y + h * 0.13f, min * 0.33f, min * 0.26f, Color.FromArgb(28, 26, 100, 144));
            DrawGlow(g, x + w * 0.18f, y + h * 0.86f, min * 0.32f, min * 0.28f, Color.FromArgb(24, 140, 46, 112));

            DrawFieldStars(g, bounds, dpi, false);

            if (_galaxySprite == null) _galaxySprite = BuildGalaxySprite();

            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(TiltDegrees);
                g.ScaleTransform(1f, Projection);
                // Bilinear avoids the ringing that GDI+ bicubic adds around bright
                // premultiplied stars and along the falloff of the filtered sprite.
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                float side = R * SpriteExtent * 2f;
                g.DrawImage(_galaxySprite, new RectangleF(-side * 0.5f, -side * 0.5f, side, side));

                // Fine foreground stars inside the disc. Their slightly squashed shapes are
                // caused by the same projected disk transform as the galaxy.
                using (SolidBrush dust = new SolidBrush(Color.Black))
                {
                    for (int i = 0; i < DustStarCount; i++)
                    {
                        float px = DustX[i] * R;
                        float py = DustY[i] * R;
                        float radius = DustSize[i] * dpi;
                        int alpha = 78 + (int)(168f * Hash01(i, 41));
                        Color c = StarPalette[DustColor[i]];
                        dust.Color = Color.FromArgb(alpha, c.R, c.G, c.B);
                        g.FillEllipse(dust, px - radius, py - radius, radius * 2f, radius * 2f);
                    }
                }
            }
            finally { g.Restore(state); }

            DrawFieldStars(g, bounds, dpi, true);
        }

        private static void DrawGlow(Graphics g, float cx, float cy, float rx, float ry, Color color)
        {
            // A tiny Gaussian falloff sprite stretched over a large area. Stretching this
            // 96 px premultiplied texture is band-free and much cheaper than a per-pixel
            // full-screen PathGradientBrush (whose interpolation can also band on GDI+).
            const int n = 144;
            using (Bitmap glow = new Bitmap(n, n, PixelFormat.Format32bppPArgb))
            {
                BitmapData d = glow.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                byte[] bytes = new byte[n * n * 4];
                try
                {
                    for (int py = 0; py < n; py++)
                    {
                        float y = (py + 0.5f) / n * 2f - 1f;
                        for (int px = 0; px < n; px++)
                        {
                            float x = (px + 0.5f) / n * 2f - 1f;
                            float rr = x * x + y * y;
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
                // Interpolate in premultiplied alpha through the whole tiny bitmap.
                System.Drawing.Imaging.ImageAttributes attrs = new System.Drawing.Imaging.ImageAttributes();
                try
                {
                    attrs.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                    g.DrawImage(glow, new Rectangle((int)Math.Round(cx - rx), (int)Math.Round(cy - ry),
                        (int)Math.Round(rx * 2f), (int)Math.Round(ry * 2f)),
                        0, 0, n, n, GraphicsUnit.Pixel, attrs);
                }
                finally { attrs.Dispose(); }
            }
        }

        private static void DrawFieldStars(Graphics g, Rectangle bounds, float dpi, bool foregroundOnly)
        {
            using (SolidBrush brush = new SolidBrush(Color.Black))
            {
                for (int i = 0; i < TwinkleCount; i++)
                {
                    bool foreground = (i % 5) == 0;
                    if (foreground != foregroundOnly) continue;
                    float px = bounds.X + bounds.Width * FieldX[i];
                    float py = bounds.Y + bounds.Height * FieldY[i];
                    float radius = FieldSize[i] * dpi;
                    Color c = FieldPalette[FieldColor[i]];
                    brush.Color = Color.FromArgb(foregroundOnly ? 150 : 108, c.R, c.G, c.B);
                    g.FillEllipse(brush, px - radius, py - radius, radius * 2f, radius * 2f);
                    if (FieldSize[i] > 2.0f)
                    {
                        brush.Color = Color.FromArgb(35, c.R, c.G, c.B);
                        g.FillEllipse(brush, px - radius * 2.2f, py - radius * 0.60f, radius * 4.4f, radius * 1.20f);
                        g.FillEllipse(brush, px - radius * 0.60f, py - radius * 2.2f, radius * 1.20f, radius * 4.4f);
                    }
                }
            }
        }

        // ---------------------------------------------------------------------------------
        // Cheap per-frame layer
        // ---------------------------------------------------------------------------------

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float x = bounds.X, y = bounds.Y;
            float min = Math.Min(w, h);
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float cx = HasOrigin ? OriginX : x + w * 0.5f;
            float cy = HasOrigin ? OriginY : y + h * 0.5f;
            float R = min * 0.435f;
            float t = (float)(seconds % 3600.0);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Twinkling distant suns. Everything is a function of absolute time.
            if (_brush == null) { _brush = new SolidBrush(Color.Black); _glintPen = new Pen(Color.Black, 1f); }
            for (int i = 0; i < TwinkleCount; i++)
            {
                float pulse = 0.5f + 0.5f * (float)Math.Sin(t * FieldSpeed[i] + FieldPhase[i]);
                int alpha = (int)(FieldBaseAlpha[i] * (0.26f + 0.74f * pulse * pulse));
                Color c = FieldPalette[FieldColor[i]];
                _brush.Color = Color.FromArgb(Math.Max(1, alpha), c.R, c.G, c.B);
                float px = x + w * FieldX[i];
                float py = y + h * FieldY[i];
                float radius = FieldSize[i] * dpi * (0.82f + 0.34f * pulse);
                g.FillEllipse(_brush, px - radius, py - radius, radius * 2f, radius * 2f);
                if (FieldSize[i] > 2.05f && pulse > 0.62f)
                {
                    float arm = radius * (2.6f + 2.3f * pulse);
                    _glintPen.Color = Color.FromArgb((int)(46f * pulse), c.R, c.G, c.B);
                    _glintPen.Width = Math.Max(0.72f, dpi * 0.72f);
                    g.DrawLine(_glintPen, px - arm, py, px + arm, py);
                    g.DrawLine(_glintPen, px, py - arm, px, py + arm);
                }
            }

            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(TiltDegrees);
                g.ScaleTransform(1f, Projection);

                // A slow, warm heartbeat from the supermassive core.
                float pulseCore = 0.5f + 0.5f * (float)Math.Sin(t * 0.92f);
                float haloR = R * (0.205f + 0.012f * pulseCore);
                _brush.Color = Color.FromArgb((int)(3f + 5f * pulseCore), 255, 191, 143);
                g.FillEllipse(_brush, -haloR * 1.15f, -haloR * 0.72f, haloR * 2.30f, haloR * 1.44f);
                float flareR = R * (0.054f + 0.004f * pulseCore);
                _brush.Color = Color.FromArgb((int)(19f + 24f * pulseCore), 255, 242, 207);
                g.FillEllipse(_brush, -flareR, -flareR * 0.64f, flareR * 2f, flareR * 1.28f);

                // Orbiting stars follow differential rotation in the projected disc.
                for (int i = 0; i < OrbitStarCount; i++)
                {
                    float r = OrbitRadius[i];
                    float ang = OrbitAngle[i] + t * OrbitSpeed[i];
                    float sway = 0.018f * (float)Math.Sin(t * 0.36f + OrbitPhase[i]);
                    float lx = R * r * (float)Math.Cos(ang + sway);
                    float ly = R * r * (float)Math.Sin(ang + sway);
                    float twinkle = 0.54f + 0.46f * (float)Math.Sin(t * (0.72f + 0.82f * Hash01(i, 81)) + OrbitPhase[i]);
                    int alpha = (int)(OrbitAlpha[i] * twinkle);
                    Color c = StarPalette[OrbitColor[i]];
                    float radius = OrbitSize[i] * dpi;
                    bool major = OrbitColor[i] == 4;
                    if (major)
                    {
                        _brush.Color = Color.FromArgb(Math.Max(1, alpha / 12), c.R, c.G, c.B);
                        g.FillEllipse(_brush, lx - radius * 2.8f, ly - radius * 2.8f, radius * 5.6f, radius * 5.6f);
                    }
                    _brush.Color = Color.FromArgb(Math.Max(1, Math.Min(255, alpha)), c.R, c.G, c.B);
                    g.FillEllipse(_brush, lx - radius, ly - radius, radius * 2f, radius * 2f);
                    if (major)
                    {
                        _brush.Color = Color.FromArgb(Math.Min(255, alpha), 255, 250, 239);
                        float small = radius * 0.42f;
                        g.FillEllipse(_brush, lx - small, ly - small, small * 2f, small * 2f);
                    }
                }
            }
            finally { g.Restore(state); }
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
