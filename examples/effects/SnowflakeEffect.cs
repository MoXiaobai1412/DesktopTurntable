using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>
    /// Example backdrop plugin: a great frost crystal turning in arctic night air.
    /// The crystal is D6 symmetric: a dendritic arm that is mirror-symmetric about its
    /// own axis, repeated at 60 degree steps. A second, smaller crystal counter-rotates
    /// inside it, six satellite flakes orbit the rim and ice dust twinkles in mirrored
    /// six-fold patterns. Everything is pure GDI+ vector drawing with cached paths.
    /// The crystal follows the long-press position, falling back to the screen centre.
    /// </summary>
    public sealed class SnowflakeEffect : BackdropEffect
    {
        private static readonly Color[] IcePalette = new Color[]
        {
            Color.FromArgb(198, 238, 255), Color.FromArgb(228, 246, 255),
            Color.FromArgb(170, 224, 255), Color.FromArgb(255, 255, 255),
            Color.FromArgb(196, 214, 255)
        };

        private readonly GraphicsPath _arm;
        private readonly GraphicsPath _hex;
        private readonly GraphicsPath _hexInner;
        private readonly SolidBrush _fill;
        private readonly SolidBrush _dot;
        private readonly Pen _outline;

        public SnowflakeEffect()
        {
            _arm = new GraphicsPath(FillMode.Winding);
            // Central shaft from the core to the tip, tapering like a crystal needle.
            AddNeedle(_arm, 0.03f, 0f, 1.0f, 0f, 0.028f);
            // Diamond tip.
            _arm.StartFigure();
            _arm.AddPolygon(new PointF[]
            {
                new PointF(1.06f, 0f), new PointF(1.0f, -0.038f),
                new PointF(0.93f, 0f), new PointF(1.0f, 0.038f)
            });
            // Dendritic side branches: root position, length. Both sides are added so
            // the arm is exactly mirrored about the X axis.
            float[] roots = new float[] { 0.34f, 0.52f, 0.70f, 0.86f };
            float[] lengths = new float[] { 0.30f, 0.27f, 0.21f, 0.13f };
            for (int i = 0; i < roots.Length; i++)
            {
                float r = roots[i], len = lengths[i];
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float ex = r + 0.5f * len;
                    float ey = sign * 0.8660254f * len;
                    AddNeedle(_arm, r, 0f, ex, ey, 0.080f * len);
                    if (i < 3)
                    {
                        // A small horizontal twig part-way along each branch.
                        float sx = r + 0.5f * len * 0.55f;
                        float sy = sign * 0.8660254f * len * 0.55f;
                        AddNeedle(_arm, sx, sy, sx + 0.45f * len, sy, 0.062f * len);
                    }
                }
            }

            _hex = BuildHexagon(0.155f, 0f);
            _hexInner = BuildHexagon(0.095f, 30f);

            _fill = new SolidBrush(Color.Black);
            _dot = new SolidBrush(Color.Black);
            _outline = new Pen(Color.Black, 1f);
            _outline.LineJoin = LineJoin.Round;
            _outline.StartCap = LineCap.Round;
            _outline.EndCap = LineCap.Round;
        }

        public override string Id { get { return "example-snowflake"; } }
        public override string DisplayName { get { return "六出冰华"; } }
        public override bool Animated { get { return true; } }

        private static void AddNeedle(GraphicsPath gp, float x1, float y1, float x2, float y2, float halfWidth)
        {
            float dx = x2 - x1, dy = y2 - y1;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.0001f) return;
            float px = -dy / len * halfWidth;
            float py = dx / len * halfWidth;
            gp.StartFigure();
            gp.AddBezier(x1, y1,
                x1 + dx * 0.28f + px, y1 + dy * 0.28f + py,
                x1 + dx * 0.64f + px * 0.90f, y1 + dy * 0.64f + py * 0.90f,
                x2, y2);
            gp.AddBezier(x2, y2,
                x1 + dx * 0.64f - px * 0.90f, y1 + dy * 0.64f - py * 0.90f,
                x1 + dx * 0.28f - px, y1 + dy * 0.28f - py,
                x1, y1);
            gp.CloseFigure();
        }

        private static GraphicsPath BuildHexagon(float radius, float offsetDeg)
        {
            PointF[] pts = new PointF[6];
            for (int i = 0; i < 6; i++)
            {
                double a = (offsetDeg + i * 60.0) * Math.PI / 180.0;
                pts[i] = new PointF(radius * (float)Math.Cos(a), radius * (float)Math.Sin(a));
            }
            GraphicsPath gp = new GraphicsPath();
            gp.AddPolygon(pts);
            return gp;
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
            float R = min * 0.36f;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.Default;

            // Opaque arctic night gradient.
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(x, y, w, h + 1f), Color.FromArgb(255, 5, 18, 38), Color.FromArgb(255, 11, 36, 56), 68f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.40f, 0.72f, 1f };
                blend.Colors = new Color[]
                {
                    Color.FromArgb(255, 4, 14, 32), Color.FromArgb(255, 7, 22, 44),
                    Color.FromArgb(255, 12, 36, 56), Color.FromArgb(255, 6, 20, 40)
                };
                bg.InterpolationColors = blend;
                g.FillRectangle(bg, x, y, w, h + 1f);
            }

            // Cold aurora washes and the frozen halo behind the crystal.
            DrawGlow(g, x + w * 0.20f, y + h * 0.16f, min * 0.56f, min * 0.44f, Color.FromArgb(52, 54, 82, 162));
            DrawGlow(g, x + w * 0.82f, y + h * 0.84f, min * 0.58f, min * 0.46f, Color.FromArgb(46, 26, 120, 150));
            DrawGlow(g, cx, cy, R * 1.72f, R * 1.72f, Color.FromArgb(94, 66, 152, 224));
            DrawGlow(g, cx, cy, R * 1.02f, R * 1.02f, Color.FromArgb(56, 128, 214, 250));
            DrawGlow(g, cx, cy, R * 0.50f, R * 0.50f, Color.FromArgb(34, 230, 246, 255));

            using (Pen ring = new Pen(Color.FromArgb(40, 180, 232, 255), 1.1f * dpi))
            {
                float rr = R * 1.10f;
                ring.DashStyle = DashStyle.Dot;
                g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
            }
            using (Pen ring = new Pen(Color.FromArgb(20, 150, 210, 250), 1.0f * dpi))
            {
                float rr = R * 1.48f;
                g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
            }

            DrawFrostDust(g, cx, cy, R, dpi);
        }

        private static void DrawGlow(Graphics g, float cx, float cy, float rx, float ry, Color color)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(cx, cy);
                    brush.CenterColor = color;
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, color.R, color.G, color.B) };
                    g.FillPath(brush, path);
                }
            }
        }

        private static void DrawFrostDust(Graphics g, float cx, float cy, float R, float dpi)
        {
            using (SolidBrush dust = new SolidBrush(Color.Black))
            {
                for (int i = 0; i < 16; i++)
                {
                    float ang = Hash01(i, 41) * 6.2831853f;
                    float rad = (1.12f + 1.05f * Hash01(i, 42)) * R;
                    float size = (0.6f + 1.6f * Hash01(i, 43) * Hash01(i, 43)) * dpi;
                    int alpha = 38 + (int)(96f * Hash01(i, 44));
                    Color c = IcePalette[(int)(Hash01(i, 45) * IcePalette.Length) % IcePalette.Length];
                    dust.Color = Color.FromArgb(Math.Min(255, alpha), c.R, c.G, c.B);
                    // D6: six rotations plus a mirrored set across the X axis.
                    for (int m = 0; m < 2; m++)
                    {
                        float baseAng = m == 0 ? ang : -ang;
                        for (int k = 0; k < 6; k++)
                        {
                            float a = baseAng + k * 1.0471976f;
                            float px = cx + rad * (float)Math.Cos(a);
                            float py = cy + rad * (float)Math.Sin(a);
                            g.FillEllipse(dust, px - size, py - size, size * 2f, size * 2f);
                        }
                    }
                }
            }
        }

        // ---------------------------------------------------------------------------------
        // Cheap per-frame layer
        // ---------------------------------------------------------------------------------

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height, x = bounds.X, y = bounds.Y;
            float min = Math.Min(w, h);
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float cx = HasOrigin ? OriginX : x + w * 0.5f;
            float cy = HasOrigin ? OriginY : y + h * 0.5f;
            float R = min * 0.36f;
            float t = (float)(seconds % 3600.0);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _outline.DashStyle = DashStyle.Solid;

            float breathOuter = 1f + 0.024f * (float)Math.Sin(t * 0.55f);
            float breathMid = 1f + 0.035f * (float)Math.Sin(t * 0.8f + 1.2f);
            float pulse = 0.5f + 0.5f * (float)Math.Sin(t * 1.5f);

            GraphicsState root = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);

                // Slowly turning dotted orbit ring.
                float orbit = R * 1.10f;
                GraphicsState ringState = g.Save();
                g.RotateTransform(t * 2.4f);
                _outline.Color = Color.FromArgb((int)(38f + 30f * pulse), 190, 236, 255);
                _outline.Width = 1.2f * dpi;
                _outline.DashStyle = DashStyle.Dash;
                g.DrawEllipse(_outline, -orbit, -orbit, orbit * 2f, orbit * 2f);
                _outline.DashStyle = DashStyle.Solid;
                g.Restore(ringState);

                // Six-fold symmetric twinkling ice dust.
                for (int i = 0; i < 10; i++)
                {
                    float ang = Hash01(i, 51) * 6.2831853f;
                    float rad = (1.04f + 0.74f * Hash01(i, 52)) * R;
                    float size = (0.8f + 1.5f * Hash01(i, 53)) * dpi;
                    float tw = 0.5f + 0.5f * (float)Math.Sin(t * (0.7f + 1.2f * Hash01(i, 54)) + Hash01(i, 55) * 6.2831853f);
                    int alpha = (int)(28f + (150f + 70f * Hash01(i, 56)) * tw * tw);
                    Color c = IcePalette[i % IcePalette.Length];
                    _dot.Color = Color.FromArgb(Math.Min(255, alpha), c.R, c.G, c.B);
                    for (int m = 0; m < 2; m++)
                    {
                        float baseAng = m == 0 ? ang : -ang;
                        for (int k = 0; k < 6; k++)
                        {
                            float a = baseAng + k * 1.0471976f;
                            float px = rad * (float)Math.Cos(a);
                            float py = rad * (float)Math.Sin(a);
                            float sz = size * (0.85f + 0.35f * tw);
                            g.FillEllipse(_dot, px - sz, py - sz, sz * 2f, sz * 2f);
                            if (i < 4 && tw > 0.55f)
                            {
                                // A soft sparkle cross on the brightest dust.
                                _outline.Color = Color.FromArgb((int)(70f * tw), c.R, c.G, c.B);
                                _outline.Width = 0.9f * dpi;
                                float arm = sz * 2.9f;
                                g.DrawLine(_outline, px - arm, py, px + arm, py);
                                g.DrawLine(_outline, px, py - arm, px, py + arm);
                            }
                        }
                    }
                }

                // Six orbiting satellite crystals.
                float satOrbit = R * 1.15f;
                float satSize = R * 0.105f * (0.9f + 0.1f * pulse);
                for (int k = 0; k < 6; k++)
                {
                    float orbitAngle = 30f + t * 1.8f + k * 60f;
                    GraphicsState sat = g.Save();
                    try
                    {
                        g.RotateTransform(orbitAngle);
                        float sx = satOrbit, sy = 0f;
                        _dot.Color = Color.FromArgb((int)(18f + 20f * pulse), 160, 226, 255);
                        float halo = satSize * 1.7f;
                        g.FillEllipse(_dot, sx - halo, sy - halo, halo * 2f, halo * 2f);
                        g.TranslateTransform(sx, sy);
                        g.RotateTransform(-t * 9.0f);
                        g.ScaleTransform(satSize, satSize);
                        _fill.Color = Color.FromArgb((int)(120f + 50f * pulse), 190, 240, 255);
                        g.FillPath(_fill, _arm);
                        _outline.Color = Color.FromArgb(204, 238, 252, 255);
                        _outline.Width = 1.0f * dpi / satSize;
                        _outline.DashStyle = DashStyle.Solid;
                        g.DrawPath(_outline, _arm);
                    }
                    finally { g.Restore(sat); }
                }

                // Main crystal, turning slowly clockwise.
                float unit = R * breathOuter;
                DrawCrystal(g, unit, t * 3.2f,
                    Color.FromArgb(92, 150, 224, 250), Color.FromArgb(212, 226, 248, 255), 1.8f * dpi);

                // Inner crystal counter-rotating inside the main one.
                float unit2 = R * 0.52f * breathMid;
                DrawCrystal(g, unit2, 30f - t * 6.4f,
                    Color.FromArgb(80, 190, 240, 255), Color.FromArgb(196, 242, 252, 255), 1.3f * dpi);

                // Pulsing glow and crystalline hexagon core.
                float glowR = R * (0.20f + 0.03f * pulse);
                _dot.Color = Color.FromArgb((int)(26f + 24f * pulse), 200, 244, 255);
                g.FillEllipse(_dot, -glowR, -glowR, glowR * 2f, glowR * 2f);

                GraphicsState core = g.Save();
                try
                {
                    g.ScaleTransform(unit, unit);
                    g.RotateTransform(t * 3.2f);
                    _fill.Color = Color.FromArgb((int)(170f + 30f * pulse), 214, 244, 255);
                    g.FillPath(_fill, _hex);
                    _outline.Color = Color.FromArgb(228, 244, 252, 255);
                    _outline.Width = 1.5f * dpi / unit;
                    _outline.DashStyle = DashStyle.Solid;
                    g.DrawPath(_outline, _hex);
                    _fill.Color = Color.FromArgb(230, 248, 254, 255);
                    g.FillPath(_fill, _hexInner);
                    g.RotateTransform(30f);
                    _outline.Color = Color.FromArgb(170, 255, 255, 255);
                    _outline.Width = 1.0f * dpi / unit;
                    g.DrawPath(_outline, _hexInner);
                }
                finally { g.Restore(core); }
            }
            finally { g.Restore(root); }
        }

        private void DrawCrystal(Graphics g, float unit, float rotationDeg, Color fill, Color outline, float strokeWidth)
        {
            GraphicsState state = g.Save();
            try
            {
                g.RotateTransform(rotationDeg);
                g.ScaleTransform(unit, unit);
                _outline.Color = outline;
                _outline.Width = strokeWidth / unit;
                _outline.DashStyle = DashStyle.Solid;
                for (int i = 0; i < 6; i++)
                {
                    _fill.Color = fill;
                    g.FillPath(_fill, _arm);
                    g.DrawPath(_outline, _arm);
                    g.RotateTransform(60f);
                }
            }
            finally { g.Restore(state); }
        }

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
