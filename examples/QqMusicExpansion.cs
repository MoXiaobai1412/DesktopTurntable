using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DesktopTurntable;

namespace DesktopTurntable.Examples
{
    /// <summary>
    /// QQ 音乐（QQMusic.exe）转盘拓展：在转盘空间里把鼠标停在 QQ 音乐的窗口项上
    /// 0.5 秒，就会展开一层“播放控制”面板（5 个按钮）：
    ///   正上      桌面歌词开关     —— 蓝色滑块靠右=歌词显示中，灰色滑块靠左=已隐藏
    ///   正右      下一首
    ///   正下      播放 / 暂停（同一个按钮，图标随播放状态切换）
    ///   左下      上一首
    ///   左上      显示 QQ 音乐主窗口
    ///
    /// 切歌、播放/暂停走 Windows SMTC；歌词开关走 QQ 音乐默认全局热键 Ctrl+Alt+W。
    ///
    /// 图标全部是插件自带的 SVG（WheelExpansionItem.IconSvg），由宿主的
    /// SvgRenderer 渲染，不需要额外的图片文件。
    ///
    /// 编译（仓库根目录）：
    ///   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:library /optimize+ ^
    ///       /codepage:65001 /reference:dist\DesktopTurntable.exe /reference:System.Drawing.dll ^
    ///       /out:dist\QqMusicExpansion.dll examples\QqMusicExpansion.cs
    ///
    /// 安装：把 QqMusicExpansion.dll 复制到 %LOCALAPPDATA%\DesktopTurntable\expansions\，
    ///       然后重启桌面转盘，或在控制面板 -> 插件管理 -> 重新加载拓展。
    /// </summary>
    public sealed class QqMusicExpansion : WheelExpansion
    {
        private const string ProcessFileName = "QQMusic.exe";
        private const string LogFileName = "qqmusic-expansion.log";

        private const byte VkControl = 0x11;
        private const byte VkMenu = 0x12;
        private const byte VkKeyW = 0x57;
        private const uint KeyEventUp = 0x0002;
        private const uint KeyEventExtended = 0x0001;

        private const string SvgHead = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 256 256\">";
        private const string SvgTail = "</svg>";
        private const string BaseColor = "#E6EDFF";
        private const string GrayColor = "#A9B6D6";
        private const string LyricOnColor = "#4AA8FF";

        private static readonly string SvgPause = SvgHead
            + "<rect x=\"64\" y=\"48\" width=\"42\" height=\"160\" rx=\"16\" fill=\"" + BaseColor + "\"/>"
            + "<rect x=\"150\" y=\"48\" width=\"42\" height=\"160\" rx=\"16\" fill=\"" + BaseColor + "\"/>"
            + SvgTail;

        private static readonly string SvgPlay = SvgHead
            + "<path d=\"M88 42 L216 128 L88 214 Z\" fill=\"" + BaseColor + "\" stroke=\"" + BaseColor + "\" stroke-width=\"18\" stroke-linejoin=\"round\"/>"
            + SvgTail;

        private static readonly string SvgPrev = SvgHead
            + "<path d=\"M206 50 L104 128 L206 206 Z\" fill=\"" + BaseColor + "\" stroke=\"" + BaseColor + "\" stroke-width=\"18\" stroke-linejoin=\"round\"/>"
            + "<rect x=\"38\" y=\"50\" width=\"30\" height=\"156\" rx=\"12\" fill=\"" + BaseColor + "\"/>"
            + SvgTail;

        private static readonly string SvgNext = SvgHead
            + "<path d=\"M50 50 L152 128 L50 206 Z\" fill=\"" + BaseColor + "\" stroke=\"" + BaseColor + "\" stroke-width=\"18\" stroke-linejoin=\"round\"/>"
            + "<rect x=\"188\" y=\"50\" width=\"30\" height=\"156\" rx=\"12\" fill=\"" + BaseColor + "\"/>"
            + SvgTail;

        // 桌面歌词开关：胶囊轨道 + 滑块。开=蓝色轨道、滑块在右；关=灰色描边轨道、滑块在左。
        private static readonly string SvgLyricSwitchOn = SvgHead
            + "<rect x=\"26\" y=\"76\" width=\"204\" height=\"104\" rx=\"52\" fill=\"" + LyricOnColor + "\"/>"
            + "<circle cx=\"178\" cy=\"128\" r=\"40\" fill=\"#FFFFFF\"/>"
            + SvgTail;

        private static readonly string SvgLyricSwitchOff = SvgHead
            + "<rect x=\"32\" y=\"82\" width=\"192\" height=\"92\" rx=\"46\" fill=\"none\" stroke=\"" + GrayColor + "\" stroke-width=\"12\"/>"
            + "<circle cx=\"78\" cy=\"128\" r=\"30\" fill=\"" + GrayColor + "\"/>"
            + SvgTail;

