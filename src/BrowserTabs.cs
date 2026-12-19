using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Automation;

namespace DesktopTurntable
{
    public sealed class BrowserTabInfo
    {
        public int Index;
        public string Title;
    }

    /// <summary>
    /// Lists and selects browser tabs through UI Automation. Supported for Chromium-based
    /// browsers (Chrome, Edge, Brave, Opera, Vivaldi, Chromium) and Firefox.
    /// </summary>
    public static class BrowserTabs
    {
#if TESTHOOKS
        internal static List<BrowserTabInfo> TestTabs;
        internal static IntPtr LastSelectedHwnd;
        internal static int LastSelectedTab = -1;
        internal static int TestSelectCount;
#endif
        private static readonly string[] BrowserNames = new string[]
        {
            "chrome.exe", "msedge.exe", "brave.exe", "opera.exe", "vivaldi.exe", "chromium.exe", "firefox.exe"
        };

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
                    t.Index = result.Count;
                    t.Title = TestTabs[i].Title;
                    result.Add(t);
                }
                return result;
            }
#endif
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
                        info.Title = CleanTitle(name);
                        result.Add(info);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { AppLog.Debug("Get browser tabs failed: " + ex.Message); }
            return result;
        }

        private static string CleanTitle(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string[] suffixes = new string[]
            {
                " - Google Chrome", " - Microsoft\u200b Edge", " - Microsoft Edge", " - Mozilla Firefox",
                " - Brave", " - Opera", " - Vivaldi", " - Chromium"
            };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (name.Length > suffixes[i].Length && name.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                    return name.Substring(0, name.Length - suffixes[i].Length).Trim();
            }
            return name.Trim();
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
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                if (root == null) { WindowSwitcher.SwitchTo(hwnd); return false; }
                AutomationElementCollection tabs = root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                if (tabs == null || tabIndex >= tabs.Count) { WindowSwitcher.SwitchTo(hwnd); return false; }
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
