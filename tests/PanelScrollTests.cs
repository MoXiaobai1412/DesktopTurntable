using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DesktopTurntable;

/// <summary>
/// Exercises the real control panel message loop, AutoScroll pages and the wheel message filter.
/// These tests intentionally run the form in a visible off-screen-free position: WinForms only
/// realizes AutoScroll offsets for handles that have actually been shown.
/// </summary>
internal static class PanelScrollTests
{
    private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static int _passed;
    private static int _failed;
    private static Form _form;
    private static Type _formType;
    private static Point _originalCursor;

    private const uint WM_MOUSEWHEEL = 0x020A;
    private const uint WM_COMMAND = 0x0111;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder buffer, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder buffer, int capacity);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("  PASS " + name); }
        else { _failed++; Console.WriteLine("  FAIL " + name); }
    }

    private static object Field(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, Flags);
        if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
        return field.GetValue(target);
    }

    private static void Invoke(object target, string name, params object[] args)
    {
        MethodInfo method = target.GetType().GetMethod(name, Flags);
        if (method == null) throw new MissingMethodException(target.GetType().FullName, name);
        try { method.Invoke(target, args); }
        catch (TargetInvocationException ex)
        {
            Exception inner = ex.InnerException;
            if (inner != null) throw inner;
            throw;
        }
    }

    private static void Pump(int milliseconds)
    {
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    private static string CurrentKey()
    {
        return (string)Field(_form, "_currentPage");
    }

    private static Panel CurrentPage()
    {
        IDictionary pages = (IDictionary)Field(_form, "_pages");
        return (Panel)pages[CurrentKey()];
    }

    private static int ScrollY(Panel page)
    {
        return Math.Max(0, -page.AutoScrollPosition.Y);
    }

    private static int MaxScroll(Panel page)
    {
        return Math.Max(0, page.DisplayRectangle.Height - page.ClientSize.Height);
    }

    private static bool LayoutIsSane(Panel page)
    {
        int expected = Math.Max(page.ClientSize.Height, page.AutoScrollMinSize.Height);
        return page.DisplayRectangle.Height <= expected + 1
            && ScrollY(page) <= MaxScroll(page) + 1;
    }

    private static void NavigateAndWait(string key, int waitMs)
    {
        Invoke(_form, "Navigate", key);
        Pump(waitMs);
    }

    private static bool SpaceEnabled()
    {
        Type settings = _form.GetType().Assembly.GetType("DesktopTurntable.AppSettings");
        if (settings == null) throw new InvalidOperationException("DesktopTurntable.AppSettings was not found");
        MethodInfo method = settings.GetMethod("IsSpaceEnabled", Flags);
        if (method == null) throw new MissingMethodException(settings.FullName, "IsSpaceEnabled");
        return (bool)method.Invoke(null, null);
    }

    private static void SendWheel(Panel page, int delta)
    {
        Point local = new Point(Math.Min(400, page.Width - 20), Math.Min(280, page.Height - 20));
        Point screen = page.PointToScreen(local);
        Cursor.Position = screen;
        long wp = ((long)(short)delta << 16) & 0xffffffffL;
        long lp = ((long)(screen.Y & 0xffff) << 16) | (uint)(screen.X & 0xffff);
        if (!PostMessage(page.Handle, WM_MOUSEWHEEL, new IntPtr(wp), new IntPtr(lp)))
            throw new InvalidOperationException("PostMessage(WM_MOUSEWHEEL) failed: " + Marshal.GetLastWin32Error());
    }

    /// <summary>Sends wheel notches, letting the message loop process each one before the next.</summary>
    private static void WheelBurst(int delta, int count, int spacingMs)
    {
        for (int i = 0; i < count; i++)
        {
            SendWheel(CurrentPage(), delta);
            Pump(spacingMs);
        }
    }

    /// <summary>Posts a wheel notch to the control under the cursor, as a real hover does.</summary>
    private static void SendWheelTo(Control target, int delta)
    {
        Point screen = target.PointToScreen(new Point(target.Width / 2, target.Height / 2));
        Cursor.Position = screen;
        long wp = ((long)(short)delta << 16) & 0xffffffffL;
        long lp = ((long)(screen.Y & 0xffff) << 16) | (uint)(screen.X & 0xffff);
        if (!PostMessage(target.Handle, WM_MOUSEWHEEL, new IntPtr(wp), new IntPtr(lp)))
            throw new InvalidOperationException("PostMessage(WM_MOUSEWHEEL) failed: " + Marshal.GetLastWin32Error());
    }

    private static int SliderValue(Control slider)
    {
        return (int)slider.GetType().GetProperty("Value", Flags).GetValue(slider, null);
    }

    private static bool IsOnScreen(Panel page, Control control)
    {
        if (!page.Visible || !control.Visible) return false;
        Point screen = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
        return page.RectangleToScreen(page.ClientRectangle).Contains(screen);
    }

    private static void TestSingleNotchAndGestureReset()
    {
        Console.WriteLine("sensitivity / one notch and slow notches");
        NavigateAndWait("general", 650);
        WheelBurst(-120, 1, 20);
        Pump(150);
        Check(CurrentKey() == "general", "one notch at a boundary does not flip the page");
        Pump(750);
        WheelBurst(-120, 1, 20);
        Pump(750);
        WheelBurst(-120, 1, 20);
        Pump(200);
        Check(CurrentKey() == "general", "notches separated by more than the 650 ms gap do not accumulate");

        Pump(750);
        NavigateAndWait("backdrop-home", 650);
        Panel backdrop = CurrentPage();
        Check(ScrollY(backdrop) == 0, "direct navigation returns to the top of backdrop settings");
        WheelBurst(120, 1, 20);
        Pump(150);
        Check(CurrentKey() == "backdrop-home" && ScrollY(backdrop) == 0,
            "one upward notch at the top does not jump to the previous page");
    }

    private static void TestBoundaryLandingsAndCooldown()
    {
        Console.WriteLine("wheel gesture / boundary landings and transition cooldown");
        NavigateAndWait("general", 650);
        CurrentPage().AutoScrollPosition = new Point(0, MaxScroll(CurrentPage()));
        Pump(100);
        string firstNext = SpaceEnabled() ? "space-settings" : "appearance-settings";
        // Three notches cross the threshold; the fourth and fifth belong to the same fast burst
        // and must be swallowed while the page is fading / in its post-transition cooldown.
        WheelBurst(-120, 5, 20);
        Pump(900);
        string key = CurrentKey();
        Panel page = CurrentPage();
        Check(key == firstNext, "three fast downward notches advance from general");
        // The landing page may not have a scroll range at every screen size; zero is then already its bottom.
        // A scrollable bottom landing is covered again below (appearance-settings -> backdrop-home).
        Check(ScrollY(page) == MaxScroll(page),
            "downward page change lands at the bottom");
        Check(LayoutIsSane(page), "downward landing has no inflated DisplayRectangle or blank range");

        NavigateAndWait("appearance-settings", 650);
        page = CurrentPage();
        page.AutoScrollPosition = new Point(0, MaxScroll(page));
        Pump(120);
        int bottom = MaxScroll(page);
        Check(ScrollY(page) == bottom && bottom > 0, "view settings can be scrolled to its bottom");
        WheelBurst(-120, 3, 25);
        Pump(900);
        page = CurrentPage();
        Check(CurrentKey() == "backdrop-home" && ScrollY(page) == MaxScroll(page),
            "three downward notches at the bottom land on the next page bottom");
        Check(LayoutIsSane(page), "bottom landing on backdrop settings keeps a valid layout");

        // Navigate("same page") deliberately refreshes in place instead of resetting scroll.
        page.AutoScrollPosition = Point.Empty;
        Pump(150);
        Check(CurrentKey() == "backdrop-home" && ScrollY(page) == 0, "backdrop settings is back at its top");
        WheelBurst(120, 3, 25);
        Pump(900);
        page = CurrentPage();
        Check(CurrentKey() == "appearance-settings" && ScrollY(page) == 0,
            "three upward notches at the top land on the previous page top");
        Check(LayoutIsSane(page), "top landing on view settings starts at its real heading");

        NavigateAndWait("general", 650);
        WheelBurst(120, 3, 25);
        Pump(300);
        Check(CurrentKey() == "general", "the first page does not wrap upward");
    }

    private static void TestRefreshKeepsScrollAndLayout()
    {
        Console.WriteLine("refresh / scroll offsets survive in-place RefreshState");
        string[] keys = { "general", "space-settings", "space-plugins", "appearance-settings", "backdrop-home", "icons", "help" };
        for (int k = 0; k < keys.Length; k++)
        {
            string key = keys[k];
            NavigateAndWait(key, 550);
            if (CurrentKey() != key) continue;
            Panel page = CurrentPage();
            int max = MaxScroll(page);
            int mid = Math.Min(180, max);
            if (mid > 0)
            {
                page.AutoScrollPosition = new Point(0, mid);
                Pump(100);
                int before = ScrollY(page);
                Invoke(_form, "RefreshAll");
                Pump(180);
                Check(ScrollY(page) == before && LayoutIsSane(page),
                    key + " keeps its mid-scroll offset after RefreshAll");
            }
            if (max > 0)
            {
                page.AutoScrollPosition = new Point(0, MaxScroll(page));
                Pump(120);
                int beforeBottom = ScrollY(page);
                Invoke(_form, "RefreshAll");
                Pump(180);
                Check(ScrollY(page) == beforeBottom && beforeBottom == MaxScroll(page) && LayoutIsSane(page),
                    key + " keeps its bottom offset and layout after RefreshAll");
            }
            else
            {
                Invoke(_form, "RefreshAll");
                Pump(180);
                Check(ScrollY(page) == 0 && LayoutIsSane(page), key + " stays at top after RefreshAll");
            }
        }
    }

    private static void TestReportedBackdropReturnPath()
    {
        Console.WriteLine("reported path / scrolled help -> custom icons -> wheel up");
        // The effects center now pages its cards, so its short pages fit without scrolling.
        // Use the long help page to exercise the original stale-scroll path before returning
        // through the effects store to the top of the effects center.
        NavigateAndWait("help", 650);
        Panel help = CurrentPage();
        help.AutoScrollPosition = new Point(0, MaxScroll(help));
        Pump(120);
        int helpBottom = MaxScroll(help);
        Check(ScrollY(help) == helpBottom && helpBottom > 0, "help page is at its bottom before leaving");

        NavigateAndWait("icons", 650);
        Panel icons = CurrentPage();
        Check(CurrentKey() == "icons" && ScrollY(icons) == 0 && LayoutIsSane(icons),
            "leaving the scrolled help page shows the custom icon page at its top without a blank band");
        WheelBurst(120, 3, 25);
        Pump(900);
        Check(CurrentKey() == "backdrop-store" && ScrollY(CurrentPage()) == 0,
            "effect store is directly above custom icons");
        WheelBurst(120, 3, 25);
        Pump(900);
        Panel backdrop = CurrentPage();
        Check(CurrentKey() == "backdrop-home" && ScrollY(backdrop) == 0,
            "wheel up from effect store returns to the backdrop page top");
        Check(MaxScroll(backdrop) == 0 && ScrollY(backdrop) == 0,
            "paginated backdrop page fits its viewport and is not left at an old scroll offset");
        Check(LayoutIsSane(backdrop), "returned backdrop page has no oversized blank area");
    }

    private static void TestWheelOverSliders()
    {
        Console.WriteLine("wheel / sliders follow the page scroll and page-flip gesture");
        // A SliderCard on a scrollable page: the wheel scrolls the page and never edits the value.
        NavigateAndWait("general", 650);
        Size originalSize = _form.ClientSize;
        _form.ClientSize = new Size(originalSize.Width, Math.Max(_form.MinimumSize.Height, 500));
        Pump(250);
        Panel general = CurrentPage();
        Control sensitivity = (Control)Field(general, "_sensitivityCard");
        int sensitivityValue = SliderValue(sensitivity);
        int beforeY = ScrollY(general);
        Check(MaxScroll(general) > 0, "general page is scrollable in the shorter test window");
        Check(IsOnScreen(general, sensitivity), "sensitivity slider is inside the visible viewport before the wheel test");
        SendWheelTo(sensitivity, -120);
        Pump(250);
        Check(CurrentKey() == "general" && ScrollY(general) > beforeY,
            "wheel down over a SliderCard scrolls the page");
        Check(SliderValue(sensitivity) == sensitivityValue,
            "SliderCard value is unchanged by a wheel notch");
        _form.ClientSize = originalSize;
        Pump(250);

        // A SliderRow at the bottom boundary: wheel up scrolls back, three fast downward notches flip.
        NavigateAndWait("appearance-settings", 650);
        Panel appearance = CurrentPage();
        appearance.AutoScrollPosition = new Point(0, MaxScroll(appearance));
        Pump(150);
        Control tuning = (Control)Field(appearance, "_tuningCard");
        Control blur = (Control)Field(tuning, "BlurSlider");
        int blurValue = SliderValue(blur);
        int bottom = ScrollY(appearance);
        Check(bottom == MaxScroll(appearance) && bottom > 0,
            "view settings is at its bottom before the slider wheel test");
        Check(IsOnScreen(appearance, blur), "blur slider is inside the visible viewport at the page bottom");
        SendWheelTo(blur, 120);
        Pump(250);
        Check(CurrentKey() == "appearance-settings" && ScrollY(appearance) < bottom,
            "wheel up over a SliderRow scrolls the page back toward the top");
        Check(SliderValue(blur) == blurValue,
            "SliderRow value is unchanged by a wheel notch");

        appearance.AutoScrollPosition = new Point(0, MaxScroll(appearance));
        Pump(150);
        bottom = ScrollY(appearance);
        Check(bottom == MaxScroll(appearance) && bottom > 0, "view settings returns to its bottom");
        for (int i = 0; i < 3; i++)
        {
            SendWheelTo(blur, -120);
            Pump(25);
        }
        Pump(900);
        Check(CurrentKey() == "backdrop-home",
            "wheel over a SliderRow at the page bottom flips to the next page");
        Check(SliderValue(blur) == blurValue,
            "SliderRow value is unchanged while the wheel gesture flips the page");
    }

    private static void TestBackdropGridInlineDelete()
    {
        Console.WriteLine("backdrop grid / no plugin manager section, inline delete on plugin cards");
        string oldOverride = BackdropEffectRegistry.DirectoryOverride;
        string tempDir = Path.Combine(Path.GetTempPath(), "DT_PanelBackdrop_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string pluginDll = Path.Combine(tempDir, "PanelTestEffect.dll");
        try
        {
            const string source = @"
using System.Drawing;
using DesktopTurntable;
public sealed class PanelTestEffect : BackdropEffect
{
    public override string Id { get { return ""panel-test-effect""; } }
    public override string DisplayName { get { return ""面板测试特效""; } }
    public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
    {
        using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 24, 34, 48))) g.FillRectangle(b, bounds);
    }
}
";
            string sourcePath = Path.Combine(tempDir, "PanelTestEffect.cs");
            File.WriteAllText(sourcePath, source, new UTF8Encoding(false));
            string csc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
            ProcessStartInfo psi = new ProcessStartInfo(csc,
                "/nologo /target:library /optimize+ /reference:System.Drawing.dll /reference:\"" + typeof(WheelForm).Assembly.Location +
                "\" /out:\"" + pluginDll + "\" \"" + sourcePath + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            string compilerOutput;
            bool compiled;
            using (Process p = Process.Start(psi))
            {
                compilerOutput = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                compiled = p.HasExited && p.ExitCode == 0;
            }
            Check(compiled && File.Exists(pluginDll), "temporary test effect plugin compiles");
            if (!compiled || !File.Exists(pluginDll))
            {
                Console.WriteLine(compilerOutput);
                return;
            }

            BackdropEffectRegistry.DirectoryOverride = tempDir;
            BackdropEffectRegistry.Reload();
            List<BackdropEffectEntry> entries = BackdropEffectRegistry.All();
            Check(entries.Count == 9 && BackdropEffectRegistry.PluginCount == 1, "registry discovers 8 built-ins and the test plugin");

            NavigateAndWait("icons", 650);
            NavigateAndWait("backdrop-home", 650);
            Panel page = CurrentPage();
            page.AutoScrollPosition = Point.Empty;
            Pump(150);
            Check(CurrentKey() == "backdrop-home", "backdrop page is open for the layout check");
            Check(page.GetType().GetField("_manageCaption", Flags) == null && page.GetType().GetField("_manageCards", Flags) == null,
                "backdrop page no longer has the downloaded-plugin manager section");
            bool oldCaptionGone = true;
            foreach (Control c in page.Controls)
                if ((c.Text ?? "").IndexOf("已下载的灰幕特效插件", StringComparison.Ordinal) >= 0 || (c.Text ?? "").IndexOf("还没有下载任何灰幕特效插件", StringComparison.Ordinal) >= 0) oldCaptionGone = false;
            Check(oldCaptionGone, "no manager caption or empty-manager hint remains on the page");

            IList cards = (IList)Field(page, "_cards");
            Check(cards.Count == 9, "effect grid lists all 8 built-ins plus the downloaded plugin");
            int builtinDeleteButtons = 0, pluginDeleteButtons = 0, cardsWithChildren = 0;
            Control pluginDelete = null;
            Control pluginCard = null;
            int maxCardBottom = 0;
            for (int i = 0; i < cards.Count; i++)
            {
                Control card = (Control)cards[i];
                if (card.Bottom > maxCardBottom) maxCardBottom = card.Bottom;
                bool builtIn = (bool)card.GetType().GetField("BuiltIn", Flags).GetValue(card);
                int children = 0, deletes = 0;
                foreach (Control child in card.Controls)
                {
                    children++;
                    if (child.GetType().Name == "PillButton" && child.Text == "删除")
                    {
                        deletes++;
                        if (builtIn) builtinDeleteButtons++;
                        else { pluginDeleteButtons++; pluginDelete = child; pluginCard = card; }
                    }
                }
                if (children > 0) cardsWithChildren++;
            }
            Check(builtinDeleteButtons == 0, "built-in effect cards do not get a delete button");
            Check(pluginDeleteButtons == 1 && pluginDelete != null && pluginDelete.Visible, "the non-built-in effect card has one visible 删除 button");
            Check(cardsWithChildren == 1, "only plugin cards carry child buttons");
            Check(pluginDelete != null && (string)pluginDelete.AccessibleName == "删除插件 面板测试特效", "delete button is labelled for accessibility with its effect name");
            float uiScale = 1f;
            if (pluginCard != null)
            {
                Type themeType = pluginCard.GetType().Assembly.GetType("DesktopTurntable.PanelTheme");
                FieldInfo scaleField = themeType == null ? null : themeType.GetField("UiScale", Flags);
                if (scaleField != null) uiScale = Convert.ToSingle(scaleField.GetValue(null));
            }
            bool placedWell = false;
            if (pluginDelete != null && pluginCard != null)
            {
                Rectangle b = pluginDelete.Bounds;
                int dotCenterX = pluginCard.Width - (int)Math.Round(24f * uiScale);
                int dotLeft = dotCenterX - (int)Math.Round(10f * uiScale);
                int gap = dotLeft - b.Right;
                int expectedGap = (int)Math.Round(12f * uiScale);
                placedWell = b.Left > pluginCard.Width / 2 && gap >= expectedGap - 4 && gap <= expectedGap + 4 &&
                    Math.Abs((b.Top + b.Bottom) / 2.0 - pluginCard.Height / 2.0) <= 1.0;
            }
            Check(placedWell, "delete button sits immediately before (left of) the selection dot, vertically centred");
            int tail = page.AutoScrollMinSize.Height - maxCardBottom;
            Check(tail >= 20 && tail <= 75, "page content ends with the card grid (no empty manager band below it)");
            object captionLabel = Field(page, "_effectsCaption");
            string caption = captionLabel == null ? "" : (string)Field(captionLabel, "Trailing");
            Check(caption.IndexOf("共 9 种", StringComparison.Ordinal) >= 0, "effects caption counts the plugin card in the single grid");

            Type settingsType = _form.GetType().Assembly.GetType("DesktopTurntable.AppSettings");
            MethodInfo getBackdrop = settingsType.GetMethod("GetBackdropEffect", Flags);
            string backdropBefore = (string)getBackdrop.Invoke(null, null);
            bool sawConfirmation = false;
            // The modal MessageBox loop does not tick a WinForms Timer, so answer it from a
            // short-lived background thread the same way an external UI-automation driver would.
            uint testPid = (uint)Process.GetCurrentProcess().Id;
            Thread answer = new Thread(delegate()
            {
                int misses = 0;
                for (int i = 0; i < 120; i++)
                {
                    Thread.Sleep(60);
                    bool found = false;
                    bool fallback = i > 25;
                    EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                    {
                        if (!IsWindowVisible(hWnd)) return true;
                        uint pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (pid != testPid) return true;
                        StringBuilder cls = new StringBuilder(64);
                        GetClassName(hWnd, cls, cls.Capacity);
                        if (cls.ToString() != "#32770") return true;
                        StringBuilder title = new StringBuilder(256);
                        GetWindowText(hWnd, title, title.Capacity);
                        string dialogTitle = title.ToString();
                        if (dialogTitle == "删除插件")
                        {
                            found = true;
                            sawConfirmation = true;
                            PostMessage(hWnd, WM_COMMAND, new IntPtr(6), IntPtr.Zero); // IDYES
                        }
                        else if (fallback)
                        {
                            // Safety valve: never let a renamed dialog hang the test suite.
                            PostMessage(hWnd, WM_COMMAND, new IntPtr(2), IntPtr.Zero); // IDCANCEL
                        }
                        return true;
                    }, IntPtr.Zero);
                    if (found) misses = 0;
                    else if (sawConfirmation && ++misses >= 3) break;
                }
            });
            answer.IsBackground = true;
            answer.Start();
            MethodInfo onClick = typeof(Control).GetMethod("OnClick", Flags, null, new Type[] { typeof(EventArgs) }, null);
            onClick.Invoke(pluginDelete, new object[] { EventArgs.Empty });
            answer.Join(10000);
            Pump(250);
            Check(sawConfirmation, "pressing the card's delete button opens the existing delete confirmation");
            Check(!File.Exists(pluginDll), "confirming removes the plugin DLL");
            Check(BackdropEffectRegistry.PluginCount == 0 && BackdropEffectRegistry.All().Count == 8, "registry drops the plugin after confirmation");
            cards = (IList)Field(page, "_cards");
            Check(cards.Count == 8, "grid refreshes back to the 8 built-in cards");
            bool deleteButtonsLeft = false;
            for (int i = 0; i < cards.Count; i++)
                if (((Control)cards[i]).Controls.Count > 0) deleteButtonsLeft = true;
            Check(!deleteButtonsLeft, "no delete buttons remain after the plugin is removed");
            Check(CurrentKey() == "backdrop-home" && (string)getBackdrop.Invoke(null, null) == backdropBefore,
                "removing a plugin keeps the current backdrop selection unchanged");
            caption = (string)Field(Field(page, "_effectsCaption"), "Trailing");
            Check(caption.IndexOf("共 8 种", StringComparison.Ordinal) >= 0, "caption updates to 8 effects after deletion");
        }
        finally
        {
            BackdropEffectRegistry.DirectoryOverride = oldOverride;
            try { BackdropEffectRegistry.Reload(); } catch (Exception ex) { Console.WriteLine("  restore reload failed: " + ex.Message); }
            try { if (_form != null && CurrentKey() == "backdrop-home") Invoke(_form, "RefreshAll"); } catch { }
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [STAThread]
    private static int Main()
    {
        Console.WriteLine("PanelScrollTests");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        _originalCursor = Cursor.Position;
        try
        {
            _formType = typeof(WheelForm).Assembly.GetType("DesktopTurntable.ControlPanelForm");
            if (_formType == null) throw new InvalidOperationException("ControlPanelForm type was not found");
            ConstructorInfo ctor = _formType.GetConstructors(Flags)[0];
            _form = (Form)ctor.Invoke(new object[] { null, "overview" });
            _form.StartPosition = FormStartPosition.Manual;
            _form.Location = new Point(20, 20);
            _form.Show();
            Pump(550);

            TestSingleNotchAndGestureReset();
            TestBoundaryLandingsAndCooldown();
            TestRefreshKeepsScrollAndLayout();
            TestReportedBackdropReturnPath();
            TestWheelOverSliders();
            TestBackdropGridInlineDelete();
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("  FAIL unhandled exception: " + ex);
        }
        finally
        {
            try { Cursor.Position = _originalCursor; } catch { }
            if (_form != null) { try { _form.Close(); } catch { } try { _form.Dispose(); } catch { } }
        }
        Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
