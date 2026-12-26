using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;

namespace DesktopTurntable
{
    /// <summary>
    /// 截图与录制常驻插件（Windows 11）。
    /// 常驻在转盘空间外圈，不依赖任何打开的应用窗口；点击后调用系统自带的
    /// 「截图工具」，提供全屏截图、窗口截图、矩形截图、窗口录制、矩形录制。
    ///
    /// 实现说明：截图工具只有从主窗口点「新建」发起捕获，截完或录完后才会进入
    /// 带标注工具和「另存为」的编辑器；直接用 ms-screenclip: 协议打开的只是一个
    /// 用完即关的覆盖层，不会给用户编辑和另存为的机会。
    /// 这里启动或复用截图工具主窗口，用 UI Automation 选好截图/录制模式以及
    /// 矩形/窗口/全屏，再触发主窗口的「新建」按钮。之后点击窗口、拖拽选区、
    /// 开始/停止录制和保存都由截图工具自己的界面完成。
    ///
    /// Build: csc /nologo /target:library /platform:anycpu /optimize+ /debug- /codepage:65001
    ///        /out:dist\ScreenCaptureResidentPlugin.dll
    ///        /reference:dist\DesktopTurntable.exe /reference:System.dll
    ///        /reference:%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll
    ///        /reference:%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll
    ///        /reference:%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll
    ///        examples\expansions\ScreenCaptureResidentPlugin.cs
    /// Install: copy dist\ScreenCaptureResidentPlugin.dll to %LOCALAPPDATA%\DesktopTurntable\expansions
    /// </summary>
    public sealed class ScreenCaptureResidentPlugin : WheelResidentPlugin
    {
        private const string MainNewButtonId = "NewCaptureButton";
        private const string CaptureToggleId = "CaptureModeToggleSwitch";
        private const string ModeComboId = "SnippingModeComboBox";
        private const string OverlayCloseId = "CloseButton";
        private const string ScreenshotEditorSaveId = "SaveBarButton";
        private const string RecordingEditorSaveId = "saveButton";

        private static readonly object Gate = new object();
        private static readonly TimeSpan MainWindowTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan CaptureModeTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan ModeSelectionTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan CaptureStartTimeout = TimeSpan.FromSeconds(30);

        public override string Id { get { return "screen-capture"; } }
        public override string DisplayName { get { return "截图与录制"; } }

        public override string IconSvg
        {
            get
            {
                return "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='#4F46E5'/>" +
                    "<path d='M23 15 H14 V24 M41 15 H50 V24 M50 40 V49 H41 M23 49 H14 V40' fill='none' stroke='#fff' stroke-width='4.2' stroke-linecap='round' stroke-linejoin='round'/>" +
                    "<circle cx='32' cy='32' r='7.5' fill='none' stroke='#fff' stroke-width='4'/>" +
                    "<circle cx='43' cy='22' r='3.2' fill='#FB7185'/></svg>";
            }
        }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            List<WheelExpansionItem> list = new List<WheelExpansionItem>();
            list.Add(Make("snip:fullscreen", "全屏截图", "#4F46E5", Glyph("fullscreen")));
            list.Add(Make("snip:window", "窗口截图", "#2563EB", Glyph("window")));
            list.Add(Make("snip:rect", "矩形截图", "#0D9488", Glyph("rect")));
            list.Add(Make("record:window", "窗口录制", "#E11D48", Glyph("record-window")));
            list.Add(Make("record:rect", "矩形录制", "#BE123C", Glyph("record-rect")));
            return list;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            string key = item == null ? "" : (item.Data as string) ?? "";
            if (key.Length == 0) return;
            // 用一个轻量锁防止连点触发多次界面操作。已有一个操作在进行时，
            // 后来的点击直接忽略，避免两个线程争抢同一个截图工具窗口。
            if (!Monitor.TryEnter(Gate)) return;
            try
            {
                Run(key);
            }
            catch (Exception ex)
            {
                AppLog.Error("Screen capture expansion action failed: " + key, ex);
            }
            finally
            {
                Monitor.Exit(Gate);
            }
        }

