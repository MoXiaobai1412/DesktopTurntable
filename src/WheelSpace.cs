using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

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
                    bool duplicate = false;
                    for (int j = 0; j < result.Count; j++)
                        if (string.Equals(result[j], line, StringComparison.OrdinalIgnoreCase)) { duplicate = true; break; }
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
                bool duplicate = false;
                for (int j = 0; j < clean.Count; j++)
                    if (string.Equals(clean[j], line, StringComparison.OrdinalIgnoreCase)) { duplicate = true; break; }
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
    }

    public sealed class OpenWindowInfo
    {
        public IntPtr Hwnd;
        public string Title;
        public string ProcessPath;
    }

    /// <summary>Builds the wheel-space page: pinned favourites first, then currently open windows.</summary>
    public static class WheelSpaceBuilder
    {
#if TESTHOOKS
        internal static List<OpenWindowInfo> TestWindows;
#endif

        public static LoadedPage Build(WheelGeometry geometry, out int pinCount, out int windowCount)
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
                    if (Directory.Exists(path))
                    {
                        DirectoryInfo di = new DirectoryInfo(path);
                        entry.Name = di.Name;
                        entry.DisplayName = di.Name;
                        entry.FullPath = di.FullName;
                        entry.IsDirectory = true;
                        item = new WheelItem(entry, IconExtractor.ExtractIconForPath(di.FullName, sourceSize));
                        item.SpaceKind = WheelItem.KindSpaceFolder;
                    }
                    else if (File.Exists(path))
                    {
                        FileInfo fi = new FileInfo(path);
                        entry.Name = fi.Name;
                        string stem = Path.GetFileNameWithoutExtension(fi.Name);
                        entry.DisplayName = string.IsNullOrEmpty(stem) ? fi.Name : stem;
                        entry.FullPath = fi.FullName;
                        entry.IsDirectory = false;
                        bool folderLink = false;
                        if (string.Equals(fi.Extension, ".lnk", StringComparison.OrdinalIgnoreCase))
                        {
                            try { folderLink = !string.IsNullOrEmpty(ShortcutResolver.ResolveFolder(fi.FullName)); }
                            catch { folderLink = false; }
                        }
                        item = new WheelItem(entry, IconExtractor.ExtractIconForPath(fi.FullName, sourceSize));
                        item.SpaceKind = folderLink ? WheelItem.KindSpaceFolder : WheelItem.KindSpaceApp;
                    }
                    if (item != null) items.Add(item);
                }
                catch (Exception ex) { AppLog.Error("Build space pin failed: " + path, ex); }
            }
            pinCount = items.Count;

            List<OpenWindowInfo> windows = EnumerateWindows();
            for (int i = 0; i < windows.Count && items.Count < pinCount + WheelLayout.SpaceWindowCap; i++)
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
                items.Add(item);
            }
            windowCount = items.Count - pinCount;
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
    }
}
