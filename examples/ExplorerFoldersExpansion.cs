using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using DesktopTurntable;

namespace DesktopTurntable.Examples
{
    /// <summary>A File Explorer window (or a sub-folder reached by expanding one).</summary>
    public sealed class ExplorerFolderTarget
    {
        public IntPtr Hwnd;
        public string Path;
    }

    /// <summary>
    /// File Explorer expansion plugin. Hover any Explorer folder window in the wheel space to get
    /// one item per open Explorer window (aggregated across all windows, just like browser tabs).
    /// Releasing on a window switches to it. Hovering a window item for 0.5 s expands its
    /// sub-folders; those can be expanded again to any depth. More than one page of items is
    /// paged with the mouse wheel / PageUp / PageDown.
    ///
    /// Build: csc /target:library /codepage:65001 /out:dist\ExplorerFoldersExpansion.dll
    ///            /reference:dist\DesktopTurntable.exe examples\ExplorerFoldersExpansion.cs
    /// Install: copy dist\ExplorerFoldersExpansion.dll to %LOCALAPPDATA%\DesktopTurntable\expansions.
    /// </summary>
    public sealed class ExplorerFoldersExpansion : WheelExpansion
    {
        public override string Id { get { return "explorer-folders"; } }

        public override string DisplayName { get { return "资源管理器 · 所有文件夹窗口"; } }

        public override int Priority { get { return 10; } }

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        public override bool Matches(WheelExpansionContext context)
        {
            if (context == null || context.WindowHandle == IntPtr.Zero) return false;
            if (!string.Equals(context.ProcessName, "explorer.exe", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                StringBuilder sb = new StringBuilder(64);
                GetClassName(context.WindowHandle, sb, sb.Capacity);
                return string.Equals(sb.ToString(), "CabinetWClass", StringComparison.Ordinal);
            }
            catch { return false; }
        }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            List<WheelExpansionItem> items = new List<WheelExpansionItem>();
            if (context == null) return items;
            List<IntPtr> handles = EnumerateFolderWindows();
            Dictionary<IntPtr, string> locations = ReadShellLocations();
            for (int i = 0; i < handles.Count && items.Count < 60; i++)
            {
                IntPtr hwnd = handles[i];
                string path = null;
                if (locations != null) locations.TryGetValue(hwnd, out path);
                string title = WindowTitle(hwnd);
                if (string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(path)) title = Path.GetFileName(path.TrimEnd('\\'));
                if (string.IsNullOrEmpty(title)) title = "文件夹";

                WheelExpansionItem item = new WheelExpansionItem();
                item.Title = title;
                ExplorerFolderTarget target = new ExplorerFolderTarget();
                target.Hwnd = hwnd;
                target.Path = path;
                item.Data = target;
                item.IconPath = string.IsNullOrEmpty(path) ? null : path;
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) item.Expandable = true;
                items.Add(item);
            }
            return items;
        }

        public override IList<WheelExpansionItem> ExpandItem(WheelExpansionContext context, WheelExpansionItem item)
        {
            ExplorerFolderTarget target = item == null ? null : item.Data as ExplorerFolderTarget;
            if (target == null || string.IsNullOrEmpty(target.Path)) return null;
            return SubFolders(target.Path);
        }

        private static IList<WheelExpansionItem> SubFolders(string path)
        {
            List<WheelExpansionItem> items = new List<WheelExpansionItem>();
            if (!Directory.Exists(path)) return items;
            string[] dirs = null;
            try { dirs = Directory.GetDirectories(path); }
            catch { return items; }
            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dirs.Length && items.Count < 60; i++)
            {
                string dir = dirs[i];
                string name = null;
                try { name = Path.GetFileName(dir); } catch { }
                if (string.IsNullOrEmpty(name)) continue;
                WheelExpansionItem child = new WheelExpansionItem();
                child.Title = name;
                child.IconPath = dir;
                child.Expandable = true;
                ExplorerFolderTarget target = new ExplorerFolderTarget();
                target.Path = dir;
                child.Data = target;
                items.Add(child);
            }
            return items;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            ExplorerFolderTarget target = item == null ? null : item.Data as ExplorerFolderTarget;
            if (target == null) return;
            try
            {
                if (target.Hwnd != IntPtr.Zero && IsWindow(target.Hwnd))
                {
                    // An open Explorer window: switch to it (restoring it if minimized).
                    WindowSwitcher.SwitchTo(target.Hwnd);
                    return;
                }
                if (!string.IsNullOrEmpty(target.Path))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(target.Path);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
            }
            catch { }
        }

        private static List<IntPtr> EnumerateFolderWindows()
        {
            List<IntPtr> result = new List<IntPtr>();
            try
            {
                EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    try
                    {
                        if (!IsWindowVisible(hwnd)) return true;
                        if ((GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
                        StringBuilder sb = new StringBuilder(64);
                        GetClassName(hwnd, sb, sb.Capacity);
                        if (!string.Equals(sb.ToString(), "CabinetWClass", StringComparison.Ordinal)) return true;
                        result.Add(hwnd);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return result;
        }

        private static string WindowTitle(IntPtr hwnd)
        {
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int n = GetWindowText(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : null;
            }
            catch { return null; }
        }

        /// <summary>hwnd -> file system path for every open Shell folder window (via Shell.Application).</summary>
        private static Dictionary<IntPtr, string> ReadShellLocations()
        {
            Dictionary<IntPtr, string> result = new Dictionary<IntPtr, string>();
            object shell = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return result;
                shell = Activator.CreateInstance(shellType);
                if (shell == null) return result;
                object windows = shellType.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                if (windows == null) return result;
                Type windowsType = windows.GetType();
                int count = Convert.ToInt32(windowsType.InvokeMember("Count", BindingFlags.GetProperty, null, windows, null));
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        object w = windowsType.InvokeMember("Item", BindingFlags.InvokeMethod, null, windows, new object[] { i });
                        if (w == null) continue;
                        Type wt = w.GetType();
                        int hwnd = Convert.ToInt32(wt.InvokeMember("HWND", BindingFlags.GetProperty, null, w, null));
                        if (hwnd == 0) continue;
                        string url = Convert.ToString(wt.InvokeMember("LocationURL", BindingFlags.GetProperty, null, w, null));
                        string path = LocationUrlToPath(url);
                        if (!string.IsNullOrEmpty(path)) result[new IntPtr(hwnd)] = path;
                    }
                    catch { }
                }
            }
            catch { }
            finally
            {
                try { if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
                catch { }
            }
            return result;
        }

        private static string LocationUrlToPath(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            try
            {
                if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                {
                    Uri uri = new Uri(url);
                    if (uri.IsFile) return uri.LocalPath;
                }
                if (Path.IsPathRooted(url)) return url;
            }
            catch { }
            return null;
        }
    }
}