        private static void Run(string key)
        {
            bool record;
            string mode;
            if (key.StartsWith("record:", StringComparison.Ordinal))
            {
                record = true;
                mode = key.Substring("record:".Length);
            }
            else if (key.StartsWith("snip:", StringComparison.Ordinal))
            {
                record = false;
                mode = key.Substring("snip:".Length);
            }
            else return;
            if (mode != "fullscreen" && mode != "window" && mode != "rect") return;

            Stopwatch timer = Stopwatch.StartNew();
            AutomationElement mainWindow = OpenMainWindow();
            AppLog.Debug("Screen capture: main window ready in " + timer.ElapsedMilliseconds + " ms (" + key + ")");
            EnsureCaptureMode(mainWindow, record);
            AppLog.Debug("Screen capture: capture mode ready in " + timer.ElapsedMilliseconds + " ms (" + key + ")");
            SelectRegionMode(mainWindow, record, mode);
            AppLog.Debug("Screen capture: region mode ready in " + timer.ElapsedMilliseconds + " ms (" + key + ")");
            InvokeNewCapture(mainWindow, record, mode);
            AppLog.Debug("Screen capture expansion invoked in " + timer.ElapsedMilliseconds + " ms: " + key);
        }

        /// <summary>
        /// 取得截图工具主窗口：已经打开就直接复用，否则启动 SnippingTool.exe，
        /// 等主窗口的「新建」按钮和捕获模式开关都就绪再返回。
        /// </summary>
        private static AutomationElement OpenMainWindow()
        {
            AutomationElement main = FindMainWindow();
            if (main != null) return main;

            Process.Start(new ProcessStartInfo("SnippingTool.exe") { UseShellExecute = true });

            DateTime deadline = DateTime.UtcNow + MainWindowTimeout;
            do
            {
                main = FindMainWindow();
                if (main != null) return main;
                Thread.Sleep(120);
            } while (DateTime.UtcNow < deadline);

            throw new InvalidOperationException("Snipping Tool main window did not appear after launching SnippingTool.exe. Is the Windows 11 Snipping Tool installed?");
        }

        /// <summary>找出截图工具主窗口（含有「新建」按钮和捕获模式开关的顶层窗口）。</summary>
        private static AutomationElement FindMainWindow()
        {
            foreach (AutomationElement w in FindSnippingToolWindows())
            {
                if (FindById(w, MainNewButtonId) != null && FindById(w, CaptureToggleId) != null) return w;
            }
            return null;
        }

