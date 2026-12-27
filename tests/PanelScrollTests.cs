using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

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
        Console.WriteLine("reported path / backdrop bottom -> custom icons -> wheel up");
        NavigateAndWait("backdrop-home", 650);
        Panel backdrop = CurrentPage();
        backdrop.AutoScrollPosition = new Point(0, MaxScroll(backdrop));
        Pump(120);
        int backdropBottom = MaxScroll(backdrop);
        Check(ScrollY(backdrop) == backdropBottom && backdropBottom > 0, "backdrop settings is at its bottom before leaving");

        NavigateAndWait("icons", 650);
        Panel icons = CurrentPage();
        Check(CurrentKey() == "icons" && ScrollY(icons) == 0 && LayoutIsSane(icons),
            "leaving a scrolled page shows the custom icon page at its top without a blank band");
        int iconsMax = MaxScroll(icons);
        WheelBurst(120, 3, 25);
        Pump(900);
        backdrop = CurrentPage();
        Check(CurrentKey() == "backdrop-home" && ScrollY(backdrop) == 0,
            "wheel up at the top of custom icons returns to the backdrop page top");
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