        private static readonly string SvgShowWindow = SvgHead
            + "<rect x=\"34\" y=\"44\" width=\"188\" height=\"168\" rx=\"24\" fill=\"none\" stroke=\"" + BaseColor + "\" stroke-width=\"14\"/>"
            + "<line x1=\"40\" y1=\"88\" x2=\"216\" y2=\"88\" stroke=\"" + BaseColor + "\" stroke-width=\"12\"/>"
            + "<path d=\"M128 182 L128 116 M100 142 L128 112 L156 142\" fill=\"none\" stroke=\"" + LyricOnColor + "\" stroke-width=\"16\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>"
            + SvgTail;

        public override string Id { get { return "qqmusic-control"; } }

        public override string DisplayName { get { return "QQ音乐 · 播放控制"; } }

        /// <summary>优先于同进程的其它拓展（例如以后有人写了通用媒体控制插件）。</summary>
        public override int Priority { get { return 10; } }

        public override bool Matches(WheelExpansionContext context)
        {
            if (context == null) return false;
            if (string.Equals(context.ProcessName, ProcessFileName, StringComparison.OrdinalIgnoreCase)) return true;
            string path = context.ProcessPath;
            if (!string.IsNullOrEmpty(path)
                && string.Equals(Path.GetFileName(path), ProcessFileName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// 在后台线程上调用。查询播放状态、桌面歌词是否在显示，
        /// 用它们决定按钮的文字和图标：播放中显示暂停图标，蓝色滑块=歌词正在显示。
        /// </summary>
        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            List<WheelExpansionItem> items = new List<WheelExpansionItem>();
            if (context == null) return items;

            int status = QqMusicSmtc.GetPlaybackStatus();   // 4=Playing 5=Paused -1=未知
            bool playing = status == 4;
            bool lyricVisible = DesktopLyric.IsVisible(context.ProcessId);

            // 5 项时 WheelLayout 取 8 槽圆环的 0/2/4/5/7 号槽位（正上、正右、正下、左下、左上）。
            items.Add(MakeItem("桌面歌词", "lyric", lyricVisible ? SvgLyricSwitchOn : SvgLyricSwitchOff));
            items.Add(MakeItem("下一首", "next", SvgNext));
            items.Add(MakeItem(playing ? "暂停" : "播放", "toggle", playing ? SvgPause : SvgPlay));
            items.Add(MakeItem("上一首", "prev", SvgPrev));
            items.Add(MakeItem("显示 QQ 音乐", "show", SvgShowWindow));
            return items;
        }

        private static WheelExpansionItem MakeItem(string title, string action, string svg)
        {
            WheelExpansionItem item = new WheelExpansionItem();
            item.Title = title;
            item.Data = action;
            item.IconSvg = svg;
            return item;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            string action = item == null ? null : item.Data as string;
            if (string.IsNullOrEmpty(action)) return;
            Trace("activate " + action);
            try
            {
                switch (action)
                {
                    case "toggle": QqMusicSmtc.Run("TryTogglePlayPauseAsync"); break;
                    case "prev": QqMusicSmtc.Run("TrySkipPreviousAsync"); break;
                    case "next": QqMusicSmtc.Run("TrySkipNextAsync"); break;
                    case "lyric": SendHotkey(VkKeyW, false); break;
                    case "show": ShowMainWindow(context); break;
                }
            }
            catch (Exception ex)
            {
                Trace("activate failed: " + ex);
            }
        }

        #region 热键

        [DllImport("user32.dll", SetLastError = true)]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        /// <summary>发送一个 QQ 音乐全局热键（Ctrl+Alt+键）。方向键需要 EXTENDEDKEY 标志。</summary>
        private static void SendHotkey(byte key, bool extended)
        {
            uint down = extended ? KeyEventExtended : 0u;
            uint up = down | KeyEventUp;
            keybd_event(VkControl, 0, 0, UIntPtr.Zero);
            keybd_event(VkMenu, 0, 0, UIntPtr.Zero);
            keybd_event(key, 0, down, UIntPtr.Zero);
            Thread.Sleep(25);
            keybd_event(key, 0, up, UIntPtr.Zero);
            keybd_event(VkMenu, 0, KeyEventUp, UIntPtr.Zero);
            keybd_event(VkControl, 0, KeyEventUp, UIntPtr.Zero);
        }

        #endregion

        #region 窗口

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void SwitchToThisWindow(IntPtr hWnd, bool altTab);

        private static void ShowMainWindow(WheelExpansionContext context)
        {
            if (context == null || context.WindowHandle == IntPtr.Zero) return;
            try
            {
                if (IsIconic(context.WindowHandle)) ShowWindow(context.WindowHandle, 9); // SW_RESTORE
                else ShowWindow(context.WindowHandle, 5);                                // SW_SHOW
                SwitchToThisWindow(context.WindowHandle, true);
            }
            catch { }
        }

        /// <summary>找到 QQ 音乐那块“桌面歌词”窗口是否处于可见状态（标题固定为“桌面歌词”，所属进程即 QQMusic.exe）。</summary>
        private static class DesktopLyric
        {
            private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

            [DllImport("user32.dll")]
            private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

            [DllImport("user32.dll")]
            private static extern bool IsWindowVisible(IntPtr hWnd);

            [DllImport("user32.dll")]
            private static extern int GetWindowThreadProcessId(IntPtr hWnd, out int processId);

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

            public static bool IsVisible(int processId)
            {
                bool found = false;
                try
                {
                    EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                    {
                        if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;
                        int pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (pid != processId) return true;
                        StringBuilder sb = new StringBuilder(128);
                        GetWindowText(hWnd, sb, sb.Capacity);
                        if (sb.ToString().IndexOf("桌面歌词", StringComparison.Ordinal) >= 0)
                        {
                            found = true;
                            return false;
                        }
                        return true;
                    }, IntPtr.Zero);
                }
                catch { }
                return found;
            }
        }

        #endregion

        #region 日志

        internal static void Trace(string message)
        {
            try
            {
                if (Environment.GetEnvironmentVariable("DESKTOP_TURNTABLE_DEBUG") != "1") return;
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTurntable");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, LogFileName),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        #endregion

        /// <summary>
        /// 通过 Windows 系统媒体传输控件（SMTC）控制 QQ 音乐。
        /// WinRT 类型全部靠反射访问，所以 .NET Framework 4.x 的旧 csc 也能编译，
        /// 运行时只需要 Windows 10 1809+ 自带的 Windows.Media.Control。
        /// </summary>
        private static class QqMusicSmtc
        {
            private static readonly object Gate = new object();
            private static MethodInfo _asTask;
            private static Type _managerType;
            private static MethodInfo _requestAsync;

            [DllImport("ole32.dll")]
            private static extern int CoInitializeEx(IntPtr reserved, uint coInit);

            private static MethodInfo GetAsTask()
            {
                if (_asTask != null) return _asTask;
                MethodInfo[] methods = typeof(System.WindowsRuntimeSystemExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (!m.IsGenericMethodDefinition || m.Name != "AsTask") continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType.Name == "IAsyncOperation`1")
                    {
                        _asTask = m;
                        break;
                    }
                }
                if (_asTask == null) throw new InvalidOperationException("AsTask<T>(IAsyncOperation<T>) was not found");
                return _asTask;
            }

            private static object AwaitOp(object op, Type resultType)
            {
                MethodInfo m = GetAsTask().MakeGenericMethod(resultType);
                Task task = (Task)m.Invoke(null, new object[] { op });
                if (!task.Wait(4000)) throw new TimeoutException("WinRT operation timed out");
                return task.GetType().GetProperty("Result").GetValue(task, null);
            }

            private static object GetSession()
            {
                try { CoInitializeEx(IntPtr.Zero, 0); } catch { }   // 确保后台线程已加入 MTA
                lock (Gate)
                {
                    if (_managerType == null)
                    {
                        _managerType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime");
                        if (_managerType == null) return null;
                        _requestAsync = _managerType.GetMethod("RequestAsync", BindingFlags.Public | BindingFlags.Static);
                    }
                    if (_requestAsync == null) return null;
                    object op = _requestAsync.Invoke(null, null);
                    object mgr = AwaitOp(op, _managerType);
                    if (mgr == null) return null;
                    MethodInfo getSessions = mgr.GetType().GetMethod("GetSessions", Type.EmptyTypes);
                    if (getSessions == null) return null;
                    IEnumerable sessions = getSessions.Invoke(mgr, null) as IEnumerable;
                    if (sessions == null) return null;
                    foreach (object s in sessions)
                    {
                        PropertyInfo appProp = s.GetType().GetProperty("SourceAppUserModelId");
                        string app = appProp == null ? null : appProp.GetValue(s, null) as string;
                        if (string.Equals(app, ProcessFileName, StringComparison.OrdinalIgnoreCase)) return s;
                    }
                    return null;
                }
            }

            /// <summary>返回 GlobalSystemMediaTransportControlsSessionPlaybackStatus 的数值：4=Playing，5=Paused，-1=未知。</summary>
            public static int GetPlaybackStatus()
            {
                try
                {
                    object s = GetSession();
                    if (s == null) return -1;
                    MethodInfo getInfo = s.GetType().GetMethod("GetPlaybackInfo", Type.EmptyTypes);
                    if (getInfo == null) return -1;
                    object info = getInfo.Invoke(s, null);
                    PropertyInfo statusProp = info.GetType().GetProperty("PlaybackStatus");
                    if (statusProp == null) return -1;
                    return Convert.ToInt32(statusProp.GetValue(info, null));
                }
                catch (Exception ex)
                {
                    Trace("SMTC status failed: " + ex.Message);
                    return -1;
                }
            }

            /// <summary>调用 Session.TryXxxAsync()（返回 IAsyncOperation&lt;bool&gt;）。</summary>
            public static bool Run(string methodName)
            {
                try
                {
                    object s = GetSession();
                    if (s == null) return false;
                    MethodInfo m = s.GetType().GetMethod(methodName, Type.EmptyTypes);
                    if (m == null) return false;
                    object op = m.Invoke(s, null);
                    if (op == null) return false;
                    object result = AwaitOp(op, typeof(bool));
                    Trace("SMTC " + methodName + " -> " + result);
                    return result is bool && (bool)result;
                }
                catch (Exception ex)
                {
                    Trace("SMTC " + methodName + " failed: " + ex.Message);
                    return false;
                }
            }
        }
    }
}