        /// <summary>找出所有属于 Windows 截图工具的顶层窗口。</summary>
        private static List<AutomationElement> FindSnippingToolWindows()
        {
            List<AutomationElement> result = new List<AutomationElement>();
            AutomationElementCollection windows;
            try
            {
                windows = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition);
            }
            catch (Exception)
            {
                return result;
            }
            foreach (AutomationElement w in windows)
            {
                try
                {
                    int pid = w.Current.ProcessId;
                    string name = GetProcessName(pid);
                    if (name == null) continue;
                    if (name.IndexOf("SnippingTool", StringComparison.OrdinalIgnoreCase) < 0 &&
                        name.IndexOf("ScreenClipping", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    result.Add(w);
                }
                catch (Exception)
                {
                    // 窗口可能在枚举期间关闭；忽略。
                }
            }
            return result;
        }

        private static string GetProcessName(int pid)
        {
            try { return Process.GetProcessById(pid).ProcessName; }
            catch (Exception) { return null; }
        }

        private static AutomationElement FindById(AutomationElement parent, string automationId)
        {
            try
            {
                AutomationElement exact = parent.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
                if (exact != null) return exact;
                // 截图工具的某些控件标识会随界面状态改变大小写（例如录制结果编辑器里的
                // captureModeToggleSwitch），所以精确匹配不到时再做一次不区分大小写的查找。
                AutomationElementCollection all = parent.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                foreach (AutomationElement e in all)
                {
                    try
                    {
                        if (string.Equals(e.Current.AutomationId, automationId, StringComparison.OrdinalIgnoreCase)) return e;
                    }
                    catch (Exception) { }
                }
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool IsAlive(AutomationElement window)
        {
            try
            {
                System.Windows.Rect r = window.Current.BoundingRectangle;
                return !r.IsEmpty;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 把主窗口的「截图 / 屏幕录制」切换开关设为目标状态。
        /// ToggleSwitch 在 UIA 中是支持 TogglePattern 的按钮，On 表示屏幕录制。
        /// </summary>
        private static void EnsureCaptureMode(AutomationElement mainWindow, bool record)
        {
            DateTime deadline = DateTime.UtcNow + CaptureModeTimeout;
            Exception last = null;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    AutomationElement toggle = FindById(mainWindow, CaptureToggleId);
                    if (toggle == null)
                    {
                        if (!IsAlive(mainWindow)) throw new InvalidOperationException("Snipping Tool window closed before its capture mode could be set.");
                        Thread.Sleep(150);
                        continue;
                    }
                    TogglePattern tp = toggle.GetCurrentPattern(TogglePattern.Pattern) as TogglePattern;
                    if (tp == null) { Thread.Sleep(150); continue; }
                    ToggleState state = tp.Current.ToggleState;
                    bool? actual = state == ToggleState.On ? true : (state == ToggleState.Off ? (bool?)false : null);
                    if (actual.HasValue && actual.Value == record)
                    {
                        // 给下拉菜单一点时间完成切换（名称/候选项会随模式刷新）。
                        Thread.Sleep(400);
                        return;
                    }
                    if (actual.HasValue) tp.Toggle();
                    Thread.Sleep(300);
                }
                catch (InvalidOperationException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    last = ex;
                    if (!IsAlive(mainWindow)) throw new InvalidOperationException("Snipping Tool window closed before its capture mode could be set.", ex);
                    Thread.Sleep(150);
                }
            }
            throw new InvalidOperationException("Timed out switching the Snipping Tool capture mode." + (last != null ? " " + last.Message : ""), last);
        }

        /// <summary>
        /// 在主窗口的「截图区域 / 录制区域」下拉菜单中选择 矩形 / 窗口 / 全屏。
        /// 截图模式有 矩形、窗口、全屏、任意多边形 四项；录制模式有 矩形、窗口 两项。
        /// 这里只改主窗口里的模式，真正开始捕获要等 InvokeNewCapture 点击「新建」。
        /// </summary>
        private static void SelectRegionMode(AutomationElement mainWindow, bool record, string mode)
        {
            string[] names = ModeNames(mode);
            int fallbackIndex;
            if (record) fallbackIndex = mode == "window" ? 1 : 0;
            else fallbackIndex = mode == "window" ? 1 : (mode == "fullscreen" ? 2 : 0);

            DateTime deadline = DateTime.UtcNow + ModeSelectionTimeout;
            Exception last = null;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    AutomationElement combo = FindById(mainWindow, ModeComboId);
                    if (combo == null)
                    {
                        if (!IsAlive(mainWindow)) throw new ElementNotAvailableException("Snipping Tool window closed.");
                        Thread.Sleep(150);
                        continue;
                    }
                    ExpandCollapsePattern expand = combo.GetCurrentPattern(ExpandCollapsePattern.Pattern) as ExpandCollapsePattern;
                    if (expand == null) { Thread.Sleep(150); continue; }
                    if (expand.Current.ExpandCollapseState != ExpandCollapseState.Expanded)
                    {
                        expand.Expand();
                        Thread.Sleep(250);
                    }

                    double comboWidth = combo.Current.BoundingRectangle.Width;
                    List<AutomationElement> items = FindPopupItems(mainWindow, comboWidth);
                    if (items.Count == 0) { Thread.Sleep(180); continue; }

                    // 匹配本地化名称（中文优先，兼顾英文界面）；匹配不到时按已观察的固定顺序回退。
                    List<AutomationElement> matches = new List<AutomationElement>();
                    foreach (string wanted in names)
                    {
                        foreach (AutomationElement it in items)
                        {
                            string n;
                            try { n = (it.Current.Name ?? "").Trim(); } catch (Exception) { continue; }
                            if (string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase)) matches.Add(it);
                        }
                    }
                    if (matches.Count == 0 && items.Count > fallbackIndex) matches.Add(items[fallbackIndex]);

                    AutomationElement pick = FirstSelectable(matches);
                    if (pick == null) { Thread.Sleep(180); continue; }

                    string pickName;
                    try { pickName = pick.Current.Name ?? ""; } catch (Exception) { continue; }
                    SelectionItemPattern sip = pick.GetCurrentPattern(SelectionItemPattern.Pattern) as SelectionItemPattern;
                    if (sip == null) { Thread.Sleep(150); continue; }
                    sip.Select();
                    Thread.Sleep(250);

                    if (!IsAlive(mainWindow)) throw new InvalidOperationException("Snipping Tool window closed unexpectedly while selecting '" + mode + "'.");

                    // 通过下拉菜单的 Selection 验证选择已经生效，避免动画/刷新过程中的瞬时状态。
                    AutomationElement combo2 = FindById(mainWindow, ModeComboId);
                    if (combo2 == null) { Thread.Sleep(120); continue; }
                    SelectionPattern sp = combo2.GetCurrentPattern(SelectionPattern.Pattern) as SelectionPattern;
                    if (sp != null)
                    {
                        AutomationElement[] selected = sp.Current.GetSelection();
                        if (selected != null && selected.Length > 0)
                        {
                            string selectedName = selected[0].Current.Name ?? "";
                            if (string.Equals(selectedName.Trim(), pickName.Trim(), StringComparison.OrdinalIgnoreCase))
                            {
                                return;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!IsAlive(mainWindow)) throw new InvalidOperationException("Snipping Tool window closed unexpectedly while selecting '" + mode + "'.", ex);
                    last = ex;
                    Thread.Sleep(160);
                }
            }
            throw new InvalidOperationException("Timed out selecting the Snipping Tool region mode '" + mode + "'." + (last != null ? " " + last.Message : ""), last);
        }

        /// <summary>
         /// 点击主窗口的「新建」，启动真正的屏幕截图/录制；全屏截图会被截图工具直接
        /// 捕获并返回编辑器，其余模式停在覆盖层等待用户点击窗口或拖拽选区。
        /// 返回时目标界面已出现，后续交互完全交给用户。
        /// </summary>
        private static void InvokeNewCapture(AutomationElement mainWindow, bool record, string mode)
        {
            DateTime invokeDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
            while (true)
            {
                try
                {
                    AutomationElement button = FindById(mainWindow, MainNewButtonId);
                    if (button != null && button.Current.IsEnabled)
                    {
                        InvokePattern invoke = button.GetCurrentPattern(InvokePattern.Pattern) as InvokePattern;
                        if (invoke != null)
                        {
                            invoke.Invoke();
                            break;
                        }
                    }
                }
                catch (Exception)
                {
                    // 主窗口正在刷新时按钮可能短暂不可用；在截止时间前重试。
                }
                if (DateTime.UtcNow >= invokeDeadline)
                    throw new InvalidOperationException("Timed out starting a new Snipping Tool capture.");
                Thread.Sleep(120);
            }

            bool fullScreen = !record && mode == "fullscreen";
            DateTime deadline = DateTime.UtcNow + CaptureStartTimeout;
            while (true)
            {
                bool overlayOpen = false;
                bool editorOpen = false;
                foreach (AutomationElement w in FindSnippingToolWindows())
                {
                    if (FindById(w, OverlayCloseId) != null) overlayOpen = true;
                    if (FindById(w, "RecordingSelectionRect") != null) overlayOpen = true;
                    if (FindById(w, ScreenshotEditorSaveId) != null || FindById(w, RecordingEditorSaveId) != null) editorOpen = true;
                }
                if (fullScreen)
                {
                    // 全屏截图不留在覆盖层里，等截图工具完成捕获并返回编辑器。
                    if (editorOpen) return;
                }
                else if (overlayOpen || editorOpen)
                {
                    return;
                }
                if (DateTime.UtcNow >= deadline) break;
                Thread.Sleep(120);
            }
            throw new InvalidOperationException("Snipping Tool did not start the requested capture (" + mode + ").");
        }

        private static string[] ModeNames(string mode)
        {
            if (mode == "fullscreen") return new string[] { "全屏", "全屏截图", "Full screen", "Full-screen", "Fullscreen" };
            if (mode == "window") return new string[] { "窗口", "窗口截图", "Window", "Window snip" };
            return new string[] { "矩形", "矩形截图", "Rectangle", "Rectangular", "Rectangular snip" };
        }

        /// <summary>
        /// 读取当前展开的下拉菜单项。下拉弹出层属于截图工具同一进程的顶层窗口；
        /// 只保留可见且宽度接近下拉菜单的项，从而排除组合框自身显示当前值的小项。
        /// </summary>
        private static List<AutomationElement> FindPopupItems(AutomationElement owner, double comboWidth)
        {
            List<AutomationElement> result = new List<AutomationElement>();
            int pid;
            try { pid = owner.Current.ProcessId; } catch (Exception) { return result; }
            AutomationElementCollection windows;
            try { windows = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition); }
            catch (Exception) { return result; }
            foreach (AutomationElement w in windows)
            {
                try { if (w.Current.ProcessId != pid) continue; } catch (Exception) { continue; }
                AutomationElementCollection items;
                try
                {
                    items = w.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                }
                catch (Exception) { continue; }
                foreach (AutomationElement it in items)
                {
                    try
                    {
                        if (it.Current.IsOffscreen) continue;
                        System.Windows.Rect r = it.Current.BoundingRectangle;
                        if (r.IsEmpty) continue;
                        if (r.Width < comboWidth - 4) continue;
                        if (string.IsNullOrEmpty((it.Current.Name ?? "").Trim())) continue;
                        result.Add(it);
                    }
                    catch (Exception) { }
                }
            }
            result.Sort(delegate(AutomationElement a, AutomationElement b)
            {
                double ay = 0, by = 0;
                try { ay = a.Current.BoundingRectangle.Top; } catch (Exception) { }
                try { by = b.Current.BoundingRectangle.Top; } catch (Exception) { }
                return ay.CompareTo(by);
            });
            return result;
        }

        private static AutomationElement FirstSelectable(List<AutomationElement> matches)
        {
            foreach (AutomationElement it in matches)
            {
                try
                {
                    object pattern = it.GetCurrentPattern(SelectionItemPattern.Pattern);
                    if (pattern is SelectionItemPattern) return it;
                }
                catch (Exception) { }
            }
            return null;
        }

        private static WheelExpansionItem Make(string key, string title, string accent, string glyph)
        {
            string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='" + accent + "'/>" + glyph + "</svg>";
            WheelExpansionItem it = new WheelExpansionItem();
            it.Title = title;
            it.Data = key;
            it.IconSvg = svg;
            it.HoverActivate = false;
            return it;
        }

        private static string Glyph(string kind)
        {
            if (kind == "fullscreen")
            {
                // 四角取景框 + 中间小圆点：整屏截图。
                return "<path d='M24 15 H14 V25 M40 15 H50 V25 M50 39 V49 H40 M24 49 H14 V39' fill='none' stroke='#fff' stroke-width='4.2' stroke-linecap='round' stroke-linejoin='round'/>" +
                    "<rect x='24' y='26' width='16' height='12' rx='2.5' fill='none' stroke='#fff' stroke-width='3.6'/>";
            }
            if (kind == "window")
            {
                // 带标题栏的单个窗口。
                return "<rect x='12' y='15' width='40' height='34' rx='5' fill='none' stroke='#fff' stroke-width='4'/>" +
                    "<path d='M12 26 H52' stroke='#fff' stroke-width='4'/>" +
                    "<circle cx='18' cy='20.5' r='1.8' fill='#fff'/><circle cx='24' cy='20.5' r='1.8' fill='#fff'/>" +
                    "<rect x='20' y='32' width='24' height='10' rx='2' fill='none' stroke='#fff' stroke-width='3'/>";
            }
            if (kind == "rect")
            {
                // 虚线感的矩形选框 + 四角手柄。
                return "<rect x='17' y='18' width='30' height='28' rx='2' fill='none' stroke='#fff' stroke-width='3.4'/>" +
                    "<rect x='13' y='14' width='8' height='8' rx='1.5' fill='#fff'/><rect x='43' y='14' width='8' height='8' rx='1.5' fill='#fff'/>" +
                    "<rect x='13' y='42' width='8' height='8' rx='1.5' fill='#fff'/><rect x='43' y='42' width='8' height='8' rx='1.5' fill='#fff'/>";
            }
            if (kind == "record-window")
            {
                // 窗口轮廓 + 白色实心录点。
                return "<rect x='13' y='14' width='38' height='36' rx='5' fill='none' stroke='#fff' stroke-width='3.8'/>" +
                    "<path d='M13 25 H51' stroke='#fff' stroke-width='3.8'/>" +
                    "<circle cx='32' cy='36' r='8' fill='#fff'/><circle cx='32' cy='36' r='3.4' fill='#E11D48'/>";
            }
            // record-rect：圆角矩形框 + 白色实心录点。
            return "<rect x='15' y='15' width='34' height='34' rx='7' fill='none' stroke='#fff' stroke-width='3.8'/>" +
                "<circle cx='32' cy='32' r='8' fill='#fff'/><circle cx='32' cy='32' r='3.4' fill='#BE123C'/>";
        }
    }
}
