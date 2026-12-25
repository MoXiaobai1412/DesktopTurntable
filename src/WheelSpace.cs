using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DesktopTurntable
{
    /// <summary>Persistent list of up to 6 pinned items shown in the first ring of the wheel space.</summary>
    public static class SpacePins
    {
        public const int MaxPins = 6;
        public static string OverrideFile;

        public static string DataFile
        {
            get
            {
                if (!string.IsNullOrEmpty(OverrideFile)) return OverrideFile;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTurntable", "space.txt");
            }
        }

        private static bool TryParseHttpUrl(string value, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrEmpty(value)) return false;
            Uri parsed;
            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out parsed)) return false;
            if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(parsed.Host)) return false;
            uri = parsed;
            return true;
        }

        private static string CanonicalHttpUrl(Uri uri)
        {
            string text = uri.AbsoluteUri;
            if (string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
                uri.AbsolutePath == "/" && text.EndsWith("/", StringComparison.Ordinal))
                text = text.Substring(0, text.Length - 1);
            return text;
        }

        /// <summary>True when the stored entry is an absolute http/https URL.</summary>
        public static bool IsWebUrl(string value)
        {
            Uri uri;
            return TryParseHttpUrl(value, out uri);
        }

        /// <summary>
        /// Normalizes a user-entered web address. A missing scheme gets https://.
        /// Only http/https URLs with a host are accepted; local paths return false.
        /// </summary>
        public static bool TryNormalizeWebUrl(string input, out string normalized)
        {
            normalized = "";
            if (string.IsNullOrEmpty(input)) return false;
            string text = input.Trim();
            if (text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"')
                text = text.Substring(1, text.Length - 2).Trim();
            if (text.Length == 0) return false;
            if (text.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                if (text.StartsWith("\\\\", StringComparison.Ordinal) ||
                    (text.Length > 1 && char.IsLetter(text[0]) && text[1] == ':')) return false;
                // A bare "host:port" is fine, but other schemes (mailto:, javascript:, ...)
                // must not become "https://mailto:...".
                int colon = text.IndexOf(':');
                int pathStart = text.IndexOfAny(new char[] { '/', '?', '#' });
                if (colon >= 0 && (pathStart < 0 || colon < pathStart))
                {
                    string afterColon = text.Substring(colon + 1);
                    if (afterColon.Length == 0 || !char.IsDigit(afterColon[0])) return false;
                }
                text = "https://" + text;
            }
            Uri uri;
            if (!TryParseHttpUrl(text, out uri)) return false;
            normalized = CanonicalHttpUrl(uri);
            return true;
        }

        private static bool SamePin(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            string na, nb;
            if (IsWebUrl(a) && IsWebUrl(b) && TryNormalizeWebUrl(a, out na) && TryNormalizeWebUrl(b, out nb))
                return string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
            return false;
        }

        public static List<string> Load()
        {
            List<string> result = new List<string>();
            try
            {
                string file = DataFile;
                if (!File.Exists(file)) return result;
                string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                for (int i = 0; i < lines.Length && result.Count < MaxPins; i++)
                {
                    string line = (lines[i] ?? "").Trim();
                    if (line.Length == 0) continue;
                    string normalizedUrl;
                    if (TryNormalizeWebUrl(line, out normalizedUrl)) line = normalizedUrl;
                    bool duplicate = false;
                    for (int j = 0; j < result.Count; j++)
                        if (SamePin(result[j], line)) { duplicate = true; break; }
                    if (!duplicate) result.Add(line);
                }
            }
            catch (Exception ex) { AppLog.Error("Load space pins failed", ex); }
            return result;
        }

        public static List<string> Normalize(List<string> paths)
        {
            List<string> clean = new List<string>();
            if (paths == null) return clean;
            for (int i = 0; i < paths.Count && clean.Count < MaxPins; i++)
            {
                string line = (paths[i] ?? "").Trim();
                if (line.Length == 0) continue;
                string normalizedUrl;
                if (TryNormalizeWebUrl(line, out normalizedUrl)) line = normalizedUrl;
                bool duplicate = false;
                for (int j = 0; j < clean.Count; j++)
                    if (SamePin(clean[j], line)) { duplicate = true; break; }
                if (!duplicate) clean.Add(line);
            }
            return clean;
        }

        public static bool Save(List<string> paths)
        {
            try
            {
                List<string> clean = Normalize(paths);
                string file = DataFile;
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < clean.Count; i++) sb.AppendLine(clean[i]);
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Save space pins failed", ex);
                return false;
            }
        }

        /// <summary>Adds a file/folder path or a web URL. Returns false with a user-facing message when it is invalid, full, duplicate or missing.</summary>
        public static bool TryAdd(string path, out string message)
        {
            message = "";
            try
            {
                if (string.IsNullOrEmpty(path)) { message = "路径无效。"; return false; }
                string input = path.Trim().Trim('"');
                if (input.Length == 0) { message = "路径无效。"; return false; }
                string full;
                string normalizedUrl;
                if (TryNormalizeWebUrl(input, out normalizedUrl)) full = normalizedUrl;
                else
                {
                    try { full = System.IO.Path.GetFullPath(input); }
                    catch { message = "路径无效。"; return false; }
                    if (!Directory.Exists(full) && !File.Exists(full)) { message = "找不到要固定的文件夹或应用。"; return false; }
                }
                List<string> list = Load();
                for (int i = 0; i < list.Count; i++)
                {
                    if (SamePin(list[i], full))
                    {
                        message = "「" + SpacePinStore.EffectiveName(full) + "」已经在转盘空间里了。";
                        return false;
                    }
                }
                if (list.Count >= MaxPins)
                {
                    message = "最多只能固定 " + MaxPins + " 个常用项，请先在桌面转盘控制面板的「转盘空间」页移除一个。";
                    return false;
                }
                list.Add(full);
                if (!Save(list)) { message = "保存失败，请检查 " + DataFile + " 是否可写。"; return false; }
                message = "已固定到转盘空间：「" + SpacePinStore.EffectiveName(full) + "」（" + list.Count + "/" + MaxPins + "）";
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Pin to space failed: " + path, ex);
                message = "固定失败：" + ex.Message;
                return false;
            }
        }

        public static string DisplayNameOf(string path)
        {
            try
            {
                Uri uri;
                if (TryParseHttpUrl(path, out uri))
                {
                    string host = uri.Host ?? "";
                    if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host.Substring(4);
                    if (host.Length == 0) host = uri.ToString();
                    if (!uri.IsDefaultPort) host = host + ":" + uri.Port.ToString();
                    return host;
                }
                if (Directory.Exists(path)) return Path.GetFileName(path.TrimEnd('\\', '/'));
                string stem = Path.GetFileNameWithoutExtension(path);
                return string.IsNullOrEmpty(stem) ? Path.GetFileName(path) : stem;
            }
            catch { return path; }
        }

        /// <summary>Draws a crisp rounded-square web icon tinted deterministically from the host name.</summary>
        public static Bitmap CreateUrlIcon(int size, string url)
        {
            if (size < 8) size = 8;
            Uri uri = null;
            TryParseHttpUrl(url, out uri);
            string host = uri == null ? (url ?? "") : uri.Host.ToLowerInvariant();
            uint hash = 2166136261u;
            for (int i = 0; i < host.Length; i++) { hash ^= (byte)host[i]; hash *= 16777619u; }
            Color c1, c2;
            switch ((int)(hash % 6u))
            {
                case 1: c1 = Color.FromArgb(109, 40, 217); c2 = Color.FromArgb(219, 39, 119); break;
                case 2: c1 = Color.FromArgb(13, 148, 136); c2 = Color.FromArgb(34, 211, 238); break;
                case 3: c1 = Color.FromArgb(234, 88, 12); c2 = Color.FromArgb(245, 158, 11); break;
                case 4: c1 = Color.FromArgb(225, 29, 72); c2 = Color.FromArgb(251, 113, 133); break;
                case 5: c1 = Color.FromArgb(79, 70, 229); c2 = Color.FromArgb(139, 92, 246); break;
                default: c1 = Color.FromArgb(37, 99, 235); c2 = Color.FromArgb(6, 182, 212); break;
            }
            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float pad = size * 0.035f;
                RectangleF rect = new RectangleF(pad, pad, size - pad * 2f, size - pad * 2f);
                float d = size * 0.46f;
                float x = rect.X, y = rect.Y, rw = rect.Width, rh = rect.Height;
                using (GraphicsPath shape = new GraphicsPath())
                {
                    shape.AddArc(x, y, d, d, 180, 90);
                    shape.AddArc(x + rw - d, y, d, d, 270, 90);
                    shape.AddArc(x + rw - d, y + rh - d, d, d, 0, 90);
                    shape.AddArc(x, y + rh - d, d, d, 90, 90);
                    shape.CloseFigure();
                    using (LinearGradientBrush brush = new LinearGradientBrush(rect, c1, c2, 45f))
                        g.FillPath(brush, shape);
                    GraphicsState saved = g.Save();
                    g.SetClip(shape);
                    using (SolidBrush sheen = new SolidBrush(Color.FromArgb(32, 255, 255, 255)))
                        g.FillEllipse(sheen, x - rw * 0.12f, y - rh * 0.32f, rw * 1.24f, rh * 0.72f);
                    g.Restore(saved);
                }
                float cx = size / 2f, cy = size / 2f, radius = size * 0.245f;
                using (Pen pen = new Pen(Color.FromArgb(245, 255, 255, 255), Math.Max(1.25f, size * 0.052f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2f, radius * 2f);
                    g.DrawEllipse(pen, cx - radius * 0.5f, cy - radius, radius, radius * 2f);
                    g.DrawLine(pen, cx - radius, cy, cx + radius, cy);
                }
            }
            return bmp;
        }
    }

    /// <summary>Chooses the configured browser (when it exists) or asks the shell to open a URL with the system default.</summary>
    public static class WebLinkLauncher
    {
        /// <summary>True when the configured browser points to an existing executable.</summary>
        public static bool IsUsableBrowser(string browserPath)
        {
            try
            {
                string browser = (browserPath ?? "").Trim().Trim('"');
                return browser.Length > 0 && string.Equals(Path.GetExtension(browser), ".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(browser);
            }
            catch { return false; }
        }

        public static ProcessStartInfo CreateStartInfo(string url, string preferredBrowserPath)
        {
            string normalized;
            if (!SpacePins.TryNormalizeWebUrl(url, out normalized))
                throw new ArgumentException("无效的网址。", "url");
            string browser = (preferredBrowserPath ?? "").Trim().Trim('"');
            if (IsUsableBrowser(browser))
            {
                return new ProcessStartInfo
                {
                    FileName = browser,
                    Arguments = "\"" + normalized.Replace("\"", "\\\"") + "\"",
                    UseShellExecute = true
                };
            }
            return new ProcessStartInfo { FileName = normalized, UseShellExecute = true };
        }
    }

    /// <summary>Handles the shell context-menu "固定到转盘" command (--pin-space "path").</summary>
    public static class SpacePinCommand
    {
        public const string HiddenWindowTitle = "DesktopTurntable.HiddenWindow";
        public const int CopyDataMagic = 0x44545031;

        public static int PinToSpace(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return 1;
                string full;
                try { full = Path.GetFullPath(path.Trim().Trim('"')); }
                catch { return 1; }
                if (!Directory.Exists(full) && !File.Exists(full)) return 1;
                IntPtr target = Native.FindWindow(null, HiddenWindowTitle);
                if (target != IntPtr.Zero)
                {
                    // Hand the path to the running tray app so it can update and show a balloon.
                    byte[] data = Encoding.Unicode.GetBytes(full + "\0");
                    IntPtr buf = IntPtr.Zero;
                    IntPtr cdsPtr = IntPtr.Zero;
                    try
                    {
                        buf = Marshal.AllocHGlobal(data.Length);
                        Marshal.Copy(data, 0, buf, data.Length);
                        Native.COPYDATASTRUCT cds = new Native.COPYDATASTRUCT();
                        cds.dwData = new IntPtr(CopyDataMagic);
                        cds.cbData = data.Length;
                        cds.lpData = buf;
                        cdsPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.COPYDATASTRUCT)));
                        Marshal.StructureToPtr(cds, cdsPtr, false);
                        IntPtr result;
                        Native.SendMessageTimeout(target, Native.WM_COPYDATA, IntPtr.Zero, cdsPtr, Native.SMTO_ABORTIFHUNG, 1500, out result);
                        if (result != IntPtr.Zero) return 0;
                    }
                    finally
                    {
                        if (cdsPtr != IntPtr.Zero) Marshal.FreeHGlobal(cdsPtr);
                        if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                    }
                }
                string message;
                SpacePins.TryAdd(full, out message);
                return 0;
            }
            catch (Exception ex)
            {
                AppLog.Error("Pin command failed", ex);
                return 1;
            }
        }

        /// <summary>Decodes a WM_COPYDATA payload carrying a path; returns null when it is not ours.</summary>
        public static string DecodeCopyData(IntPtr lParam)
        {
            try
            {
                if (lParam == IntPtr.Zero) return null;
                Native.COPYDATASTRUCT cds = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.COPYDATASTRUCT));
                if (cds.dwData != new IntPtr(CopyDataMagic) || cds.cbData <= 0 || cds.lpData == IntPtr.Zero) return null;
                byte[] data = new byte[cds.cbData];
                Marshal.Copy(cds.lpData, data, 0, data.Length);
                string text = Encoding.Unicode.GetString(data).TrimEnd('\0');
                return text;
            }
            catch { return null; }
        }
    }

    public sealed class OpenWindowInfo
    {
        public IntPtr Hwnd;
        public string Title;
        public string ProcessPath;
        public int ProcessId;
    }

    /// <summary>Builds the wheel-space page: pinned favourites first, then currently open windows.</summary>
    public static class WheelSpaceBuilder
    {
        /// <summary>Maximum number of open windows kept across all pages (the ring shows 18 per page).</summary>
        public const int MaxSpaceWindows = 48;

#if TESTHOOKS
        internal static List<OpenWindowInfo> TestWindows;
#endif

        public static LoadedPage Build(WheelGeometry geometry, out int pinCount, out int windowCount)
        {
            int residents;
            return BuildCore(geometry, false, out pinCount, out windowCount, out residents);
        }

        /// <summary>Builds the wheel space including always-present resident plugins.</summary>
        public static LoadedPage Build(WheelGeometry geometry, out int pinCount, out int windowCount, out int residentCount)
        {
            return BuildCore(geometry, true, out pinCount, out windowCount, out residentCount);
        }

        private static LoadedPage BuildCore(WheelGeometry geometry, bool includeResidents, out int pinCount, out int windowCount, out int residentCount)
        {
            float dpi = geometry == null ? 1f : geometry.DpiScale;
            int iconPx = WheelLayout.SpaceIconPx(dpi);
            int sourceSize = Math.Max(16, (int)Math.Round(iconPx * WheelLayout.IconTileScale * WheelLayout.HoverIconScale));
            List<WheelItem> items = new List<WheelItem>();

            List<string> pins = SpacePins.Load();
            for (int i = 0; i < pins.Count && items.Count < WheelLayout.SpacePinCap; i++)
            {
                string path = pins[i];
                try
                {
                    FolderEntry entry = new FolderEntry();
                    WheelItem item = null;
                    SpacePinProfile profile = SpacePinStore.Get(path);
                    Bitmap customIcon = null;
                    if (!string.IsNullOrEmpty(profile.IconId))
                    {
                        customIcon = CustomIconLibrary.Render(profile.IconId, sourceSize);
                    }
                    bool hasCustomName = !string.IsNullOrEmpty(profile.DisplayName);
                    if (SpacePins.IsWebUrl(path))
                    {
                        string label = SpacePins.DisplayNameOf(path);
                        entry.Name = label;
                        entry.DisplayName = hasCustomName ? profile.DisplayName : label;
                        entry.FullPath = path;
                        entry.IsDirectory = false;
                        item = new WheelItem(entry, customIcon ?? SpacePins.CreateUrlIcon(sourceSize, path));
                        item.SpaceKind = WheelItem.KindSpaceUrl;
                    }
                    else if (Directory.Exists(path))
                    {
                        DirectoryInfo di = new DirectoryInfo(path);
                        entry.Name = di.Name;
                        entry.DisplayName = hasCustomName ? profile.DisplayName : di.Name;
                        entry.FullPath = di.FullName;
                        entry.IsDirectory = true;
                        item = new WheelItem(entry, customIcon ?? IconExtractor.ExtractIconForPath(di.FullName, sourceSize));
                        item.SpaceKind = WheelItem.KindSpaceFolder;
                    }
                    else if (File.Exists(path))
                    {
                        FileInfo fi = new FileInfo(path);
                        entry.Name = fi.Name;
                        string stem = Path.GetFileNameWithoutExtension(fi.Name);
                        entry.DisplayName = hasCustomName ? profile.DisplayName : (string.IsNullOrEmpty(stem) ? fi.Name : stem);
                        entry.FullPath = fi.FullName;
                        entry.IsDirectory = false;
                        bool folderLink = false;
                        if (string.Equals(fi.Extension, ".lnk", StringComparison.OrdinalIgnoreCase))
                        {
                            try { folderLink = !string.IsNullOrEmpty(ShortcutResolver.ResolveFolder(fi.FullName)); }
                            catch { folderLink = false; }
                        }
                        item = new WheelItem(entry, customIcon ?? IconExtractor.ExtractIconForPath(fi.FullName, sourceSize));
                        item.SpaceKind = folderLink ? WheelItem.KindSpaceFolder : WheelItem.KindSpaceApp;
                    }
                    if (item == null && customIcon != null) customIcon.Dispose();
                    if (item != null) items.Add(item);
                }
                catch (Exception ex) { AppLog.Error("Build space pin failed: " + path, ex); }
            }
            pinCount = items.Count;
            residentCount = 0;
            if (includeResidents)
            {
                WheelItem settingsItem = ResidentPlugins.CreateSettingsItem(dpi, iconPx, sourceSize);
                if (settingsItem != null)
                {
                    items.Add(settingsItem);
                    residentCount = 1;
                }
            }

            List<OpenWindowInfo> windows = EnumerateWindows();
            for (int i = 0; i < windows.Count && items.Count < pinCount + residentCount + MaxSpaceWindows; i++)
            {
                OpenWindowInfo w = windows[i];
                if (w == null || w.Hwnd == IntPtr.Zero) continue;
                FolderEntry entry = new FolderEntry();
                string title = (w.Title ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (title.Length == 0) continue;
                entry.Name = title;
                entry.DisplayName = title;
                entry.FullPath = w.ProcessPath ?? "";
                entry.IsDirectory = false;
                Bitmap icon = null;
                try
                {
                    if (!string.IsNullOrEmpty(w.ProcessPath)) icon = IconExtractor.ExtractIconForPath(w.ProcessPath, sourceSize);
                    if (icon == null)
                    {
                        IntPtr hIcon = Native.GetWindowClassIcon(w.Hwnd, Native.GCL_HICON);
                        if (hIcon == IntPtr.Zero)
                        {
                            try
                            {
                                IntPtr res = IntPtr.Zero;
                                Native.SendMessageTimeout(w.Hwnd, Native.WM_GETICON, new IntPtr(Native.ICON_BIG), IntPtr.Zero, 2, 150, out res);
                                if (res != IntPtr.Zero) hIcon = res;
                            }
                            catch { }
                        }
                        if (hIcon != IntPtr.Zero) icon = IconExtractor.BitmapFromHIcon(hIcon, sourceSize);
                    }
                }
                catch { }
                WheelItem item = new WheelItem(entry, icon);
                item.SpaceKind = WheelItem.KindSpaceWindow;
                item.WindowHandle = w.Hwnd;
                // Ask the expansion registry (built-in browser tabs + plugin DLLs) whether
                // hovering this window should open a second-layer expansion.
                WheelExpansionContext context = new WheelExpansionContext();
                context.WindowHandle = w.Hwnd;
                context.ProcessId = w.ProcessId;
                context.ProcessPath = w.ProcessPath ?? "";
                try { context.ProcessName = Path.GetFileName(context.ProcessPath) ?? ""; }
                catch { context.ProcessName = ""; }
                context.WindowTitle = title;
                context.DpiScale = dpi;
                context.IconPx = iconPx;
                item.Expansion = WheelExpansionRegistry.Resolve(context);
                items.Add(item);
            }
            windowCount = items.Count - pinCount - residentCount;
            return IconExtractor.BuildPageFromItems(items, iconPx, 2, dpi);
        }

        private static List<OpenWindowInfo> EnumerateWindows()
        {
            List<OpenWindowInfo> result = new List<OpenWindowInfo>();
#if TESTHOOKS
            if (TestWindows != null)
            {
                for (int i = 0; i < TestWindows.Count && i < 64; i++)
                {
                    OpenWindowInfo t = TestWindows[i];
                    if (t != null) result.Add(t);
                }
                return result;
            }
#endif
            int selfPid = Process.GetCurrentProcess().Id;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Native.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    try
                    {
                        if (result.Count >= 64) return true;
                        if (!IsCandidateWindow(hwnd)) return true;
                        uint pid;
                        Native.GetWindowThreadProcessId(hwnd, out pid);
                        if (pid == 0 || pid == (uint)selfPid) return true;
                        string exe = GetProcessPath(pid);
                        if (!string.IsNullOrEmpty(exe) && exe.EndsWith("\\DesktopTurntable.exe", StringComparison.OrdinalIgnoreCase)) return true;
                        string title = GetWindowTitle(hwnd);
                        if (string.IsNullOrEmpty(title)) return true;
                        string key;
                        if (!string.IsNullOrEmpty(exe) && !exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                            key = exe;
                        else
                            key = "hwnd:" + hwnd.ToInt64();
                        if (!seen.Add(key)) return true;
                        OpenWindowInfo info = new OpenWindowInfo();
                        info.Hwnd = hwnd;
                        info.Title = title;
                        info.ProcessPath = exe;
                        info.ProcessId = (int)pid;
                        result.Add(info);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception ex) { AppLog.Error("Enumerate windows failed", ex); }
            return result;
        }

        private static bool IsCandidateWindow(IntPtr hwnd)
        {
            try
            {
                if (!Native.IsWindowVisible(hwnd)) return false;
                int exStyle = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
                if ((exStyle & Native.WS_EX_TOOLWINDOW) != 0) return false;
                if (Native.GetWindow(hwnd, Native.GW_OWNER) != IntPtr.Zero) return false;
                if (Native.GetWindowTextLength(hwnd) <= 0) return false;
                string cls = GetWindowClass(hwnd);
                if (cls.Length == 0 || IsShellClass(cls)) return false;
                try
                {
                    int cloaked;
                    if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return false;
                }
                catch { }
                return true;
            }
            catch { return false; }
        }

        private static bool IsShellClass(string cls)
        {
            switch (cls)
            {
                case "Progman":
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                case "Windows.UI.Core.CoreWindow":
                case "ForegroundStaging":
                case "MultitaskingViewFrame":
                case "XamlExplorerHostIslandWindow":
                case "Shell_InputSwitchTopLevelWindow":
                case "SysShadow":
                case "tooltips_class32":
                    return true;
            }
            return false;
        }

        private static string GetWindowClass(IntPtr hwnd)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int n = Native.GetClassName(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString(0, n) : "";
            }
            catch { return ""; }
        }

        private static string GetWindowTitle(IntPtr hwnd)
        {
            try
            {
                int len = Native.GetWindowTextLength(hwnd);
                if (len <= 0) return null;
                StringBuilder sb = new StringBuilder(len + 2);
                int n = Native.GetWindowText(hwnd, sb, sb.Capacity);
                if (n <= 0) return null;
                return sb.ToString(0, n);
            }
            catch { return null; }
        }

        private static string GetProcessPath(uint pid)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (h == IntPtr.Zero) return null;
                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (Native.QueryFullProcessImageName(h, 0, sb, ref size) && size > 0) return sb.ToString(0, size);
                return null;
            }
            catch { return null; }
            finally
            {
                if (h != IntPtr.Zero) { try { Native.CloseHandle(h); } catch { } }
            }
        }
    }

    /// <summary>Brings an open window to the foreground (used by the wheel space second ring).</summary>
    public static class WindowSwitcher
    {
        public static void SwitchTo(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                if (!Native.IsWindow(hwnd)) return;
                if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
                else Native.ShowWindow(hwnd, Native.SW_SHOW);
                Native.SwitchToThisWindow(hwnd, true);
                Native.SetForegroundWindow(hwnd);
            }
            catch (Exception ex) { AppLog.Error("Switch window failed", ex); }
        }

        /// <summary>Asks the window to close (WM_CLOSE); the application can still prompt to save.</summary>
        public static void Close(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                if (Native.IsWindow(hwnd)) Native.PostMessage(hwnd, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex) { AppLog.Error("Close window failed", ex); }
        }
    }

    /// <summary>Snapshot of the machine's physical radio states.</summary>
    internal sealed class RadioSnapshot
    {
        public bool Ok;
        public bool HasWifi;
        public bool WifiOn;
        public bool HasBluetooth;
        public bool BluetoothOn;
    }

    /// <summary>Queries and switches WLAN / Bluetooth radios via the WinRT Radio API (through Windows PowerShell).</summary>
    internal static class SystemRadio
    {
        private static readonly object SyncRoot = new object();
        private static RadioSnapshot _cache;
        private static long _cacheTick;

        private const string AwaitHelpers =
            "Add-Type -AssemblyName System.Runtime.WindowsRuntime\n" +
            "$asTaskGeneric=([System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0]\n" +
            "function Await($WinRtTask,$ResultType){$asTask=$asTaskGeneric.MakeGenericMethod($ResultType);$netTask=$asTask.Invoke($null,@($WinRtTask));$netTask.Wait(-1)|Out-Null;$netTask.Result}\n" +
            "$null=[Windows.Devices.Radios.Radio,Windows.System.Devices,ContentType=WindowsRuntime]\n" +
            "$radios=Await ([Windows.Devices.Radios.Radio]::GetRadiosAsync()) ([System.Collections.Generic.IReadOnlyList[Windows.Devices.Radios.Radio]])\n";

        private static string QueryScript
        {
            get
            {
                return "$ErrorActionPreference='Stop'\n$ProgressPreference='SilentlyContinue'\n" + AwaitHelpers +
                    "foreach($r in $radios){Write-Output ('DTSTATE|'+$r.Kind+'|'+$r.State)}\n";
            }
        }

        private static string SetScript(string kinds, bool on)
        {
            string target = on ? "On" : "Off";
            return "$ErrorActionPreference='Stop'\n$ProgressPreference='SilentlyContinue'\n" + AwaitHelpers +
                "$want=[Windows.Devices.Radios.RadioState]::" + target + "\n" +
                "foreach($r in $radios){if('" + kinds + "' -match [regex]::Escape($r.Kind.ToString())){try{$null=Await ($r.SetRadioStateAsync($want)) ([Windows.Devices.Radios.RadioAccessStatus]);Write-Output ('DTSET|'+$r.Kind+'|ok')}catch{Write-Output ('DTSET|'+$r.Kind+'|'+$_.Exception.Message)}}}\n";
        }

        private static string Run(string script)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                    Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return "";
                    string output = p.StandardOutput.ReadToEnd();
                    string err = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(8000))
                    {
                        try { p.Kill(); } catch { }
                        return output;
                    }
                    if (!string.IsNullOrEmpty(err)) AppLog.Error("Radio helper error: " + err.Trim(), null);
                    return output;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Radio helper failed", ex);
                return "";
            }
        }

        public static RadioSnapshot Get(bool refresh)
        {
            lock (SyncRoot)
            {
                long now = Environment.TickCount;
                if (!refresh && _cache != null && unchecked(now - _cacheTick) >= 0 && unchecked(now - _cacheTick) < 1200) return _cache;
                RadioSnapshot snap = new RadioSnapshot();
                string output = Run(QueryScript);
                string[] lines = (output ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string[] parts = lines[i].Trim().Split('|');
                    if (parts.Length < 3 || parts[0] != "DTSTATE") continue;
                    snap.Ok = true;
                    bool on = string.Equals(parts[2], "On", StringComparison.OrdinalIgnoreCase);
                    if (string.Equals(parts[1], "WiFi", StringComparison.OrdinalIgnoreCase)) { snap.HasWifi = true; snap.WifiOn = on; }
                    else if (string.Equals(parts[1], "Bluetooth", StringComparison.OrdinalIgnoreCase)) { snap.HasBluetooth = true; snap.BluetoothOn = on; }
                }
                _cache = snap;
                _cacheTick = now;
                return snap;
            }
        }

        public static bool SetWifi(bool on)
        {
            Run(SetScript("WiFi", on));
            bool ok = false;
            for (int i = 0; i < 12; i++)
            {
                Thread.Sleep(150);
                RadioSnapshot s = Get(true);
                if (s.HasWifi && s.WifiOn == on) { ok = true; break; }
            }
            lock (SyncRoot) { _cache = null; }
            return ok;
        }

        public static bool SetAllRadios(bool on)
        {
            Run(SetScript("WiFi|Bluetooth", on));
            bool ok = false;
            for (int i = 0; i < 12; i++)
            {
                Thread.Sleep(150);
                RadioSnapshot s = Get(true);
                bool wifiMatch = !s.HasWifi || s.WifiOn == on;
                bool btMatch = !s.HasBluetooth || s.BluetoothOn == on;
                if (s.Ok && wifiMatch && btMatch) { ok = true; break; }
            }
            lock (SyncRoot) { _cache = null; }
            return ok;
        }

        public static RadioSnapshot Cached() { return Get(false); }
    }

    /// <summary>The first resident wheel-space plugin: quick Windows toggles in the second ring.</summary>
    public sealed class SettingsExpansion : WheelExpansion
    {
        public override string Id { get { return "builtin-settings"; } }
        public override string DisplayName { get { return "设置"; } }
        public override bool Matches(WheelExpansionContext context) { return false; }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            RadioSnapshot radios = SystemRadio.Cached();
            bool airplane = radios.Ok && !radios.WifiOn && (!radios.HasBluetooth || !radios.BluetoothOn);
            List<WheelExpansionItem> list = new List<WheelExpansionItem>();
            if (radios.HasWifi) list.Add(Make("wifi", "WLAN " + (radios.WifiOn ? "开" : "关"), radios.WifiOn));
            if (radios.Ok && (radios.HasWifi || radios.HasBluetooth))
                list.Add(Make("airplane", "飞行模式 " + (airplane ? "开" : "关"), airplane));
            if (SystemEnergySaver.IsSupported)
            {
                bool on = SystemEnergySaver.IsOn();
                list.Add(Make("energy", "节能模式 " + (on ? "开" : "关"), on));
            }
            if (SystemNightLight.IsSupported)
            {
                bool on = SystemNightLight.IsOn();
                list.Add(Make("night", "夜间模式 " + (on ? "开" : "关"), on));
            }
            // Game mode only matters for advanced mode; hide it while advanced mode is off.
            if (AppSettings.IsAdvancedSpaceEnabled())
            {
                bool game = AppSettings.IsGameModeOn();
                list.Add(Make("game", "游戏模式 " + (game ? "开" : "关"), game));
            }
            int brightness;
            if (SystemBrightness.TryGet(out brightness)) list.Add(MakeSlider("brightness", "亮度", brightness));
            int volume;
            if (SystemVolume.TryGet(out volume)) list.Add(MakeSlider("volume", "音量", volume));
            return list;
        }

        public override bool Adjust(WheelExpansionContext context, WheelExpansionItem item, int steps)
        {
            if (item == null) return false;
            string key = item.Data as string;
            if (key == "brightness")
            {
                // The brightness value on the arc is the source of truth while
                // scrolling. Hardware writes are slow on WMI-only panels, so
                // update the percentage immediately and coalesce writes on a
                // worker instead of blocking the UI for every wheel notch.
                int current = Math.Max(0, Math.Min(100, (int)Math.Round(item.ArcProgress * 100f)));
                int next = SystemBrightness.NextPercent(current, steps);
                item.ArcProgress = next / 100f;
                SystemBrightness.RequestSet(next);
                return true;
            }
            if (key == "volume")
            {
                int current;
                if (!SystemVolume.TryGet(out current)) return false;
                int next = Math.Max(0, Math.Min(100, current + steps * 5));
                if (!SystemVolume.TrySet(next)) return false;
                item.ArcProgress = next / 100f;
                return true;
            }
            return false;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            string key = item == null ? "" : item.Data as string;
            try
            {
                if (key == "wifi")
                {
                    RadioSnapshot s = SystemRadio.Cached();
                    if (!s.HasWifi) return;
                    SystemRadio.SetWifi(!s.WifiOn);
                }
                else if (key == "airplane")
                {
                    RadioSnapshot s = SystemRadio.Cached();
                    bool allOn = (s.HasWifi && s.WifiOn) || (s.HasBluetooth && s.BluetoothOn);
                    SystemRadio.SetAllRadios(!allOn);
                }
                else if (key == "game")
                {
                    AppSettings.SetGameModeOn(!AppSettings.IsGameModeOn());
                }
                else if (key == "energy")
                {
                    SystemEnergySaver.Set(!SystemEnergySaver.IsOn());
                }
                else if (key == "night")
                {
                    SystemNightLight.Set(!SystemNightLight.IsOn());
                }
            }
            catch (Exception ex) { AppLog.Error("Settings expansion action failed: " + key, ex); }
        }

        private static WheelExpansionItem MakeSlider(string key, string title, int percent)
        {
            WheelExpansionItem it = Make(key, title, true);
            it.ArcProgress = Math.Max(0, Math.Min(100, percent)) / 100f;
            it.WheelAdjustable = true;
            return it;
        }

        private static WheelExpansionItem Make(string key, string title, bool on)
        {
            string accent = key == "wifi" ? (on ? "#2563EB" : "#8A94A6")
                : key == "airplane" ? (on ? "#F59E0B" : "#8A94A6")
                : key == "energy" ? (on ? "#16A34A" : "#8A94A6")
                : key == "night" ? (on ? "#6D28D9" : "#8A94A6")
                : key == "game" ? (on ? "#7C3AED" : "#8A94A6")
                : key == "brightness" ? "#0284C7"
                : key == "volume" ? "#0D9488"
                : (on ? "#7C3AED" : "#8A94A6");
            string glyph;
            if (key == "wifi")
            {
                glyph = "<circle cx='32' cy='45' r='4.5' fill='#fff'/>" +
                    "<path d='M18 34 Q32 20 46 34' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round'/>" +
                    "<path d='M12 27 Q32 8 52 27' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round'/>";
            }
            else if (key == "airplane")
            {
                glyph = "<path d='M32 12 L36 26 L53 34 L53 38 L36 34 L34 48 L42 53 L42 56 L32 53 L22 56 L22 53 L30 48 L28 34 L11 38 L11 34 L28 26 Z' fill='#fff'/>";
            }
            else if (key == "energy")
            {
                glyph = "<path d='M36 7 L15 35 H29 L25 57 L49 26 H34 Z' fill='#fff'/>";
            }
            else if (key == "night")
            {
                glyph = "<path d='M41 10 A23 23 0 1 0 54 42 A18 18 0 0 1 41 10 Z' fill='#fff'/>";
            }
            else if (key == "brightness")
            {
                glyph = "<circle cx='32' cy='32' r='10' fill='#fff'/>" +
                    "<path d='M32 8 V15 M32 49 V56 M8 32 H15 M49 32 H56 M15 15 L20 20 M44 44 L49 49 M49 15 L44 20 M20 44 L15 49' fill='none' stroke='#fff' stroke-width='4.5' stroke-linecap='round'/>";
            }
            else if (key == "volume")
            {
                glyph = "<path d='M10 26 H21 L35 15 V49 L21 38 H10 Z' fill='#fff'/>" +
                    "<path d='M42 24 Q50 32 42 40 M48 17 Q62 32 48 47' fill='none' stroke='#fff' stroke-width='4.5' stroke-linecap='round'/>";
            }
            else
            {
                glyph = "<rect x='11' y='22' width='42' height='24' rx='11' fill='#fff'/>" +
                    "<rect x='21' y='32.5' width='12' height='3.5' rx='1.7' fill='" + accent + "'/>" +
                    "<rect x='25.2' y='28.3' width='3.6' height='12' rx='1.7' fill='" + accent + "'/>" +
                    "<circle cx='40' cy='31' r='2.4' fill='" + accent + "'/><circle cx='44.5' cy='36.5' r='2.4' fill='" + accent + "'/>";
            }
            string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='" + accent + "'/>" + glyph +
                (on ? "" : "<path d='M14 14 L50 50' stroke='#fff' stroke-width='5' stroke-linecap='round'/>") + "</svg>";
            WheelExpansionItem it = new WheelExpansionItem();
            it.Title = title;
            it.Data = key;
            it.IconSvg = svg;
            it.HoverActivate = false;
            return it;
        }
    }

    /// <summary>Factory for always-present wheel-space plugins.</summary>
    public static class ResidentPlugins
    {
        /// <summary>Non-window sentinel so a resident plugin can expand and switch levels like a window entry.</summary>
        public static readonly IntPtr ResidentWindowHandle = new IntPtr(-107);

        public static WheelItem CreateSettingsItem(float dpi, int iconPx, int sourceSize)
        {
            try
            {
                SettingsExpansion expansion = new SettingsExpansion();
                WheelExpansionContext ctx = new WheelExpansionContext();
                ctx.ProcessName = "DesktopTurntable";
                ctx.WindowTitle = "设置";
                ctx.WindowHandle = ResidentWindowHandle;
                ctx.DpiScale = dpi;
                ctx.IconPx = iconPx;
                WheelExpansionTarget target = new WheelExpansionTarget();
                target.Expansion = expansion;
                target.Context = ctx;

                FolderEntry entry = new FolderEntry();
                entry.Name = "设置";
                entry.DisplayName = "设置";
                entry.FullPath = "resident://settings";
                entry.IsDirectory = false;
                string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='#0EA5E9'/>" +
                    "<path d='M17 22 H47 M17 32 H47 M17 42 H47' stroke='#fff' stroke-width='4' stroke-linecap='round' fill='none'/>" +
                    "<circle cx='26' cy='22' r='5' fill='#0EA5E9' stroke='#fff' stroke-width='3.5'/>" +
                    "<circle cx='40' cy='32' r='5' fill='#0EA5E9' stroke='#fff' stroke-width='3.5'/>" +
                    "<circle cx='29' cy='42' r='5' fill='#0EA5E9' stroke='#fff' stroke-width='3.5'/></svg>";
                string err;
                Bitmap icon = SvgRenderer.Render(svg, sourceSize, out err);
                if (icon == null)
                {
                    AppLog.Error("Resident settings icon failed: " + (err ?? ""), null);
                    return null;
                }
                WheelItem item = new WheelItem(entry, icon);
                item.SpaceKind = WheelItem.KindSpaceResident;
                item.WindowHandle = ResidentWindowHandle;
                item.Expansion = target;
                return item;
            }
            catch (Exception ex)
            {
                AppLog.Error("Create resident settings item failed", ex);
                return null;
            }
        }
    }
}
