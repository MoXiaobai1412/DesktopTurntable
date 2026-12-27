using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace DesktopTurntable
{
    /// <summary>A running communication app, including one whose main window is hidden in the notification area.</summary>
    public sealed class CommAppInfo
    {
        public string Id;
        public string DisplayName;
        public string ExePath;
        public int ProcessId;
        public IntPtr Hwnd;
        public bool Visible;
        public bool Minimized;
        public bool UnreadKnown;
        public int UnreadCount;
    }

    /// <summary>
    /// Finds common messaging apps that are running (visible, minimized, or hidden in the tray) and
    /// tries to read their unread count without activating, showing, or focusing their windows.
    /// A count is only reported when the app itself exposes it in its window title or accessible text.
    /// Many tray-hidden apps expose neither, so "unknown" is kept distinct from zero.
    /// </summary>
    public static class CommunicationApps
    {
        private sealed class Definition
        {
            public string Id;
            public string DisplayName;
            public string[] ProcessNames;

            public Definition(string id, string displayName, params string[] processNames)
            {
                Id = id;
                DisplayName = displayName;
                ProcessNames = processNames;
            }
        }

        private static readonly Definition[] Definitions = new Definition[]
        {
            new Definition("wechat", "微信", "Weixin", "WeChat"),
            new Definition("qq", "QQ", "QQ"),
            new Definition("feishu", "飞书", "Feishu", "Lark"),
            new Definition("dingtalk", "钉钉", "DingTalk"),
            new Definition("wecom", "企业微信", "WXWork"),
            new Definition("tim", "TIM", "TIM")
        };

        private sealed class WindowCandidate
        {
            public IntPtr Hwnd;
            public int ProcessId;
            public string Title;
            public string ClassName;
            public bool Visible;
            public bool Minimized;
            public int Width;
            public int Height;
        }

        private static readonly Regex UnreadAfterNumber = new Regex(
            @"(\d+)\s*(?:条)?\s*(?:未读(?:消息)?|新消息|条新消息)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex UnreadBeforeNumber = new Regex(
            @"(?:未读(?:消息)?|新消息)\s*[（(\[【:：]?\s*(\d+)\s*(?:条)?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex NoUnread = new Regex(
            @"(?:无|没有|暂无)\s*未读",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex TitleUnread = new Regex(
            @"[（(\[【]\s*(\d+)\s*[）)\]】]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

#if TESTHOOKS
        internal static List<CommAppInfo> TestApps;
#endif

        public static bool TryParseUnreadText(string text, out int count)
        {
            count = 0;
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                if (NoUnread.IsMatch(text))
                {
                    count = 0;
                    return true;
                }
                Match m = UnreadAfterNumber.Match(text);
                if (!m.Success) m = UnreadBeforeNumber.Match(text);
                if (!m.Success) return false;
                int parsed;
                if (!int.TryParse(m.Groups[1].Value, out parsed) || parsed < 0) return false;
                count = Math.Min(parsed, 999999);
                return true;
            }
            catch { return false; }
        }

        private static bool TryParseTitleUnread(string title, Definition def, out int count)
        {
            count = 0;
            if (TryParseUnreadText(title, out count)) return true;
            if (string.IsNullOrEmpty(title)) return false;
            // A bare bracketed number is only a badge when the title starts with the app's own
            // name ("微信(3)", "WeChat (12)"). A chat window called "张三(5)" may contain a member
            // count or part of a name, not unread messages, so leave it as unknown.
            string trimmed = title.TrimStart();
            bool startsWithApp = trimmed.StartsWith(def.DisplayName, StringComparison.OrdinalIgnoreCase);
            if (!startsWithApp)
            {
                for (int i = 0; i < def.ProcessNames.Length; i++)
                {
                    if (trimmed.StartsWith(def.ProcessNames[i], StringComparison.OrdinalIgnoreCase))
                    {
                        startsWithApp = true;
                        break;
                    }
                }
            }
            if (!startsWithApp) return false;
            Match m = TitleUnread.Match(title);
            if (m.Success)
            {
                int parsed;
                if (int.TryParse(m.Groups[1].Value, out parsed) && parsed >= 0)
                {
                    count = Math.Min(parsed, 999999);
                    return true;
                }
            }
            return false;
        }

#if TESTHOOKS
        internal static bool TestTryParseTitleUnread(string title, string displayName, string[] processNames, out int count)
        {
            return TryParseTitleUnread(title, new Definition("test", displayName, processNames ?? new string[0]), out count);
        }
#endif

        public static List<CommAppInfo> Enumerate()
        {
            List<CommAppInfo> result = new List<CommAppInfo>();
#if TESTHOOKS
            if (TestApps != null)
            {
                for (int i = 0; i < TestApps.Count; i++)
                {
                    CommAppInfo t = TestApps[i];
                    if (t == null) continue;
                    CommAppInfo copy = new CommAppInfo();
                    copy.Id = t.Id; copy.DisplayName = t.DisplayName; copy.ExePath = t.ExePath;
                    copy.ProcessId = t.ProcessId;
                    copy.Hwnd = t.Hwnd; copy.Visible = t.Visible; copy.Minimized = t.Minimized;
                    copy.UnreadKnown = t.UnreadKnown; copy.UnreadCount = t.UnreadCount;
                    result.Add(copy);
                }
                return result;
            }
#endif
            try
            {
                List<WindowCandidate> windows = EnumerateTopLevelWindows();
                Dictionary<string, List<Process>> running = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);
                Process[] processes = null;
                try { processes = Process.GetProcesses(); }
                catch { processes = new Process[0]; }
                for (int i = 0; i < processes.Length; i++)
                {
                    Process p = processes[i];
                    try
                    {
                        string processName = p.ProcessName;
                        if (string.IsNullOrEmpty(processName)) continue;
                        for (int d = 0; d < Definitions.Length; d++)
                        {
                            if (!MatchesProcess(Definitions[d], processName)) continue;
                            List<Process> list;
                            if (!running.TryGetValue(Definitions[d].Id, out list))
                            {
                                list = new List<Process>();
                                running[Definitions[d].Id] = list;
                            }
                            list.Add(p);
                            break;
                        }
                    }
                    catch { }
                }

                for (int d = 0; d < Definitions.Length; d++)
                {
                    Definition def = Definitions[d];
                    List<Process> procs;
                    if (!running.TryGetValue(def.Id, out procs)) continue;
                    WindowCandidate best = null;
                    int bestScore = int.MinValue;
                    string bestPath = null;
                    string fallbackPath = null;
                    int fallbackPid = 0;
                    int bestPid = 0;
                    for (int p = 0; p < procs.Count; p++)
                    {
                        int pid;
                        try { pid = procs[p].Id; } catch { continue; }
                        string exe = GetProcessPath(pid);
                        if (string.IsNullOrEmpty(exe)) exe = GetProcessPathFallback(procs[p]);
                        if (fallbackPath == null && !string.IsNullOrEmpty(exe))
                        {
                            fallbackPath = exe;
                            fallbackPid = pid;
                        }
                        for (int w = 0; w < windows.Count; w++)
                        {
                            WindowCandidate candidate = windows[w];
                            if (candidate.ProcessId != pid) continue;
                            int score = ScoreCandidate(def, candidate);
                            if (score <= bestScore) continue;
                            bestScore = score;
                            best = candidate;
                            bestPath = exe;
                            bestPid = pid;
                        }
                    }
                    if (best == null)
                    {
                        // Some clients really have no top-level window while sitting in the tray.
                        // Keep the running app on the wheel anyway; releasing it launches the exe.
                        if (string.IsNullOrEmpty(fallbackPath)) continue;
                        CommAppInfo background = new CommAppInfo();
                        background.Id = def.Id;
                        background.DisplayName = def.DisplayName;
                        background.ExePath = fallbackPath;
                        background.ProcessId = fallbackPid;
                        background.Hwnd = IntPtr.Zero;
                        background.UnreadKnown = false;
                        result.Add(background);
                        continue;
                    }
                    CommAppInfo info = new CommAppInfo();
                    info.Id = def.Id;
                    info.DisplayName = def.DisplayName;
                    info.ExePath = bestPath ?? "";
                    info.ProcessId = bestPid;
                    info.Hwnd = best.Hwnd;
                    info.Visible = best.Visible;
                    info.Minimized = best.Minimized;
                    int count;
                    if (TryParseTitleUnread(best.Title, def, out count))
                    {
                        info.UnreadKnown = true;
                        info.UnreadCount = count;
                    }
                    else if (best.Visible && TryReadUnreadFromUia(best.Hwnd, out count))
                    {
                        info.UnreadKnown = true;
                        info.UnreadCount = count;
                    }
                    result.Add(info);
                }
            }
            catch (Exception ex) { AppLog.Debug("Enumerate communication apps failed: " + ex.Message); }
            return result;
        }

        private static bool MatchesProcess(Definition def, string processName)
        {
            for (int i = 0; i < def.ProcessNames.Length; i++)
                if (string.Equals(def.ProcessNames[i], processName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string GetProcessPathFallback(Process p)
        {
            try
            {
                string path = p.MainModule.FileName;
                if (!string.IsNullOrEmpty(path)) return path;
            }
            catch { }
            return null;
        }

        private static string GetProcessPath(int pid)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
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

        private static List<WindowCandidate> EnumerateTopLevelWindows()
        {
            List<WindowCandidate> result = new List<WindowCandidate>();
            try
            {
                Native.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    try
                    {
                        uint pid;
                        Native.GetWindowThreadProcessId(hwnd, out pid);
                        if (pid == 0) return true;
                        if (Native.GetWindow(hwnd, Native.GW_OWNER) != IntPtr.Zero) return true;
                        int exStyle = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
                        if ((exStyle & Native.WS_EX_TOOLWINDOW) != 0) return true;
                        Native.RECT r;
                        if (!Native.GetWindowRect(hwnd, out r)) return true;
                        int width = r.Right - r.Left;
                        int height = r.Bottom - r.Top;
                        // A minimized Win32 window is parked off-screen and often reported as a
                        // tiny title-bar-sized rectangle. It is still the app's real main window,
                        // so don't reject it as a tooltip. Reject only normal windows that are tiny.
                        bool minimized = Native.IsIconic(hwnd);
                        if (!minimized && (width < 240 || height < 180 || width > 12000 || height > 12000)) return true;
                        string cls = GetClassName(hwnd);
                        if (string.IsNullOrEmpty(cls)) return true;
                        if (cls.IndexOf("NotifyIcon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            cls.IndexOf("TrayIcon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            cls.IndexOf("MessageWindow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            cls.IndexOf("D3D Window", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                        if (IsShellClass(cls)) return true;
                        try
                        {
                            int cloaked;
                            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return true;
                        }
                        catch { }
                        string title = GetWindowText(hwnd);
                        if (string.IsNullOrEmpty(title)) return true;
                        WindowCandidate w = new WindowCandidate();
                        w.Hwnd = hwnd;
                        w.ProcessId = (int)pid;
                        w.Title = title.Replace("\r", " ").Replace("\n", " ").Trim();
                        w.ClassName = cls;
                        w.Visible = Native.IsWindowVisible(hwnd);
                        w.Minimized = minimized;
                        w.Width = width;
                        w.Height = height;
                        result.Add(w);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception ex) { AppLog.Debug("Enumerate communication windows failed: " + ex.Message); }
            return result;
        }

        private static int ScoreCandidate(Definition def, WindowCandidate w)
        {
            int score = w.Visible ? (w.Minimized ? 700 : 1000) : 300;
            if (string.Equals(w.Title, def.DisplayName, StringComparison.OrdinalIgnoreCase)) score += 500;
            else if (w.Title.IndexOf(def.DisplayName, StringComparison.OrdinalIgnoreCase) >= 0) score += 120;
            if (w.ClassName.StartsWith("Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase) ||
                w.ClassName.IndexOf("Qt5", StringComparison.OrdinalIgnoreCase) >= 0 ||
                w.ClassName.IndexOf("Qt6", StringComparison.OrdinalIgnoreCase) >= 0 ||
                w.ClassName.IndexOf("TXGuiFoundation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                w.ClassName.IndexOf("StandardFrame", StringComparison.OrdinalIgnoreCase) >= 0) score += 80;
            long area = (long)w.Width * w.Height;
            score += (int)Math.Min(150L, area / 8000L);
            return score;
        }

        private static bool TryReadUnreadFromUia(IntPtr hwnd, out int count)
        {
            count = 0;
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                if (root == null) return false;
                Condition condition = new OrCondition(new Condition[]
                {
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink)
                });
                AutomationElementCollection elements = root.FindAll(TreeScope.Descendants, condition);
                if (elements == null) return false;
                int found = -1;
                int scanned = Math.Min(elements.Count, 900);
                for (int i = 0; i < scanned; i++)
                {
                    try
                    {
                        AutomationElement el = elements[i];
                        string name = "";
                        string help = "";
                        try { name = el.Current.Name; } catch { }
                        try { help = el.Current.HelpText; } catch { }
                        int n;
                        if (TryParseUnreadText(name, out n) || TryParseUnreadText(help, out n))
                            if (n > found) found = n;
                    }
                    catch { }
                }
                if (found < 0) return false;
                count = found;
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Debug("Read communication unread failed: " + ex.Message);
                return false;
            }
        }

        private static string GetClassName(IntPtr hwnd)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int n = Native.GetClassName(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString(0, n) : "";
            }
            catch { return ""; }
        }

        private static string GetWindowText(IntPtr hwnd)
        {
            try
            {
                int len = Native.GetWindowTextLength(hwnd);
                if (len <= 0) return null;
                StringBuilder sb = new StringBuilder(len + 2);
                int n = Native.GetWindowText(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString(0, n) : null;
            }
            catch { return null; }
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
    }
}
