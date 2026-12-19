using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace DesktopTurntable
{
    public sealed class BrowserTabInfo
    {
        public int Index;
        public string Title;
        public IntPtr Window;
    }

    /// <summary>
    /// Lists and selects browser tabs through UI Automation. Supported for Chromium-based
    /// browsers (Chrome, Edge, Brave, Opera, Vivaldi, Chromium) and Firefox.
    /// Tabs are aggregated across all visible windows of the same browser executable; minimized
    /// windows are briefly restored without activation only for the duration of the UIA query.
    /// </summary>
    public static class BrowserTabs
    {
#if TESTHOOKS
        internal static List<BrowserTabInfo> TestTabs;
        internal static IntPtr LastSelectedHwnd;
        internal static int LastSelectedTab = -1;
        internal static int TestSelectCount;
#endif
        private const int SW_SHOWNOACTIVATE = 4;
        private const int SW_SHOWMINNOACTIVE = 7;

        private static readonly string[] BrowserNames = new string[]
        {
            "chrome.exe", "msedge.exe", "brave.exe", "opera.exe", "vivaldi.exe", "chromium.exe", "firefox.exe"
        };

        private static readonly Regex MemorySuffix = new Regex(
            @"\s*-\s*[^-]{1,24}\s*-\s*\d+(?:[.,]\d+)?\s*(?:KB|MB|GB)\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool IsSupportedBrowser(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            try
            {
                string name = Path.GetFileName(exePath);
                for (int i = 0; i < BrowserNames.Length; i++)
                    if (string.Equals(name, BrowserNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }

        /// <summary>Strips browser/memory-saving suffixes that Chromium puts into a tab's accessible name.</summary>
        public static string CleanTabTitle(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string t = name.Trim();
            string[] suffixes = new string[]
            {
                " - Google Chrome", " - Microsoft\u200b Edge", " - Microsoft Edge", " - Mozilla Firefox",
                " - Brave", " - Opera", " - Vivaldi", " - Chromium"
            };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (t.Length > suffixes[i].Length && t.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                    t = t.Substring(0, t.Length - suffixes[i].Length).Trim();
            }
            for (int k = 0; k < 2; k++)
            {
                string stripped = MemorySuffix.Replace(t, "");
                if (stripped == t) break;
                t = stripped.Trim();
            }
            return t;
        }

        private static List<BrowserTabInfo> FindTabsOnce(IntPtr hwnd)
        {
            List<BrowserTabInfo> result = new List<BrowserTabInfo>();
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                if (root == null) return result;
                AutomationElementCollection tabs = root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                if (tabs == null) return result;
                int n = tabs.Count;
                for (int i = 0; i < n && result.Count < 60; i++)
                {
                    try
                    {
                        AutomationElement tab = tabs[i];
                        string name = "";
                        try { name = tab.Current.Name; } catch { }
                        if (string.IsNullOrEmpty(name)) name = "标签页 " + (result.Count + 1);
                        BrowserTabInfo info = new BrowserTabInfo();
                        info.Index = result.Count;
                        info.Title = CleanTabTitle(name);
                        info.Window = hwnd;
                        result.Add(info);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { AppLog.Debug("Find browser tabs failed: " + ex.Message); }
            return result;
        }

        public static List<BrowserTabInfo> GetTabs(IntPtr hwnd)
        {
            List<BrowserTabInfo> result = new List<BrowserTabInfo>();
            if (hwnd == IntPtr.Zero) return result;
#if TESTHOOKS
            if (TestTabs != null)
            {
                for (int i = 0; i < TestTabs.Count && i < 60; i++)
                {
                    BrowserTabInfo t = new BrowserTabInfo();
                    t.Index = i;
                    t.Title = TestTabs[i].Title;
                    t.Window = TestTabs[i].Window != IntPtr.Zero ? TestTabs[i].Window : hwnd;
                    result.Add(t);
                }
                return result;
            }
#endif
            bool minimized = Native.IsIconic(hwnd);
            bool restored = false;
            try
            {
                if (minimized)
                {
                    // A minimized Chromium window exposes no tab strip to UI Automation. Show it
                    // without activating (it stays behind the wheel overlay) just to read the tabs.
                    try { Native.ShowWindow(hwnd, SW_SHOWNOACTIVATE); restored = true; } catch { }
                }
                int attempts = minimized ? 10 : 1;
                for (int i = 0; i < attempts; i++)
                {
                    result = FindTabsOnce(hwnd);
                    if (result.Count > 0) break;
                    if (minimized) System.Threading.Thread.Sleep(120);
                }
            }
            finally
            {
                if (restored)
                {
                    try { Native.ShowWindow(hwnd, SW_SHOWMINNOACTIVE); } catch { }
                }
            }
            return result;
        }

        /// <summary>Aggregates the tabs of every visible window of the same browser executable.</summary>
        public static List<BrowserTabInfo> GetTabsForProcess(IntPtr preferredHwnd, string exePath)
        {
            List<BrowserTabInfo> aggregated = new List<BrowserTabInfo>();
            if (string.IsNullOrEmpty(exePath)) return aggregated;
#if TESTHOOKS
            if (TestTabs != null) return GetTabs(preferredHwnd);
#endif
            List<IntPtr> windows = new List<IntPtr>();
            if (preferredHwnd != IntPtr.Zero) windows.Add(preferredHwnd);
            try
            {
                Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (h == preferredHwnd || !Native.IsWindowVisible(h)) return true;
                        if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return true;
                        int exStyle = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                        if ((exStyle & Native.WS_EX_TOOLWINDOW) != 0) return true;
                        if (Native.GetWindowTextLength(h) <= 0) return true;
                        uint pid;
                        Native.GetWindowThreadProcessId(h, out pid);
                        if (pid == 0) return true;
                        string path = GetProcessPath(pid);
                        if (!string.IsNullOrEmpty(path) && string.Equals(path, exePath, StringComparison.OrdinalIgnoreCase))
                            windows.Add(h);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            for (int w = 0; w < windows.Count && aggregated.Count < 60; w++)
            {
                List<BrowserTabInfo> tabs = GetTabs(windows[w]);
                for (int i = 0; i < tabs.Count && aggregated.Count < 60; i++)
                {
                    BrowserTabInfo t = tabs[i];
                    t.Window = windows[w];
                    aggregated.Add(t);
                }
            }
            return aggregated;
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
            finally { if (h != IntPtr.Zero) { try { Native.CloseHandle(h); } catch { } } }
        }

        /// <summary>Selects the tab at tabIndex in the browser window and brings the window forward.</summary>
        public static bool SelectTab(IntPtr hwnd, int tabIndex)
        {
            if (hwnd == IntPtr.Zero || tabIndex < 0) return false;
#if TESTHOOKS
            if (TestTabs != null)
            {
                LastSelectedHwnd = hwnd;
                LastSelectedTab = tabIndex;
                TestSelectCount++;
                return true;
            }
#endif
            try
            {
                bool minimized = Native.IsIconic(hwnd);
                if (minimized)
                {
                    // Restore and activate the window first so its tab strip becomes available.
                    WindowSwitcher.SwitchTo(hwnd);
                    System.Threading.Thread.Sleep(450);
                }
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                if (root != null)
                {
                    AutomationElementCollection tabs = null;
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        try
                        {
                            tabs = root.FindAll(TreeScope.Descendants,
                                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                        }
                        catch { tabs = null; }
                        if (tabs != null && tabIndex < tabs.Count) break;
                        System.Threading.Thread.Sleep(150);
                    }
                    if (tabs != null && tabIndex < tabs.Count)
                    {
                        AutomationElement tab = tabs[tabIndex];
                        object pattern;
                        if (tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
                        {
                            ((SelectionItemPattern)pattern).Select();
                            WindowSwitcher.SwitchTo(hwnd);
                            return true;
                        }
                        if (tab.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
                        {
                            ((InvokePattern)pattern).Invoke();
                            WindowSwitcher.SwitchTo(hwnd);
                            return true;
                        }
                        try { tab.SetFocus(); } catch { }
                    }
                }
                WindowSwitcher.SwitchTo(hwnd);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Select browser tab failed", ex);
                try { WindowSwitcher.SwitchTo(hwnd); } catch { }
                return false;
            }
        }
    }
}
