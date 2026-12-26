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
    /// 「截图工具」覆盖层，提供全屏截图、窗口截图、矩形截图、窗口录制、矩形录制。
    ///
    /// 实现说明：旧式 ms-screenclip: 协议会直接打开截图工具的截图覆盖层
    /// （新式 ms-screenclip://capture/... 参数协议在当前系统上只会显示主窗口）。
    /// 覆盖层的截图/录制切换、区域下拉选择和「全屏」立即截图都通过 UI Automation
    /// 完成；窗口截图、矩形截图、窗口录制、矩形录制在选好模式后把后续的窗口点击
    /// 或拖拽交给用户，由截图工具自己完成截图/录制与保存。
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
        private const string OverlayToggleId = "CaptureModeToggleSwitch";
        private const string OverlayComboId = "SnippingModeComboBox";
        private const string OverlayCloseId = "CloseButton";

        private static readonly object Gate = new object();
        private static readonly TimeSpan OverlayTimeout = TimeSpan.FromSeconds(12);
        private static readonly TimeSpan CaptureModeTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ModeSelectionTimeout = TimeSpan.FromSeconds(8);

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
            // 用一个轻量锁防止连点触发多个覆盖层操作。已有一个操作在进行时，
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

            AutomationElement overlay = OpenOverlay();
            try
            {
                EnsureCaptureMode(overlay, record);
                SelectRegionMode(overlay, record, mode);
                AppLog.Debug("Screen capture expansion invoked: " + key);
            }
            catch
            {
                // 没能完成模式设置时关闭本次打开的覆盖层，避免留下半设置状态。
                TryCloseOverlay(overlay);
                throw;
            }
        }

        /// <summary>
        /// 打开截图工具覆盖层。先记录已有覆盖层的进程，优先等待本次启动产生的新进程；
        /// 若系统复用了已有覆盖层，则在超时后回退到该覆盖层。
        /// </summary>
        private static AutomationElement OpenOverlay()
        {
            HashSet<int> before = new HashSet<int>();
            foreach (AutomationElement o in FindOverlays()) before.Add(o.Current.ProcessId);

            Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });

            DateTime deadline = DateTime.UtcNow + OverlayTimeout;
            AutomationElement fallback = null;
            do
            {
                foreach (AutomationElement o in FindOverlays())
                {
                    int pid = 0;
                    try { pid = o.Current.ProcessId; } catch (Exception) { continue; }
                    if (!before.Contains(pid)) return o;
                    fallback = o;
                }
                if (fallback == null) Thread.Sleep(120);
            } while (DateTime.UtcNow < deadline);

            if (fallback != null) return fallback;
            throw new InvalidOperationException("Snipping Tool overlay did not appear after launching ms-screenclip:. Is the Windows 11 Snipping Tool installed?");
        }

        /// <summary>找出所有截图工具覆盖层（不是主窗口）。</summary>
        private static List<AutomationElement> FindOverlays()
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
                    // 覆盖层和主窗口都含有 CaptureModeToggleSwitch；CloseButton 只出现在覆盖层。
                    if (FindById(w, OverlayCloseId) == null) continue;
                    if (FindById(w, OverlayToggleId) == null) continue;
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
                return parent.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool IsAlive(AutomationElement overlay)
        {
            try
            {
                System.Windows.Rect r = overlay.Current.BoundingRectangle;
                return !r.IsEmpty;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void TryCloseOverlay(AutomationElement overlay)
        {
            try
            {
                AutomationElement close = FindById(overlay, OverlayCloseId);
                if (close == null) return;
                InvokePattern invoke = close.GetCurrentPattern(InvokePattern.Pattern) as InvokePattern;
                if (invoke != null) invoke.Invoke();
            }
            catch (Exception)
            {
                // 尽力清理；失败时用户仍可按 Esc 关闭覆盖层。
            }
        }

        /// <summary>
        /// 把覆盖层的「截图 / 屏幕录制」切换开关设为目标状态。
        /// ToggleSwitch 在 UIA 中是支持 TogglePattern 的按钮，On 表示屏幕录制。
        /// </summary>
        private static void EnsureCaptureMode(AutomationElement overlay, bool record)
        {
            DateTime deadline = DateTime.UtcNow + CaptureModeTimeout;
            Exception last = null;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    AutomationElement toggle = FindById(overlay, OverlayToggleId);
                    if (toggle == null)
                    {
                        if (!IsAlive(overlay)) throw new InvalidOperationException("Snipping Tool overlay closed before its capture mode could be set.");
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
                        Thread.Sleep(350);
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
                    if (!IsAlive(overlay)) throw new InvalidOperationException("Snipping Tool overlay closed before its capture mode could be set.", ex);
                    Thread.Sleep(150);
                }
            }
            throw new InvalidOperationException("Timed out switching the Snipping Tool capture mode." + (last != null ? " " + last.Message : ""), last);
        }

        /// <summary>
        /// 在「截图区域 / 录制区域」下拉菜单中选择 矩形 / 窗口 / 全屏。
        /// 截图模式有 矩形、窗口、全屏、任意多边形 四项；录制模式有 矩形、窗口 两项。
        /// 选择「全屏」会立即完成截图并关闭覆盖层；其他模式选好后等待用户点击窗口或拖拽矩形。
        /// </summary>
        private static void SelectRegionMode(AutomationElement overlay, bool record, string mode)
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
                    AutomationElement combo = FindById(overlay, OverlayComboId);
                    if (combo == null)
                    {
                        if (!IsAlive(overlay)) throw new ElementNotAvailableException("Snipping Tool overlay closed.");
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
                    List<AutomationElement> items = FindPopupItems(overlay, comboWidth);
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

                    if (!IsAlive(overlay))
                    {
                        // 截图模式下选择「全屏」会立即截图并关闭覆盖层，这是正常完成。
                        if (mode == "fullscreen") return;
                        throw new InvalidOperationException("Snipping Tool overlay closed unexpectedly while selecting '" + mode + "'.");
                    }

                    // 通过下拉菜单的 Selection 验证选择已经生效，避免动画/刷新过程中的瞬时状态。
                    AutomationElement combo2 = FindById(overlay, OverlayComboId);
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
                                if (mode == "fullscreen")
                                {
                                    // 极少数情况下覆盖层已处于「全屏」待确认状态，重新选择不会触发截图。
                                    // 此时保留覆盖层，用户只需再按一次回车或点击即可完成。
                                    AppLog.Debug("Snipping Tool fullscreen mode selected but the overlay is still open.");
                                }
                                return;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!IsAlive(overlay))
                    {
                        if (mode == "fullscreen") return;
                        throw new InvalidOperationException("Snipping Tool overlay closed unexpectedly while selecting '" + mode + "'.", ex);
                    }
                    last = ex;
                    Thread.Sleep(160);
                }
            }
            throw new InvalidOperationException("Timed out selecting the Snipping Tool region mode '" + mode + "'." + (last != null ? " " + last.Message : ""), last);
        }

        private static string[] ModeNames(string mode)
        {
            if (mode == "fullscreen") return new string[] { "全屏", "全屏截图", "Full screen", "Full-screen", "Fullscreen" };
            if (mode == "window") return new string[] { "窗口", "窗口截图", "Window", "Window snip" };
            return new string[] { "矩形", "矩形截图", "Rectangle", "Rectangular", "Rectangular snip" };
        }

        /// <summary>
        /// 读取当前展开的覆盖层下拉菜单项。下拉弹出层属于覆盖层同一进程的顶层窗口；
        /// 只保留可见且宽度接近下拉菜单的项，从而排除组合框自身显示当前值的小项。
        /// </summary>
        private static List<AutomationElement> FindPopupItems(AutomationElement overlay, double comboWidth)
        {
            List<AutomationElement> result = new List<AutomationElement>();
            int pid;
            try { pid = overlay.Current.ProcessId; } catch (Exception) { return result; }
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
