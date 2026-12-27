using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace DesktopTurntable
{
    public sealed class FolderEntry
    {
        public string Name;
        public string DisplayName;
        public string FullPath;
        public bool IsDirectory;
        // Set when this entry belongs to a wheel expansion level (see WheelExpansions.cs).
        public WheelExpansionItem ExpansionItem;
        // Optional icon path overriding FullPath (for expansion items).
        public string IconPath;
    }

    public sealed class FolderCatalog
    {
        public string FolderPath;
        public string FolderName;
        public readonly List<FolderEntry> Entries = new List<FolderEntry>();

        /// <summary>Items per page for the wheel center that opened this folder (set by the controller).</summary>
        public int PageCapacity;

        public int TotalCount { get { return Entries.Count; } }

        public int PageCount
        {
            get
            {
                if (Entries.Count == 0 || PageCapacity <= 0) return 0;
                return (Entries.Count + PageCapacity - 1) / PageCapacity;
            }
        }

        /// <summary>Enumerates visible entries of a folder, sorted folders-first then natural name order.</summary>
        public static FolderCatalog Load(string folderPath)
        {
            FolderCatalog catalog = new FolderCatalog();
            DirectoryInfo dir = new DirectoryInfo(folderPath);
            catalog.FolderPath = dir.FullName;
            catalog.FolderName = dir.Name;
            FileSystemInfo[] infos = dir.GetFileSystemInfos();
            for (int i = 0; i < infos.Length; i++)
            {
                FileSystemInfo info = infos[i];
                FileAttributes attrs;
                try { attrs = info.Attributes; }
                catch { continue; }
                if ((attrs & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                FolderEntry entry = new FolderEntry();
                entry.Name = info.Name;
                entry.FullPath = info.FullName;
                entry.IsDirectory = (attrs & FileAttributes.Directory) != 0;
                if (entry.IsDirectory)
                {
                    entry.DisplayName = info.Name;
                }
                else
                {
                    // Hide file extensions in the wheel (Explorer-style); .lnk/.url suffixes were noise.
                    string stem = Path.GetFileNameWithoutExtension(info.Name);
                    entry.DisplayName = string.IsNullOrEmpty(stem) ? info.Name : stem;
                }
                catalog.Entries.Add(entry);
            }
            catalog.Entries.Sort(CompareEntries);
            return catalog;
        }

        private static int CompareEntries(FolderEntry a, FolderEntry b)
        {
            if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
            int c = Native.StrCmpLogicalW(a.Name, b.Name);
            if (c != 0) return c;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class WheelItem
    {
        public const int KindNormal = 0;
        public const int KindSpaceFolder = 1;
        public const int KindSpaceApp = 2;
        public const int KindSpaceWindow = 3;
        public const int KindSpaceUrl = 4;
        /// <summary>Always-present wheel-space plugin (not a pinned item, not a window).</summary>
        public const int KindSpaceResident = 5;
        /// <summary>Running communication app, including one whose main window is hidden in the tray.</summary>
        public const int KindSpaceComm = 6;

        public FolderEntry Entry;
        public Bitmap Icon;
        public int SpaceKind;
        public IntPtr WindowHandle;
        public string CommAppId;
        public bool CommUnreadKnown;
        public int CommUnreadCount;
        /// <summary>Pinned with Ctrl+B in the wheel space and shown on the outer ring.</summary>
        public bool QuickPinned;
        /// <summary>True when a quick pin has never been opened since it was pinned.</summary>
        public bool QuickUnopened;
        // Set when hovering this window opens a second-layer expansion (built-in browser
        // tabs or a plugin-provided WheelExpansion); null when the window has no expansion.
        public WheelExpansionTarget Expansion;

        public bool HasExpansion { get { return Expansion != null; } }

        public WheelItem(FolderEntry entry, Bitmap icon)
        {
            Entry = entry;
            Icon = icon;
        }

        public string Name { get { return string.IsNullOrEmpty(Entry.DisplayName) ? Entry.Name : Entry.DisplayName; } }
        public string FullPath { get { return Entry.FullPath; } }
    }

    public sealed class LoadedPage : IDisposable
    {
        public int PageIndex;
        public int RingCount;
        public int IconPx;
        public Bitmap FolderIcon;
        public Bitmap[] Sprites;
        public readonly List<WheelItem> Items = new List<WheelItem>();

        public void Dispose()
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Icon != null)
                {
                    Items[i].Icon.Dispose();
                    Items[i].Icon = null;
                }
            }
            Items.Clear();
            if (Sprites != null)
            {
                for (int i = 0; i < Sprites.Length; i++)
                {
                    if (Sprites[i] != null)
                    {
                        Sprites[i].Dispose();
                        Sprites[i] = null;
                    }
                }
                Sprites = null;
            }
            if (FolderIcon != null)
            {
                FolderIcon.Dispose();
                FolderIcon = null;
            }
        }
    }

    /// <summary>
    /// Process-wide switch mirrored from <see cref="AppSettings.IsShortcutArrowsHidden"/>. It lives
    /// next to the icon extractor so standalone icon tests do not need the settings class.
    /// When enabled, wheel icons of .lnk files are taken from the shortcut's target/icon location
    /// (which is not overlaid with the small arrow) instead of from the .lnk's shell icon.
    /// </summary>
    public static class ShortcutArrowState
    {
        private static volatile bool _hidden;

        public static bool Hidden
        {
            get { return _hidden; }
            set { _hidden = value; }
        }
    }

    /// <summary>Extracts shell icons (jumbo when available) and resizes them once to their display size.</summary>
    public static class IconExtractor
    {
        private static readonly object SyncRoot = new object();

        public static LoadedPage LoadPage(FolderCatalog catalog, int pageIndex, WheelGeometry geometry, bool includeFolderIcon)
        {
            return LoadPage(catalog, pageIndex, geometry, includeFolderIcon, catalog.FolderPath);
        }

        /// <summary>
        /// Loads one page. hubIconPath is the path the hub folder icon is keyed by (the desktop
        /// directory, or the .lnk shortcut that was clicked, so custom icons apply to the hub).
        /// </summary>
        public static LoadedPage LoadPage(FolderCatalog catalog, int pageIndex, WheelGeometry geometry, bool includeFolderIcon, string hubIconPath)
        {
            LoadedPage page = new LoadedPage();
            page.PageIndex = pageIndex;
            int capacity = geometry == null ? 0 : geometry.PageCapacity;
            if (capacity < 1) capacity = 1;
            int start = pageIndex * capacity;
            int count = catalog.Entries.Count - start;
            if (count > capacity) count = capacity;
            if (count < 0) count = 0;
            float dpiScale = geometry == null ? 1f : geometry.DpiScale;

            page.RingCount = geometry == null ? WheelLayout.GetRingCount(count) : WheelLayout.GetRingCountForCount(geometry.Width, geometry.Height, dpiScale, geometry.CenterX, geometry.CenterY, count);
            page.IconPx = count > 0 ? WheelLayout.GetIconPx(page.RingCount, dpiScale) : 0;
            // Extract at the size the icon is actually drawn (including the hover enlargement).
            int sourceSize = Math.Max(16, (int)Math.Round(page.IconPx * WheelLayout.IconTileScale * WheelLayout.HoverIconScale));

            lock (SyncRoot)
            {
                IImageList list = AcquireImageList();
                try
                {
            for (int i = 0; i < count; i++)
                    {
                        FolderEntry entry = catalog.Entries[start + i];
                        Bitmap icon = null;
                        if (entry.ExpansionItem != null && !string.IsNullOrEmpty(entry.ExpansionItem.IconSvg))
                        {
                            try
                            {
                                string svgError;
                                icon = SvgRenderer.Render(entry.ExpansionItem.IconSvg, sourceSize, out svgError);
                            }
                            catch { icon = null; }
                        }
                        if (icon == null && entry.ExpansionItem != null && entry.ExpansionItem.IconPng != null && entry.ExpansionItem.IconPng.Length > 0)
                        {
                            try
                            {
                                using (MemoryStream ms = new MemoryStream(entry.ExpansionItem.IconPng))
                                using (Image img = Image.FromStream(ms))
                                {
                                    Bitmap bmp = new Bitmap(sourceSize, sourceSize, PixelFormat.Format32bppArgb);
                                    using (Graphics g = Graphics.FromImage(bmp))
                                    {
                                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                        g.SmoothingMode = SmoothingMode.AntiAlias;
                                        g.Clear(Color.Transparent);
                                        g.DrawImage(img, 0, 0, sourceSize, sourceSize);
                                    }
                                    icon = bmp;
                                }
                            }
                            catch { icon = null; }
                        }
                        string iconSource = string.IsNullOrEmpty(entry.IconPath) ? entry.FullPath : entry.IconPath;
                        try { if (icon == null) icon = Extract(list, iconSource, sourceSize); }
                        catch { icon = null; }
                        if (icon == null && !string.IsNullOrEmpty(entry.IconPath))
                        {
                            try { icon = Extract(list, entry.FullPath, sourceSize); }
                            catch { icon = null; }
                        }
                        page.Items.Add(new WheelItem(entry, icon));
                    }
                    if (includeFolderIcon)
                    {
                        string hubPath = string.IsNullOrEmpty(hubIconPath) ? catalog.FolderPath : hubIconPath;
                        try { page.FolderIcon = Extract(list, hubPath, 256); }
                        catch { page.FolderIcon = null; }
                    }
                }
                finally
                {
                    if (list != null)
                    {
                        try { Marshal.ReleaseComObject(list); }
                        catch { }
                    }
                }
            }
            try { BuildSprites(page, dpiScale); }
            catch { page.Sprites = null; }
            return page;
        }

        /// <summary>Extracts the shell icon of any file/folder path at the requested size.</summary>
        public static Bitmap ExtractIconForPath(string path, int size)
        {
            if (string.IsNullOrEmpty(path) || size < 1) return null;
            lock (SyncRoot)
            {
                IImageList list = AcquireImageList();
                try { return Extract(list, path, size); }
                catch { return null; }
                finally
                {
                    if (list != null) { try { Marshal.ReleaseComObject(list); } catch { } }
                }
            }
        }

        /// <summary>Converts an HICON owned by someone else into an icon bitmap of the requested size.</summary>
        public static Bitmap BitmapFromHIcon(IntPtr hIcon, int size)
        {
            if (hIcon == IntPtr.Zero) return null;
            try { return FromHandle(hIcon, size); }
            catch { return null; }
        }

        /// <summary>Builds a LoadedPage (icons + pre-composited sprites) from ready-made wheel items.</summary>
        public static LoadedPage BuildPageFromItems(List<WheelItem> items, int iconPx, int ringCount, float dpiScale)
        {
            LoadedPage page = new LoadedPage();
            page.PageIndex = 0;
            page.RingCount = ringCount;
            page.IconPx = iconPx;
            if (items != null) page.Items.AddRange(items);
            try { BuildSprites(page, dpiScale); }
            catch { page.Sprites = null; }
            return page;
        }

        /// <summary>
        /// Re-composites an existing page after a live View-settings change. The extracted item icons
        /// are kept; only their tile shape, size and optional labels are regenerated.
        /// </summary>
        public static void RebuildPageSprites(LoadedPage page, float dpiScale)
        {
            if (page == null) return;
            if (page.Sprites != null)
            {
                for (int i = 0; i < page.Sprites.Length; i++)
                {
                    if (page.Sprites[i] != null) page.Sprites[i].Dispose();
                }
                page.Sprites = null;
            }
            int ringCount = page.RingCount > 0 ? page.RingCount : WheelLayout.GetRingCount(page.Items.Count);
            page.IconPx = WheelLayout.GetIconPx(ringCount, dpiScale);
            BuildSprites(page, dpiScale);
        }

        /// <summary>Composites each item's tile, icon and name label once so the per-frame paint only blits finished sprites.</summary>
        private static void BuildSprites(LoadedPage page, float dpiScale)
        {
            int n = page.Items.Count;
            if (n == 0)
            {
                page.Sprites = new Bitmap[0];
                return;
            }
            int iconSize = page.IconPx;
            float tileR = WheelLayout.TileRadius(iconSize);
            float pad = WheelLayout.SpritePadding(dpiScale);
            float gap = WheelLayout.LabelGap(dpiScale);
            float labelH = WheelLayout.LabelHeight(dpiScale);
            float labelMaxW = WheelLayout.LabelMaxWidth(iconSize, dpiScale);
            int sw;
            int sh;
            WheelLayout.GetSpriteSize(iconSize, dpiScale, out sw, out sh);
            float cx = sw * 0.5f;
            float cy = WheelLayout.SpriteTileOffsetY(iconSize, dpiScale);
            float labelY = cy + tileR + gap;
            float labelX = cx - labelMaxW * 0.5f;
            Bitmap[] sprites = new Bitmap[n];
            try
            {
                using (Font fallbackFont = new Font("Microsoft YaHei UI", Math.Max(10f, iconSize * 0.40f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font labelFont = new Font("Microsoft YaHei UI", WheelLayout.LabelFontPx(dpiScale), FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush fallbackBrush = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                using (SolidBrush labelBrush = new SolidBrush(Color.FromArgb(238, 246, 248, 253)))
                using (StringFormat sf = new StringFormat())
                using (StringFormat labelFmt = new StringFormat(StringFormat.GenericTypographic))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(25, 255, 255, 255)))
                using (Pen pen = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(1f, dpiScale)))
                using (GraphicsPath tilePath = WheelLayout.CreateTilePath(new RectangleF(cx - tileR, cy - tileR, tileR * 2f, tileR * 2f)))
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    labelFmt.Alignment = StringAlignment.Center;
                    labelFmt.LineAlignment = StringAlignment.Center;
                    labelFmt.Trimming = StringTrimming.EllipsisCharacter;
                    labelFmt.FormatFlags |= StringFormatFlags.NoWrap;
                    for (int i = 0; i < n; i++)
                    {
                        WheelItem item = page.Items[i];
                        Bitmap sprite = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb);
                        sprites[i] = sprite;
                        using (Graphics g = Graphics.FromImage(sprite))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.Clear(Color.Transparent);
                            g.FillPath(fill, tilePath);
                            g.DrawPath(pen, tilePath);
                            float drawIcon = iconSize * WheelLayout.IconTileScale;
                            if (item.Icon != null)
                            {
                                g.DrawImage(item.Icon, new RectangleF(cx - drawIcon * 0.5f, cy - drawIcon * 0.5f, drawIcon, drawIcon));
                            }
                            else
                            {
                                string glyph = FirstGlyph(item.Name);
                                g.DrawString(glyph, fallbackFont, fallbackBrush, new RectangleF(cx - drawIcon * 0.5f, cy - drawIcon * 0.5f, drawIcon, drawIcon), sf);
                            }
                            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                            if (WheelLayout.LabelMode == 0 || (item.Entry.ExpansionItem != null && item.Entry.ExpansionItem.AlwaysShowTitle))
                                g.DrawString(item.Name, labelFont, labelBrush, new RectangleF(labelX, labelY, labelMaxW, labelH), labelFmt);
                        }
                    }
                }
            }
            catch
            {
                page.Sprites = null;
                for (int i = 0; i < sprites.Length; i++)
                {
                    if (sprites[i] != null) sprites[i].Dispose();
                }
                throw;
            }
            page.Sprites = sprites;
        }

        private static string FirstGlyph(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            int i = 0;
            while (i < name.Length && (name[i] == '.' || char.IsWhiteSpace(name[i]))) i++;
            if (i >= name.Length) return "?";
            return name.Substring(i, 1).ToUpperInvariant();
        }

        private static IImageList AcquireImageList()
        {
            try
            {
                Guid iid = Native.IID_IImageList;
                IImageList list;
                int hr = Native.SHGetImageList(Native.SHIL_JUMBO, ref iid, out list);
                if (hr == 0 && list != null) return list;
            }
            catch { }
            return null;
        }

        private static Bitmap Extract(IImageList list, string path, int size)
        {
            return Extract(list, path, size, 0);
        }

        private static Bitmap Extract(IImageList list, string path, int size, int linkDepth)
        {
            // A user-chosen SVG icon always wins over the shell icon.
            try
            {
                if (CustomIcons.HasCustomIcon(path))
                {
                    Bitmap custom = CustomIcons.RenderForPath(path, size);
                    if (custom != null) return custom;
                }
            }
            catch { }

            // When the user chooses to hide shortcut arrows, the shell's .lnk icon still has
            // the arrow baked into it. Resolve the shortcut and use its target/icon location
            // instead, so both the desktop and the wheel show a clean icon.
            if (linkDepth < 8 && ShortcutArrowState.Hidden && !string.IsNullOrEmpty(path))
            {
                try
                {
                    if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        Bitmap clean = ExtractLinkTargetIcon(list, path, size, linkDepth);
                        if (clean != null) return clean;
                    }
                }
                catch { }
            }

            // .url files: the shell often returns a generic icon; honour [InternetShortcut] IconFile/IconIndex.
            try
            {
                string ext = Path.GetExtension(path);
                if (string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
                {
                    Bitmap urlIcon = ExtractUrlIcon(path, size);
                    if (urlIcon != null) return urlIcon;
                }
            }
            catch { }

            if (list != null)
            {
                Native.SHFILEINFO shfi = new Native.SHFILEINFO();
                uint infoSize = (uint)Marshal.SizeOf(typeof(Native.SHFILEINFO));
                IntPtr res = IntPtr.Zero;
                try { res = Native.SHGetFileInfo(path, 0, ref shfi, infoSize, Native.SHGFI_SYSICONINDEX); }
                catch { res = IntPtr.Zero; }
                if (res != IntPtr.Zero)
                {
                    IntPtr hIcon = IntPtr.Zero;
                    int hr = list.GetIcon(shfi.iIcon, Native.ILD_TRANSPARENT, out hIcon);
                    if (hr == 0 && hIcon != IntPtr.Zero)
                    {
                        try
                        {
                            Bitmap bmp = FromHandle(hIcon, size);
                            if (bmp != null) return bmp;
                        }
                        finally { Native.DestroyIcon(hIcon); }
                    }
                }
            }

            Native.SHFILEINFO info = new Native.SHFILEINFO();
            uint infoSize2 = (uint)Marshal.SizeOf(typeof(Native.SHFILEINFO));
            IntPtr ok = Native.SHGetFileInfo(path, 0, ref info, infoSize2, Native.SHGFI_ICON | Native.SHGFI_LARGEICON);
            if (ok != IntPtr.Zero && info.hIcon != IntPtr.Zero)
            {
                try { return FromHandle(info.hIcon, size); }
                finally { Native.DestroyIcon(info.hIcon); }
            }
            return null;
        }

        /// <summary>
        /// Extracts the icon a .lnk would show without its shortcut-arrow overlay: first its
        /// explicit icon location, then the (possibly chained) target's own shell icon.
        /// Returns null when the shortcut cannot be resolved; the caller then falls back to
        /// the regular shell icon.
        /// </summary>
        private static Bitmap ExtractLinkTargetIcon(IImageList list, string linkPath, int size, int linkDepth)
        {
            string location;
            int iconIndex;
            if (ShortcutResolver.TryGetIconLocation(linkPath, out location, out iconIndex))
            {
                string iconFile = location;
                if (!string.IsNullOrEmpty(iconFile))
                {
                    try { iconFile = Environment.ExpandEnvironmentVariables(iconFile.Trim().Trim('"')); }
                    catch { iconFile = null; }
                }
                if (!string.IsNullOrEmpty(iconFile) && File.Exists(iconFile) && !IsSameFile(iconFile, linkPath))
                {
                    Bitmap fromLocation = ExtractFromIconLocation(list, iconFile, iconIndex, size, linkDepth);
                    if (fromLocation != null) return fromLocation;
                }
            }

            string current = linkPath;
            for (int depth = 0; depth < 8; depth++)
            {
                string target = ShortcutResolver.ResolveLinkTarget(current);
                if (string.IsNullOrEmpty(target) || IsSameFile(target, current)) return null;
                try { target = Environment.ExpandEnvironmentVariables(target); } catch { }
                if (File.Exists(target) && string.Equals(Path.GetExtension(target), ".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    current = target;
                    continue;
                }
                if (File.Exists(target) || Directory.Exists(target))
                    return Extract(list, target, size, linkDepth + depth + 1);
                return null;
            }
            return null;
        }

        private static Bitmap ExtractFromIconLocation(IImageList list, string iconFile, int iconIndex, int size, int linkDepth)
        {
            if (iconIndex == 0)
            {
                Bitmap shellIcon = Extract(list, iconFile, size, linkDepth + 1);
                if (shellIcon != null) return shellIcon;
            }

            // Indexed icon resource (app.exe,3 / shell32.dll,42 ...). Ask for a large HICON and
            // let the regular scalable path bring it down to the wheel's display size.
            int request = Math.Max(size, 256);
            IntPtr[] icons = new IntPtr[1];
            int[] ids = new int[1];
            try
            {
                uint count = Native.PrivateExtractIcons(iconFile, iconIndex, request, request, icons, ids, 1, 0);
                if (count > 0 && icons[0] != IntPtr.Zero)
                {
                    try
                    {
                        Bitmap bmp = FromHandle(icons[0], size);
                        if (bmp != null) return bmp;
                    }
                    finally { Native.DestroyIcon(icons[0]); }
                }
            }
            catch { }

            IntPtr[] large = new IntPtr[1];
            try
            {
                uint count = Native.ExtractIconEx(iconFile, iconIndex, large, null, 1);
                if (count > 0 && large[0] != IntPtr.Zero)
                {
                    try
                    {
                        Bitmap bmp = FromHandle(large[0], size);
                        if (bmp != null) return bmp;
                    }
                    finally { Native.DestroyIcon(large[0]); }
                }
            }
            catch { }
            return null;
        }

        private static bool IsSameFile(string a, string b)
        {
            try
            {
                return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>Reads IconFile / IconIndex from a .url (InternetShortcut) file and extracts that icon.</summary>
        private static Bitmap ExtractUrlIcon(string urlPath, int size)
        {
            string iconFile = null;
            int iconIndex = 0;
            try
            {
                string[] lines = File.ReadAllLines(urlPath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    if (string.Equals(key, "IconFile", StringComparison.OrdinalIgnoreCase)) iconFile = val;
                    else if (string.Equals(key, "IconIndex", StringComparison.OrdinalIgnoreCase)) int.TryParse(val, out iconIndex);
                }
            }
            catch { return null; }
            if (string.IsNullOrEmpty(iconFile)) return null;
            iconFile = Environment.ExpandEnvironmentVariables(iconFile.Trim().Trim('"'));
            // Allow "IconFile=C:\\path\\app.exe,3" style values.
            int comma = iconFile.LastIndexOf(',');
            if (comma > 2 && comma < iconFile.Length - 1)
            {
                int embedded;
                if (int.TryParse(iconFile.Substring(comma + 1).Trim(), out embedded))
                {
                    iconFile = iconFile.Substring(0, comma).Trim().Trim('"');
                    iconIndex = embedded;
                }
            }
            if (iconFile.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                iconFile.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                iconFile.StartsWith("//", StringComparison.Ordinal))
                return null;
            if (!File.Exists(iconFile)) return null;
            IntPtr[] large = new IntPtr[1];
            uint count = 0;
            try { count = Native.ExtractIconEx(iconFile, iconIndex, large, null, 1); }
            catch { count = 0; }
            if (count > 0 && large[0] != IntPtr.Zero)
            {
                try
                {
                    Bitmap bmp = FromHandle(large[0], size);
                    if (bmp != null) return bmp;
                }
                finally { Native.DestroyIcon(large[0]); }
            }
            // Fall back to the shell icon of the icon source file itself.
            if (iconFile.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using (Icon ico = new Icon(iconFile))
                    using (Bitmap src = ico.ToBitmap())
                    {
                        return Scale(src, size);
                    }
                }
                catch { }
            }
            return null;
        }

        private static Bitmap FromHandle(IntPtr hIcon, int size)
        {
            try
            {
                using (Icon icon = Icon.FromHandle(hIcon))
                using (Bitmap source = icon.ToBitmap())
                {
                    return Scale(source, size);
                }
            }
            catch { return null; }
        }

        public static Bitmap Scale(Bitmap source, int size)
        {
            if (source == null || size < 1) return null;
            Bitmap target = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            try
            {
                target.SetResolution(96f, 96f);
                using (Graphics g = Graphics.FromImage(target))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    using (ImageAttributes attrs = new ImageAttributes())
                    {
                        attrs.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(source, new Rectangle(0, 0, size, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs);
                    }
                }
                return target;
            }
            catch
            {
                target.Dispose();
                return null;
            }
        }
    }
}
