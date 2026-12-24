using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: slow, layered radial-gradient clouds and sparkling stars.
    /// PaintStatic fills the opaque base; PaintFrame draws only translucent overlays.
    ///
    /// Performance notes: GDI+ evaluates PathGradientBrush in software for every filled pixel,
    /// and a scaled DrawImage of an alpha bitmap is just as slow. The four coloured clouds are
    /// therefore baked once (per window size) into full-resolution premultiplied sprites with a
    /// direct pixel loop, and every frame they are blitted 1:1 with an unscaled DrawImage.
    /// The two original gradient passes (wide halo + brighter core) are folded into one radial
    /// alpha profile per sprite, and all per-star brushes are cached by alpha level, so
    /// PaintFrame allocates no GDI objects at all.
    /// </summary>
    public sealed class NebulaDriftEffect : BackdropEffect
    {
        private const int CloudCount = 4;
        private const int StarCount = 96;
        private const int StarAlphaStep = 8;
        private const int StarAlphaLevels = 256 / StarAlphaStep;

        // The inner "core" pass was originally drawn at 0.56 of the outer radius with twice the alpha.
        private const float CoreRadius = 0.56f;

        private static readonly int[] CloudR = new int[] { 84, 30, 228, 255 };
        private static readonly int[] CloudG = new int[] { 54, 124, 82, 166 };
        private static readonly int[] CloudB = new int[] { 210, 206, 150, 88 };
        private static readonly int[] CloudBaseAlpha = new int[] { 26, 22, 20, 18 };
        private static readonly float[] CloudRadiusScale = new float[] { 0.43f, 0.40f, 0.29f, 0.22f };

        private static readonly float[] StarX = new float[StarCount];
        private static readonly float[] StarY = new float[StarCount];
        private static readonly float[] StarBaseAlpha = new float[StarCount];
        private static readonly float[] StarTwinkleSpeed = new float[StarCount];
        private static readonly float[] StarPhase = new float[StarCount];
        private static readonly bool[] StarLarge = new bool[StarCount];
        private static readonly SolidBrush[] StarBrushes = new SolidBrush[StarAlphaLevels];

        // Baked full-resolution cloud sprites for the current window size (rebuilt when the size changes).
        private Bitmap[] _clouds;
        private int _cloudWidth;
        private int _cloudHeight;

        static NebulaDriftEffect()
        {
            for (int level = 0; level < StarAlphaLevels; level++)
                StarBrushes[level] = new SolidBrush(Color.FromArgb(level * StarAlphaStep, 224, 226, 255));

            for (int i = 0; i < StarCount; i++)
            {
                float rx = Hash(i * 7 + 1);
                float ry = Hash(i * 7 + 2);
                float rr = Hash(i * 7 + 3);
                // Bend the star band diagonally across the frame.
                StarX[i] = rx * 0.76f + ry * 0.24f;
                StarY[i] = 0.08f + ry * 0.86f;
                StarBaseAlpha[i] = 26f + 155f * rr;
                StarTwinkleSpeed[i] = 0.7f + rr * 1.5f;
                StarPhase[i] = rr * 19f;
                StarLarge[i] = rr > 0.90f;
            }
        }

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
            // Bake the cloud sprites here (once per size) so the first animated frame has no hitch.
            EnsureClouds(bounds.Width, bounds.Height);
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float t = (float)seconds;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float dpiSize = Math.Max(0.8f, dpi);

            Bitmap[] sprites = EnsureClouds(bounds.Width, bounds.Height);
            for (int i = 0; i < CloudCount; i++)
            {
                float cx, cy;
                CloudCenter(i, w, h, t, out cx, out cy);
                float r = min * CloudRadiusScale[i];
                if (r <= 1f) continue;
                Bitmap sprite = sprites[i];
                // Integer placement keeps DrawImage on its fast unscaled path. The clouds are so
                // soft and slow that sub-pixel snapping is not visible.
                int x = (int)Math.Round(cx - r);
                int y = (int)Math.Round(cy - r * 0.72f);
                g.DrawImage(sprite, x, y, sprite.Width, sprite.Height);
            }

            // A dust lane of stars with individual shimmer. Kept deterministic so frames remain coherent.
            // Alpha is quantised into 26 cached brushes so no brush is allocated per star or per frame.
            for (int i = 0; i < StarCount; i++)
            {
                float twinkle = 0.50f + 0.50f * Sin(t * StarTwinkleSpeed[i] + StarPhase[i]);
                int alpha = (int)(StarBaseAlpha[i] * twinkle);
                if (alpha < 0) alpha = 0;
                int level = alpha / StarAlphaStep;
                if (level >= StarAlphaLevels) level = StarAlphaLevels - 1;
                float x = w * StarX[i];
                float y = h * StarY[i];
                float size = (StarLarge[i] ? 1.8f : 0.95f) * dpiSize;
                g.FillEllipse(StarBrushes[level], x - size, y - size, size * 2f, size * 2f);
            }
        }

        /// <summary>Returns the cloud sprites for this window size, baking them on first use.</summary>
        private Bitmap[] EnsureClouds(int width, int height)
        {
            if (_clouds != null && _cloudWidth == width && _cloudHeight == height) return _clouds;
            DisposeClouds();
            if (width < 2 || height < 2) return new Bitmap[CloudCount];

            float min = Math.Min(width, height);
            Bitmap[] sprites = new Bitmap[CloudCount];
            for (int i = 0; i < CloudCount; i++)
            {
                float r = min * CloudRadiusScale[i];
                int sw = Math.Max(2, (int)Math.Round(r * 2f));
                int sh = Math.Max(2, (int)Math.Round(r * 1.44f));
                sprites[i] = CreateCloudSprite(sw, sh, Color.FromArgb(CloudR[i], CloudG[i], CloudB[i]), CloudBaseAlpha[i]);
            }
            _clouds = sprites;
            _cloudWidth = width;
            _cloudHeight = height;
            return sprites;
        }

        private void DisposeClouds()
        {
            if (_clouds != null)
            {
                for (int i = 0; i < _clouds.Length; i++)
                {
                    if (_clouds[i] != null) _clouds[i].Dispose();
                }
            }
            _clouds = null;
            _cloudWidth = 0;
            _cloudHeight = 0;
        }

        /// <summary>
        /// Bakes one soft elliptical cloud into a premultiplied 32bpp bitmap. The radial alpha profile
        /// reproduces the original two-pass PathGradientBrush: halo = A*(1-d) plus a brighter core of
        /// 2A*(1-d/0.56) inside 0.56, alpha-composited into a single sprite.
        /// </summary>
        private static Bitmap CreateCloudSprite(int width, int height, Color color, int baseAlpha)
        {
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int[] pixels = new int[width * height];
                float cx = (width - 1) * 0.5f;
                float cy = (height - 1) * 0.5f;
                float invX = 2f / width;
                float invY = 2f / height;
                int cr = color.R, cg = color.G, cb = color.B;
                for (int y = 0; y < height; y++)
                {
                    float ny = (y - cy) * invY;
                    float ny2 = ny * ny;
                    int row = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        float nx = (x - cx) * invX;
                        float d2 = nx * nx + ny2;
                        if (d2 >= 1f) continue;
                        float d = (float)Math.Sqrt(d2);
                        float halo = baseAlpha * (1f - d);
                        float core = d < CoreRadius ? 2f * baseAlpha * (1f - d / CoreRadius) : 0f;
                        float a = halo + core - halo * core / 255f;
                        if (a <= 0.5f) continue;
                        if (a > 255f) a = 255f;
                        int ai = (int)(a + 0.5f);
                        // Premultiplied BGRA, little-endian int layout: A R G B.
                        pixels[row + x] = (ai << 24) | ((cr * ai / 255) << 16) | ((cg * ai / 255) << 8) | (cb * ai / 255);
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        private static void CloudCenter(int index, float w, float h, float t, out float cx, out float cy)
        {
            switch (index)
            {
                case 0:
                    cx = w * (0.28f + 0.10f * Sin(t * 0.070f));
                    cy = h * (0.36f + 0.09f * Cos(t * 0.061f));
                    break;
                case 1:
                    cx = w * (0.72f + 0.11f * Cos(t * 0.052f + 1.2f));
                    cy = h * (0.58f + 0.08f * Sin(t * 0.083f));
                    break;
                case 2:
                    cx = w * (0.51f + 0.22f * Sin(t * 0.044f + 2.1f));
                    cy = h * (0.20f + 0.07f * Cos(t * 0.068f));
                    break;
                default:
                    cx = w * (0.88f + 0.07f * Cos(t * 0.047f));
                    cy = h * (0.26f + 0.10f * Sin(t * 0.071f));
                    break;
            }
        }

        private static void DrawGlow(Graphics g, float cx, float cy, float r, Color color)
        {
            if (r <= 1f) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - r, cy - r * 0.72f, r * 2f, r * 1.44f);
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
