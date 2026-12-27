using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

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
        /// <summary>Centre of the current long-press gesture; effects may centre on this point instead of the screen centre.</summary>
        public float OriginX { get; private set; }
        public float OriginY { get; private set; }
        public bool HasOrigin { get; private set; }
        public void SetOrigin(float x, float y)
        {
            OriginX = x;
            OriginY = y;
            HasOrigin = true;
        }
        public abstract void PaintStatic(Graphics g, Rectangle bounds, float dpiScale);
        public virtual void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds) { }
    }

    public sealed class BackdropEffectEntry
    {
        public string Id;
        public string DisplayName;
        public bool Animated;
        public bool BuiltIn;
        public bool Enabled;
        public string Source;
        public BackdropEffect Effect;
    }

    /// <summary>Discovers built-in effects and plugin effects (DLLs in the effects directory).</summary>
    public static class BackdropEffectRegistry
    {
        public const string DefaultId = "gradient";
        private static readonly object SyncRoot = new object();
        private static List<BackdropEffectEntry> _entries;
        private static readonly List<BackdropEffect> _plugins = new List<BackdropEffect>();
        private static readonly Dictionary<BackdropEffect, string> _pluginSources = new Dictionary<BackdropEffect, string>();
        private static HashSet<string> _disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _pendingDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private const string DisabledFileName = ".disabled";
        private const string PendingDeleteFileName = ".uninstall";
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
                    if (_entries[i].Enabled && string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return true;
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
                        if (_entries[i].Enabled && string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _entries[i];
                }
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].Enabled && string.Equals(_entries[i].Id, DefaultId, StringComparison.OrdinalIgnoreCase)) return _entries[i];
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].Enabled) return _entries[i];
                return null;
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

        /// <summary>
        /// Rescans the effects directory and rebuilds plugin instances from the current files.
        /// Assemblies are loaded from memory, so replaced code is actually reloaded and removed
        /// DLLs are no longer locked by the process.
        /// </summary>
        public static void Reload()
        {
            lock (SyncRoot)
            {
                _entries = null;
                _plugins.Clear();
                _pluginSources.Clear();
            }
        }

        /// <summary>Number of enabled effects (built-in and plugin entries included).</summary>
        public static int EnabledCount
        {
            get
            {
                lock (SyncRoot)
                {
                    EnsureLoaded();
                    int n = 0;
                    for (int i = 0; i < _entries.Count; i++) if (_entries[i].Enabled) n++;
                    return n;
                }
            }
        }

        /// <summary>Enables or disables every effect provided by one plugin DLL; the choice is kept next to the DLLs.</summary>
        public static bool SetEnabled(string id, bool enabled)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (SyncRoot)
            {
                EnsureLoaded();
                BackdropEffectEntry entry = FindAnyLocked(id);
                if (entry == null || entry.BuiltIn || string.IsNullOrEmpty(entry.Source)) return false;
                string source = entry.Source;
                for (int i = 0; i < _entries.Count; i++)
                {
                    BackdropEffectEntry item = _entries[i];
                    if (item.BuiltIn || !SamePath(item.Source, source)) continue;
                    string key = item.Id.ToLowerInvariant();
                    if (enabled) _disabled.Remove(key); else _disabled.Add(key);
                    item.Enabled = enabled;
                }
                SaveStateLocked();
                return true;
            }
        }

        /// <summary>Removes an effect plugin; a still-mapped DLL is deleted at the next start.</summary>
        public static bool Uninstall(string id, out bool deferred)
        {
            deferred = false;
            if (string.IsNullOrEmpty(id)) return false;
            lock (SyncRoot)
            {
                EnsureLoaded();
                BackdropEffectEntry entry = FindAnyLocked(id);
                if (entry == null || entry.BuiltIn || string.IsNullOrEmpty(entry.Source)) return false;
                string source = entry.Source;
                string familyStem = PluginFamilyStem(source);
                List<string> familyFiles = FindPluginFamilyFiles(source);
                if (!familyFiles.Contains(source)) familyFiles.Add(source);
                List<string> removedIds = new List<string>();
                for (int i = _entries.Count - 1; i >= 0; i--)
                {
                    BackdropEffectEntry item = _entries[i];
                    if (item.BuiltIn || !SamePath(item.Source, source)) continue;
                    removedIds.Add(item.Id.ToLowerInvariant());
                    _entries.RemoveAt(i);
                }
                for (int i = _plugins.Count - 1; i >= 0; i--)
                {
                    string pluginSource;
                    if (!_pluginSources.TryGetValue(_plugins[i], out pluginSource) || !SamePath(pluginSource, source)) continue;
                    _pluginSources.Remove(_plugins[i]);
                    _plugins.RemoveAt(i);
                }
                for (int i = 0; i < removedIds.Count; i++) _disabled.Remove(removedIds[i]);
                for (int i = 0; i < familyFiles.Count; i++)
                {
                    string file = familyFiles[i];
                    try
                    {
                        if (File.Exists(file)) File.Delete(file);
                        if (!File.Exists(file)) _pendingDelete.Remove(Path.GetFileName(file).ToLowerInvariant());
                    }
                    catch (Exception ex) { AppLog.Debug("Deferred effect plugin delete: " + file + " :: " + ex.Message); }
                    if (File.Exists(file))
                    {
                        _pendingDelete.Add(Path.GetFileName(file).ToLowerInvariant());
                        deferred = true;
                    }
                }
                SaveStateLocked();
                return true;
            }
        }

        private static void EnsureLoaded()
        {
            if (_entries != null) return;
            string dir = EffectsDirectory;
            LoadStateLocked(dir);
            CleanupPendingDeletesLocked(dir);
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
            // 灰幕特效的启用/停用入口已移除：所有已安装的灰幕特效都保持可用。
            // 旧版本写入 effects\.disabled 的残留状态不再生效，避免特效被隐藏后无处重新启用。
            e.Enabled = true;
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
            Array.Sort(files, delegate(string a, string b)
            {
                int byTime = File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                return byTime != 0 ? byTime : StringComparer.OrdinalIgnoreCase.Compare(a, b);
            });
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string fileName = Path.GetFileName(file);
                if (_pendingDelete.Contains(fileName.ToLowerInvariant())) continue;
                try
                {
                    byte[] raw = File.ReadAllBytes(file);
                    Assembly asm = Assembly.Load(raw);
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
            for (int i = 0; i < _plugins.Count; i++)
            {
                string source;
                _pluginSources.TryGetValue(_plugins[i], out source);
                Add(entries, ids, _plugins[i], false, source);
            }
        }

        private static BackdropEffectEntry FindAnyLocked(string id)
        {
            for (int i = 0; i < _entries.Count; i++)
                if (string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _entries[i];
            return null;
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        }

        private static string PluginFamilyStem(string path)
        {
            string stem;
            try { stem = Path.GetFileNameWithoutExtension(path ?? ""); }
            catch { return ""; }
            int dash = stem.LastIndexOf('-');
            if (dash > 0 && stem.Length - dash - 1 == 8)
            {
                bool hex = true;
                for (int i = dash + 1; i < stem.Length; i++)
                {
                    char c = stem[i];
                    if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) { hex = false; break; }
                }
                if (hex) stem = stem.Substring(0, dash);
            }
            return stem;
        }

        private static bool SameFamily(string path, string familyStem)
        {
            return !string.IsNullOrEmpty(familyStem) && string.Equals(PluginFamilyStem(path), familyStem, StringComparison.OrdinalIgnoreCase);
        }

        private static List<string> FindPluginFamilyFiles(string source)
        {
            List<string> list = new List<string>();
            string familyStem = PluginFamilyStem(source);
            try
            {
                string dir = EffectsDirectory;
                if (!Directory.Exists(dir) || familyStem.Length == 0) return list;
                string[] files = Directory.GetFiles(dir, "*.dll");
                for (int i = 0; i < files.Length; i++)
                    if (SameFamily(files[i], familyStem)) list.Add(files[i]);
            }
            catch { }
            return list;
        }

        private static void LoadStateLocked(string dir)
        {
            _disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _pendingDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!Directory.Exists(dir)) return;
                string disabledPath = Path.Combine(dir, DisabledFileName);
                if (File.Exists(disabledPath))
                {
                    string[] lines = File.ReadAllLines(disabledPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length > 0) _disabled.Add(line.ToLowerInvariant());
                    }
                }
                string pendingPath = Path.Combine(dir, PendingDeleteFileName);
                if (File.Exists(pendingPath))
                {
                    string[] lines = File.ReadAllLines(pendingPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string name = Path.GetFileName(lines[i].Trim());
                        if (name.Length > 0 && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) _pendingDelete.Add(name.ToLowerInvariant());
                    }
                }
            }
            catch (Exception ex) { AppLog.Debug("Read effect plugin state failed: " + ex.Message); }
        }

        private static void CleanupPendingDeletesLocked(string dir)
        {
            if (_pendingDelete.Count == 0) return;
            bool changed = false;
            List<string> pending = new List<string>(_pendingDelete);
            for (int i = 0; i < pending.Count; i++)
            {
                string file = Path.Combine(dir, pending[i]);
                try
                {
                    if (File.Exists(file)) File.Delete(file);
                    if (!File.Exists(file))
                    {
                        _pendingDelete.Remove(pending[i]);
                        changed = true;
                    }
                }
                catch (Exception ex) { AppLog.Debug("Pending effect plugin delete failed: " + file + " :: " + ex.Message); }
            }
            if (changed) SaveStateLocked();
        }

        private static void SaveStateLocked()
        {
            try
            {
                string dir = EffectsDirectory;
                if (_disabled.Count > 0 || _pendingDelete.Count > 0) Directory.CreateDirectory(dir);
                string disabledPath = Path.Combine(dir, DisabledFileName);
                if (_disabled.Count > 0)
                {
                    List<string> ids = new List<string>(_disabled);
                    ids.Sort(StringComparer.Ordinal);
                    File.WriteAllLines(disabledPath, ids.ToArray(), new UTF8Encoding(false));
                }
                else if (File.Exists(disabledPath)) File.Delete(disabledPath);
                string pendingPath = Path.Combine(dir, PendingDeleteFileName);
                if (_pendingDelete.Count > 0)
                {
                    List<string> names = new List<string>(_pendingDelete);
                    names.Sort(StringComparer.Ordinal);
                    File.WriteAllLines(pendingPath, names.ToArray(), new UTF8Encoding(false));
                }
                else if (File.Exists(pendingPath)) File.Delete(pendingPath);
            }
            catch (Exception ex) { AppLog.Debug("Save effect plugin state failed: " + ex.Message); }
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

    /// <summary>
    /// Soft circular blob cached as a small premultiplied DIBSection (128x128) and composited with
    /// GDI AlphaBlend, which is far faster than GDI+ scaling of alpha images for large glows.
    /// </summary>
    internal static class BackdropBlob
    {
        private sealed class Blob
        {
            public IntPtr HBitmap;
            public IntPtr Hdc;
            public IntPtr Old;
        }

        private static readonly Dictionary<int, Blob> Cache = new Dictionary<int, Blob>();
        private const int Size = 128;

        private static Blob Get(Color color)
        {
            int key = (color.R << 16) | (color.G << 8) | color.B;
            lock (Cache)
            {
                Blob cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
                Bitmap bmp = new Bitmap(Size, Size, PixelFormat.Format32bppPArgb);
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
                byte[] data = new byte[Size * Size * 4];
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, Size, Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int y = 0; y < Size; y++)
                        Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), data, y * Size * 4, Size * 4);
                }
                finally { bmp.UnlockBits(bd); }
                bmp.Dispose();

                Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
                bi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                bi.biWidth = Size;
                bi.biHeight = -Size;
                bi.biPlanes = 1;
                bi.biBitCount = 32;
                bi.biCompression = 0;
                IntPtr scratch = Native.CreateCompatibleDC(IntPtr.Zero);
                IntPtr bits;
                IntPtr hbmp = Native.CreateDIBSection(scratch, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (hbmp == IntPtr.Zero || bits == IntPtr.Zero)
                {
                    if (hbmp != IntPtr.Zero) Native.DeleteObject(hbmp);
                    Native.DeleteDC(scratch);
                    throw new InvalidOperationException("CreateDIBSection failed");
                }
                Marshal.Copy(data, 0, bits, data.Length);
                Blob blob = new Blob();
                blob.HBitmap = hbmp;
                blob.Hdc = Native.CreateCompatibleDC(scratch);
                Native.DeleteDC(scratch);
                blob.Old = Native.SelectObject(blob.Hdc, blob.HBitmap);
                Cache[key] = blob;
                return blob;
            }
        }

        public static void Draw(Graphics g, float cx, float cy, float radius, Color color, int alpha)
        {
            Draw(g, cx, cy, radius, radius, color, alpha);
        }

        /// <summary>Draws an elliptical soft blob with GDI AlphaBlend. Cheap for large radii.</summary>
        public static void Draw(Graphics g, float cx, float cy, float rx, float ry, Color color, int alpha)
        {
            if (rx <= 1f || ry <= 1f) return;
            int a = alpha;
            if (a < 0) a = 0;
            if (a > 255) a = 255;
            if (a == 0) return;
            int x = (int)Math.Round(cx - rx);
            int y = (int)Math.Round(cy - ry);
            int w = (int)Math.Round(rx * 2f);
            int h = (int)Math.Round(ry * 2f);
            if (w < 1 || h < 1) return;
            try
            {
                Blob blob = Get(color);
                IntPtr hdc = g.GetHdc();
                try
                {
                    Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION();
                    bf.BlendOp = 0;
                    bf.BlendFlags = 0;
                    bf.SourceConstantAlpha = (byte)a;
                    bf.AlphaFormat = 1;
                    Native.SetStretchBltMode(hdc, Native.HALFTONE);
                    Native.AlphaBlend(hdc, x, y, w, h, blob.Hdc, 0, 0, Size, Size, bf);
                }
                finally { g.ReleaseHdc(hdc); }
            }
            catch { }
        }

        /// <summary>One blob to draw in a batched pass (one GetHdc / SetStretchBltMode for all blobs).</summary>
        public struct Request
        {
            public float CX, CY, RX, RY;
            public Color Color;
            public int Alpha;
        }

        public static void DrawMany(Graphics g, List<Request> items)
        {
            if (items == null || items.Count == 0) return;
            try
            {
                // Resolve the cached DIB blobs first (allocation may happen here, outside GetHdc).
                Blob[] blobs = new Blob[items.Count];
                for (int i = 0; i < items.Count; i++) blobs[i] = Get(items[i].Color);
                IntPtr hdc = g.GetHdc();
                try
                {
                    Native.SetStretchBltMode(hdc, Native.HALFTONE);
                    for (int i = 0; i < items.Count; i++)
                    {
                        Request r = items[i];
                        int a = r.Alpha;
                        if (a <= 0) continue;
                        if (a > 255) a = 255;
                        int x = (int)Math.Round(r.CX - r.RX);
                        int y = (int)Math.Round(r.CY - r.RY);
                        int w = (int)Math.Round(r.RX * 2f);
                        int h = (int)Math.Round(r.RY * 2f);
                        if (w < 1 || h < 1) continue;
                        Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION();
                        bf.BlendOp = 0;
                        bf.BlendFlags = 0;
                        bf.SourceConstantAlpha = (byte)a;
                        bf.AlphaFormat = 1;
                        Native.AlphaBlend(hdc, x, y, w, h, blobs[i].Hdc, 0, 0, Size, Size, bf);
                    }
                }
                finally { g.ReleaseHdc(hdc); }
            }
            catch { }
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
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.30f, h * 0.26f, min * 0.36f, min * 0.30f, Color.FromArgb(46, 72, 132, 220));
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.76f, h * 0.76f, min * 0.34f, min * 0.28f, Color.FromArgb(42, 128, 82, 214));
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
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.5f, h * 0.55f, min * 0.36f, min * 0.28f, Color.FromArgb(16, 110, 160, 200));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float min = Math.Min(w, h);
            float t = (float)seconds;
            float a1 = 0.5f + 0.5f * BackdropPaint.Sin(t * 0.22);
            float a2 = 0.5f + 0.5f * BackdropPaint.Sin(t * 0.17 + 1.3);
            float a3 = 0.5f + 0.5f * BackdropPaint.Sin(t * 0.25 + 2.1);
            System.Collections.Generic.List<BackdropBlob.Request> blobs = new System.Collections.Generic.List<BackdropBlob.Request>();
            AddBlob(blobs, w * (0.30f + 0.16f * BackdropPaint.Sin(t * 0.11)), h * (0.36f + 0.12f * BackdropPaint.Cos(t * 0.09)), min * 0.36f, Color.FromArgb(255, 40, 205, 190), (int)(44 + 22 * a1));
            AddBlob(blobs, w * (0.72f + 0.14f * BackdropPaint.Cos(t * 0.08)), h * (0.62f + 0.10f * BackdropPaint.Sin(t * 0.12)), min * 0.38f, Color.FromArgb(255, 134, 92, 240), (int)(40 + 20 * a2));
            AddBlob(blobs, w * (0.50f + 0.24f * BackdropPaint.Sin(t * 0.07 + 0.9)), h * (0.18f + 0.08f * BackdropPaint.Cos(t * 0.10)), min * 0.28f, Color.FromArgb(255, 62, 118, 232), (int)(30 + 16 * a3));
            AddBlob(blobs, w * (0.86f + 0.07f * BackdropPaint.Sin(t * 0.13)), h * (0.24f + 0.08f * BackdropPaint.Cos(t * 0.07)), min * 0.18f, Color.FromArgb(255, 248, 170, 94), (int)(16 + 12 * a2));
            BackdropBlob.DrawMany(g, blobs);
        }

        private static void AddBlob(System.Collections.Generic.List<BackdropBlob.Request> list, float cx, float cy, float radius, Color color, int alpha)
        {
            BackdropBlob.Request r = new BackdropBlob.Request();
            r.CX = cx; r.CY = cy; r.RX = radius; r.RY = radius; r.Color = color; r.Alpha = alpha;
            list.Add(r);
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
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.30f, h * 0.32f, min * 0.34f, min * 0.26f, Color.FromArgb(26, 70, 100, 200));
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
                        b.Color = Color.FromArgb(Math.Max(6, alpha / 5), 170, 200, 255);
                        float hr = radius * 3f;
                        g.FillEllipse(b, x - hr, y - hr, hr * 2f, hr * 2f);
                        b.Color = Color.FromArgb(Math.Max(6, alpha / 3), 232, 240, 255);
                        float hr2 = radius * 1.8f;
                        g.FillEllipse(b, x - hr2, y - hr2, hr2 * 2f, hr2 * 2f);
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
            float gx = HasOrigin ? OriginX : w * 0.5f;
            float gy = HasOrigin ? OriginY : h * 0.5f;
            BackdropPaint.DrawEllipseGlow(g, bounds, gx, gy, min * 0.30f, min * 0.24f, Color.FromArgb(24, 66, 150, 170));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float cx = HasOrigin ? OriginX : w * 0.5f;
            float cy = HasOrigin ? OriginY : h * 0.5f;
            float farX = Math.Max(Math.Abs(cx), Math.Abs(w - cx));
            float farY = Math.Max(Math.Abs(cy), Math.Abs(h - cy));
            float maxR = (float)Math.Sqrt(farX * farX + farY * farY);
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
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.5f, h * 0.58f, min * 0.34f, min * 0.17f, Color.FromArgb(30, 70, 120, 220));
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
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.5f, h * 0.30f, min * 0.32f, min * 0.22f, Color.FromArgb(20, 70, 100, 140));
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
            BackdropPaint.DrawEllipseGlow(g, bounds, w * 0.70f, h * 0.30f, min * 0.28f, min * 0.22f, Color.FromArgb(16, 120, 80, 200));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float dpi = dpiScale <= 0f ? 1f : dpiScale;
            float min = Math.Min(w, h);
            float t = (float)seconds;
            int count = 14;
            System.Collections.Generic.List<BackdropBlob.Request> blobs = new System.Collections.Generic.List<BackdropBlob.Request>();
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
                BackdropBlob.Request r = new BackdropBlob.Request();
                r.CX = x; r.CY = y; r.RX = radius; r.RY = radius; r.Color = Palette[i % Palette.Length]; r.Alpha = alpha;
                blobs.Add(r);
            }
            BackdropBlob.DrawMany(g, blobs);
        }
    }
}
