using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace DesktopTurntable
{
    /// <summary>
    /// Base class for wheel backdrop ("灰幕") effects.
    /// To extend: subclass this, compile a DLL referencing DesktopTurntable.exe, for example
    ///   csc /target:library /reference:DesktopTurntable.exe /out:MyEffect.dll MyEffect.cs
    /// and drop it into %LOCALAPPDATA%\DesktopTurntable\effects. The effect then shows up in the
    /// tray menu under "灰幕背景特效" after "重新加载特效插件" (or an app restart).
    /// PaintStatic paints the opaque base layer (cached by the overlay); PaintFrame paints the
    /// animated layer on top of it each frame.
    /// </summary>
    public abstract class BackdropEffect
    {
        public abstract string Id { get; }
        public abstract string DisplayName { get; }
        public virtual bool Animated { get { return false; } }
        public abstract void PaintStatic(Graphics g, Rectangle bounds, float dpiScale);
        public virtual void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds) { }
    }

    public sealed class BackdropEffectEntry
    {
        public string Id;
        public string DisplayName;
        public bool Animated;
        public bool BuiltIn;
        public string Source;
        public BackdropEffect Effect;
    }

    /// <summary>Discovers built-in effects and plugin effects (DLLs in the effects directory).</summary>
    public static class BackdropEffectRegistry
    {
        public const string DefaultId = "gradient";
        private static readonly object SyncRoot = new object();
        private static List<BackdropEffectEntry> _entries;
        private static readonly HashSet<string> _loadedAssemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<BackdropEffect> _plugins = new List<BackdropEffect>();
        private static readonly Dictionary<BackdropEffect, string> _pluginSources = new Dictionary<BackdropEffect, string>();
        public static string DirectoryOverride;

        public static string EffectsDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(DirectoryOverride)) return DirectoryOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTurntable", "effects");
            }
        }

        public static List<BackdropEffectEntry> All()
        {
            lock (SyncRoot)
            {
                EnsureLoaded();
                return new List<BackdropEffectEntry>(_entries);
            }
        }

        public static bool Exists(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (SyncRoot)
            {
                EnsureLoaded();
                for (int i = 0; i < _entries.Count; i++)
                    if (string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        public static BackdropEffectEntry Find(string id)
        {
            lock (SyncRoot)
            {
                EnsureLoaded();
                if (!string.IsNullOrEmpty(id))
                {
                    for (int i = 0; i < _entries.Count; i++)
                        if (string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _entries[i];
                }
                for (int i = 0; i < _entries.Count; i++)
                    if (string.Equals(_entries[i].Id, DefaultId, StringComparison.OrdinalIgnoreCase)) return _entries[i];
                return _entries.Count > 0 ? _entries[0] : null;
            }
        }

        public static int PluginCount
        {
            get
            {
                lock (SyncRoot)
                {
                    EnsureLoaded();
                    int n = 0;
                    for (int i = 0; i < _entries.Count; i++) if (!_entries[i].BuiltIn) n++;
                    return n;
                }
            }
        }

        /// <summary>Rescans the effects directory for newly added DLLs. Already loaded DLLs are kept.</summary>
        public static void Reload()
        {
            lock (SyncRoot) { _entries = null; }
        }

        private static void EnsureLoaded()
        {
            if (_entries != null) return;
            List<BackdropEffectEntry> entries = new List<BackdropEffectEntry>();
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Add(entries, ids, new ClassicBackdrop(), true, null);
            Add(entries, ids, new GradientBackdrop(), true, null);
            Add(entries, ids, new AuroraBackdrop(), true, null);
            Add(entries, ids, new StarsBackdrop(), true, null);
            Add(entries, ids, new RipplesBackdrop(), true, null);
            Add(entries, ids, new GridBackdrop(), true, null);
            Add(entries, ids, new RainBackdrop(), true, null);
            Add(entries, ids, new BokehBackdrop(), true, null);
            LoadPlugins(entries, ids);
            _entries = entries;
        }

        private static void Add(List<BackdropEffectEntry> entries, HashSet<string> ids, BackdropEffect fx, bool builtIn, string source)
        {
            if (fx == null) return;
            string id = null;
            string name = null;
            bool animated = false;
            try { id = fx.Id; name = fx.DisplayName; animated = fx.Animated; }
            catch (Exception ex) { AppLog.Error("Backdrop effect failed to describe itself", ex); return; }
            if (string.IsNullOrEmpty(id)) return;
            id = id.Trim();
            if (id.Length == 0 || ids.Contains(id)) return;
            if (string.IsNullOrEmpty(name)) name = id;
            ids.Add(id);
            BackdropEffectEntry e = new BackdropEffectEntry();
            e.Id = id;
            e.DisplayName = name;
            e.Animated = animated;
            e.BuiltIn = builtIn;
            e.Source = source;
            e.Effect = fx;
            entries.Add(e);
        }

        private static void LoadPlugins(List<BackdropEffectEntry> entries, HashSet<string> ids)
        {
            string dir = EffectsDirectory;
            try { if (!Directory.Exists(dir)) return; }
            catch { return; }
            string[] files;
            try { files = Directory.GetFiles(dir, "*.dll"); }
            catch { return; }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                if (!_loadedAssemblies.Contains(file))
                {
                    _loadedAssemblies.Add(file);
                    try
                    {
                        Assembly asm = Assembly.LoadFrom(file);
                        Type[] types;
                        try { types = asm.GetTypes(); }
                        catch (ReflectionTypeLoadException ex) { types = ex.Types ?? new Type[0]; }
                        catch { types = new Type[0]; }
                        for (int t = 0; t < types.Length; t++)
                        {
                            Type type = types[t];
                            if (type == null || type.IsAbstract || type.IsInterface || !typeof(BackdropEffect).IsAssignableFrom(type)) continue;
                            if (type.GetConstructor(Type.EmptyTypes) == null) continue;
                            try
                            {
                                BackdropEffect fx = (BackdropEffect)Activator.CreateInstance(type);
                                _plugins.Add(fx);
                                _pluginSources[fx] = file;
                            }
                            catch (Exception ex) { AppLog.Error("Create effect plugin failed: " + type.FullName + " (" + file + ")", ex); }
                        }
                    }
                    catch (Exception ex) { AppLog.Error("Load effect plugin failed: " + file, ex); }
                }
            }
            for (int i = 0; i < _plugins.Count; i++)
            {
                string source;
                _pluginSources.TryGetValue(_plugins[i], out source);
                Add(entries, ids, _plugins[i], false, source);
            }
        }
    }

    // ------------------------------------------------------------------
    // Built-in effects
    // ------------------------------------------------------------------

    internal static class BackdropPaint
    {
        public static void FillGradient(Graphics g, Rectangle b, Color top, Color bottom)
        {
            if (b.Width <= 0 || b.Height <= 0) return;
            using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(b.X, b.Y, b.Width, b.Height + 1), top, bottom, LinearGradientMode.Vertical))
                g.FillRectangle(br, b);
        }

        public static void DrawEllipseGlow(Graphics g, Rectangle b, float cx, float cy, float rx, float ry, Color color)
        {
            if (rx <= 1f || ry <= 1f) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (PathGradientBrush br = new PathGradientBrush(path))
                {
                    br.CenterPoint = new PointF(cx, cy);
                    br.CenterColor = color;
                    br.SurroundColors = new Color[] { Color.FromArgb(0, color.R, color.G, color.B) };
                    g.FillPath(br, path);
                }
            }
        }

        public static double Rand01(int seed)
        {
            unchecked
            {
                uint x = (uint)seed * 747796405u + 2891336453u;
                x = ((x >> ((int)(x >> 28) + 4)) ^ x) * 277803737u;
                x = (x >> 22) ^ x;
                return (x & 0xFFFFFF) / 16777216.0;
            }
        }

        public static float Sin(double t)
        {
            return (float)Math.Sin(t);
        }

        public static float Cos(double t)
        {
            return (float)Math.Cos(t);
        }
    }

    /// <summary>Soft circular blob cached as a small bitmap so animated glows are cheap blits.</summary>
    internal static class BackdropBlob
    {
        private static readonly Dictionary<int, Bitmap> Cache = new Dictionary<int, Bitmap>();
        private const int Size = 96;

        private static Bitmap Get(Color color)
        {
            int key = (color.R << 16) | (color.G << 8) | color.B;
            lock (Cache)
            {
                Bitmap bmp;
                if (Cache.TryGetValue(key, out bmp)) return bmp;
                bmp = new Bitmap(Size, Size, PixelFormat.Format32bppPArgb);
                bmp.SetResolution(96f, 96f);
                using (Graphics g = Graphics.FromImage(bmp))
                using (GraphicsPath path = new GraphicsPath())
                {
                    g.Clear(Color.Transparent);
                    path.AddEllipse(0, 0, Size - 1, Size - 1);
                    using (PathGradientBrush br = new PathGradientBrush(path))
                    {
                        br.CenterPoint = new PointF(Size * 0.5f, Size * 0.5f);
                        br.CenterColor = Color.FromArgb(255, color.R, color.G, color.B);
                        br.SurroundColors = new Color[] { Color.FromArgb(0, color.R, color.G, color.B) };
                        g.FillPath(br, path);
                    }
                }
                Cache[key] = bmp;
                return bmp;
            }
        }

        public static void Draw(Graphics g, float cx, float cy, float radius, Color color, int alpha)
        {
            if (radius <= 1f) return;
            int a = alpha;
            if (a < 0) a = 0;
            if (a > 255) a = 255;
            if (a == 0) return;
            Bitmap blob = Get(color);
            PointF[] dest = new PointF[]
            {
                new PointF(cx + radius, cy),
                new PointF(cx, cy + radius),
                new PointF(cx - radius, cy)
            };
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = a / 255f;
                ia.SetColorMatrix(cm);
                g.DrawImage(blob, dest, new RectangleF(0f, 0f, Size, Size), GraphicsUnit.Pixel, ia);
            }
        }
    }

    internal sealed class ClassicBackdrop : BackdropEffect
    {
        public override string Id { get { return "classic"; } }
        public override string DisplayName { get { return "经典灰幕"; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            g.Clear(Color.FromArgb(255, 28, 30, 34));
        }
    }

    internal sealed class GradientBackdrop : BackdropEffect
    {
        public override string Id { get { return "gradient"; } }
        public override string DisplayName { get { return "深空渐变"; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            BackdropPaint.FillGradient(g, bounds, Color.FromArgb(255, 30, 36, 52), Color.FromArgb(255, 13, 15, 22));
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.28f, h * 0.24f, min * 0.62f, min * 0.55f, Color.FromArgb(42, 72, 132, 220));
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.78f, h * 0.78f, min * 0.66f, min * 0.58f, Color.FromArgb(38, 128, 82, 214));
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.52f, h * 0.52f, min * 0.40f, min * 0.40f, Color.FromArgb(18, 255, 255, 255));
        }
    }

    internal sealed class AuroraBackdrop : BackdropEffect
    {
        public override string Id { get { return "aurora"; } }
        public override string DisplayName { get { return "极光流彩"; } }
        public override bool Animated { get { return true; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            BackdropPaint.FillGradient(g, bounds, Color.FromArgb(255, 18, 22, 35), Color.FromArgb(255, 8, 10, 16));
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.5f, h * 0.55f, min * 0.55f, min * 0.45f, Color.FromArgb(14, 110, 160, 200));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float t = (float)seconds;
            float a1 = 0.5f + 0.5f * BackdropPaint.Sin(t * 0.22);
            float a2 = 0.5f + 0.5f * BackdropPaint.Sin(t * 0.17 + 1.3);
            float a3 = 0.5f + 0.5f * BackdropPaint.Sin(t * 0.25 + 2.1);
            float c1x = w * (0.30f + 0.16f * BackdropPaint.Sin(t * 0.11));
            float c1y = h * (0.36f + 0.12f * BackdropPaint.Cos(t * 0.09));
            BackdropBlob.Draw(g, c1x, c1y, min * 0.52f, Color.FromArgb(255, 40, 205, 190), (int)(44 + 22 * a1));
            float c2x = w * (0.72f + 0.14f * BackdropPaint.Cos(t * 0.08));
            float c2y = h * (0.62f + 0.10f * BackdropPaint.Sin(t * 0.12));
            BackdropBlob.Draw(g, c2x, c2y, min * 0.56f, Color.FromArgb(255, 134, 92, 240), (int)(40 + 20 * a2));
            float c3x = w * (0.50f + 0.24f * BackdropPaint.Sin(t * 0.07 + 0.9));
            float c3y = h * (0.18f + 0.08f * BackdropPaint.Cos(t * 0.10));
            BackdropBlob.Draw(g, c3x, c3y, min * 0.44f, Color.FromArgb(255, 62, 118, 232), (int)(30 + 16 * a3));
            float c4x = w * (0.86f + 0.07f * BackdropPaint.Sin(t * 0.13));
            float c4y = h * (0.24f + 0.08f * BackdropPaint.Cos(t * 0.07));
            BackdropBlob.Draw(g, c4x, c4y, min * 0.30f, Color.FromArgb(255, 248, 170, 94), (int)(16 + 12 * a2));
        }
    }

    internal sealed class StarsBackdrop : BackdropEffect
    {
        private const int StarCount = 140;
        public override string Id { get { return "stars"; } }
        public override string DisplayName { get { return "星尘夜空"; } }
        public override bool Animated { get { return true; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            BackdropPaint.FillGradient(g, bounds, Color.FromArgb(255, 12, 18, 38), Color.FromArgb(255, 5, 6, 12));
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.26f, h * 0.30f, min * 0.55f, min * 0.42f, Color.FromArgb(30, 70, 100, 200));
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.76f, h * 0.68f, min * 0.50f, min * 0.42f, Color.FromArgb(24, 120, 80, 190));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float t = (float)seconds;
            using (SolidBrush b = new SolidBrush(Color.White))
            {
                for (int i = 0; i < StarCount; i++)
                {
                    double r1 = BackdropPaint.Rand01(i * 5 + 11);
                    double r2 = BackdropPaint.Rand01(i * 5 + 12);
                    double r3 = BackdropPaint.Rand01(i * 5 + 13);
                    double r4 = BackdropPaint.Rand01(i * 5 + 14);
                    float x = (float)((r1 + 0.004 * BackdropPaint.Sin(t * 0.2 + i)) % 1.0) * w;
                    float speed = 2f + (float)r4 * 7f;
                    float y = ((float)r2 * h + t * speed * dpi) % h;
                    float radius = (0.55f + (float)r3 * (r3 > 0.93 ? 1.9f : 0.9f)) * dpi;
                    float tw = 0.55f + 0.45f * BackdropPaint.Sin(t * (0.9 + r4 * 1.8) + r3 * 6.28);
                    int alpha = (int)((70 + 150 * r3) * tw);
                    if (alpha < 8) alpha = 8;
                    if (alpha > 255) alpha = 255;
                    b.Color = Color.FromArgb(alpha, 232, 240, 255);
                    g.FillEllipse(b, x - radius, y - radius, radius * 2f, radius * 2f);
                    if (r3 > 0.93)
                    {
                        BackdropBlob.Draw(g, x, y, radius * 6f, Color.FromArgb(255, 170, 200, 255), alpha / 3);
                    }
                }
            }
        }
    }

    internal sealed class RipplesBackdrop : BackdropEffect
    {
        public override string Id { get { return "ripples"; } }
        public override string DisplayName { get { return "水波涟漪"; } }
        public override bool Animated { get { return true; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            BackdropPaint.FillGradient(g, bounds, Color.FromArgb(255, 16, 24, 32), Color.FromArgb(255, 8, 11, 16));
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.5f, h * 0.5f, min * 0.50f, min * 0.42f, Color.FromArgb(26, 66, 150, 170));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float cx = w * 0.5f, cy = h * 0.5f;
            float maxR = (float)Math.Sqrt(w * w + h * h) * 0.5f;
            float t = (float)seconds;
            int count = 5;
            using (Pen pen = new Pen(Color.White, Math.Max(1f, dpiScale)))
            {
                for (int i = 0; i < count; i++)
                {
                    float phase = (t * 0.32f + i / (float)count) % 1f;
                    if (phase < 0f) phase += 1f;
                    float radius = 30f * dpiScale + phase * maxR;
                    float fade = (1f - phase) * (1f - phase);
                    int alpha = (int)(52f * fade);
                    if (alpha < 3) continue;
                    pen.Color = Color.FromArgb(alpha, 140, 210, 255);
                    pen.Width = Math.Max(1f, (1.4f + 1.8f * (1f - phase)) * dpiScale);
                    g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2f, radius * 2f);
                }
            }
        }
    }

    internal sealed class GridBackdrop : BackdropEffect
    {
        public override string Id { get { return "grid"; } }
        public override string DisplayName { get { return "透视网格"; } }
        public override bool Animated { get { return true; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            BackdropPaint.FillGradient(g, bounds, Color.FromArgb(255, 14, 18, 30), Color.FromArgb(255, 7, 9, 14));
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.5f, h * 0.58f, min * 0.55f, min * 0.24f, Color.FromArgb(34, 70, 120, 220));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float cx = w * 0.5f;
            float horizon = h * 0.58f;
            float bottom = h + 2f;
            float t = (float)seconds;
            using (Pen pen = new Pen(Color.White, Math.Max(1f, dpiScale)))
            {
                int spokes = 24;
                for (int i = 0; i <= spokes; i++)
                {
                    float bottomX = (i / (float)spokes - 0.5f) * w * 2.6f + cx;
                    int alpha = 14 + (int)(10 * (0.5f + 0.5f * BackdropPaint.Sin(i * 1.7f)));
                    pen.Color = Color.FromArgb(alpha, 120, 190, 255);
                    g.DrawLine(pen, cx, horizon, bottomX, bottom);
                }
                int rows = 14;
                float scroll = (t * 0.22f) % 1f;
                for (int j = 0; j < rows; j++)
                {
                    float p = (j + scroll) / rows;
                    float inv = 1f - p;
                    float y = horizon + (bottom - horizon) * (1f - inv * inv);
                    int alpha = (int)(8 + 44 * p);
                    pen.Color = Color.FromArgb(alpha, 130, 195, 255);
                    g.DrawLine(pen, 0f, y, w, y);
                }
                // horizon glow line
                pen.Color = Color.FromArgb(40, 160, 210, 255);
                g.DrawLine(pen, 0f, horizon, w, horizon);
            }
        }
    }

    internal sealed class RainBackdrop : BackdropEffect
    {
        private const int DropCount = 90;
        public override string Id { get { return "rain"; } }
        public override string DisplayName { get { return "静谧夜雨"; } }
        public override bool Animated { get { return true; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            BackdropPaint.FillGradient(g, bounds, Color.FromArgb(255, 16, 22, 30), Color.FromArgb(255, 8, 10, 15));
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.5f, h * 0.30f, min * 0.55f, min * 0.40f, Color.FromArgb(22, 70, 100, 140));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float t = (float)seconds;
            float span = h + 90f * dpi;
            using (Pen pen = new Pen(Color.White, Math.Max(1f, dpiScale)))
            {
                for (int i = 0; i < DropCount; i++)
                {
                    double r1 = BackdropPaint.Rand01(i * 7 + 101);
                    double r2 = BackdropPaint.Rand01(i * 7 + 102);
                    double r3 = BackdropPaint.Rand01(i * 7 + 103);
                    float x = (float)r1 * w;
                    float speed = (280f + (float)r3 * 420f) * dpi;
                    float y = ((float)r2 * span + t * speed) % span - 45f * dpi;
                    float len = (14f + (float)r3 * 30f) * dpi;
                    int alpha = 14 + (int)(r1 * 34);
                    pen.Color = Color.FromArgb(alpha, 172, 212, 255);
                    pen.Width = Math.Max(1f, (0.8f + (float)r2 * 0.9f) * dpiScale);
                    g.DrawLine(pen, x, y, x - len * 0.16f, y + len);
                }
            }
        }
    }

    internal sealed class BokehBackdrop : BackdropEffect
    {
        private static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(255, 250, 190, 110),
            Color.FromArgb(255, 90, 200, 255),
            Color.FromArgb(255, 160, 125, 255),
            Color.FromArgb(255, 240, 240, 255),
            Color.FromArgb(255, 110, 230, 190)
        };
        public override string Id { get { return "bokeh"; } }
        public override string DisplayName { get { return "流光光斑"; } }
        public override bool Animated { get { return true; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            BackdropPaint.FillGradient(g, bounds, Color.FromArgb(255, 20, 22, 34), Color.FromArgb(255, 9, 10, 16));
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.70f, h * 0.30f, min * 0.5f, min * 0.42f, Color.FromArgb(18, 120, 80, 200));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float min = Math.Min(w, h);
            float t = (float)seconds;
            int count = 14;
            for (int i = 0; i < count; i++)
            {
                double r1 = BackdropPaint.Rand01(i * 9 + 301);
                double r2 = BackdropPaint.Rand01(i * 9 + 302);
                double r3 = BackdropPaint.Rand01(i * 9 + 303);
                float speed = 0.012f + (float)r3 * 0.022f;
                float p = ((float)r2 - t * speed) % 1.2f;
                if (p < 0f) p += 1.2f;
                float y = (p - 0.1f) * h;
                float x = (float)r1 * w + BackdropPaint.Sin(t * 0.25 + i * 1.7) * 26f * dpi;
                float radius = (0.045f + (float)r3 * 0.075f) * min;
                float tw = 0.55f + 0.45f * BackdropPaint.Sin(t * (0.35 + r1 * 0.5) + i);
                int alpha = (int)((14 + 34 * r3) * tw);
                Color c = Palette[i % Palette.Length];
                BackdropBlob.Draw(g, x, y, radius, c, alpha);
            }
        }
    }
}
