using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using DesktopTurntable;

internal static class GestureTests
{
    private static WheelController _c;
    private static int _pass;
    private static int _fail;
    private static string _many;
    private static string _empty;
    private static string _lastErrorText;
    private static int _hoverCursorX;
    private static int _hoverCursorY;
    private static string _lastHoverPath;
    private static string _nestedRoot;

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string root = Environment.CurrentDirectory;
        _many = Path.GetFullPath(Path.Combine(root, "tests", "fixtures", "many"));
        _empty = Path.GetFullPath(Path.Combine(root, "tests", "fixtures", "empty"));
        if (!Directory.Exists(_many) || !Directory.Exists(_empty))
        {
            Console.WriteLine("Fixture directories missing: " + _many + " / " + _empty);
            return 2;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        WheelForm.SuppressWindow = true;

        _c = new WheelController(OnError, true);
        string error;
        if (!_c.Start(out error))
        {
            Console.WriteLine("Controller start failed: " + error);
            return 2;
        }
        _c.TestFolderPath = _many;
        _c.TestCenterX = 1280;
        _c.TestCenterY = 800;

        try
        {
            if (args.Length > 0 && args[0] == "one")
            {
                Scenario_LongPress_Load_And_Launch();
                Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
                return _fail == 0 ? 0 : 1;
            }
            Scenario_LongPress_Load_And_Launch();
            Scenario_ReleaseInPlace_Cancels();
            Scenario_DragToEmpty_Cancels();
            Scenario_Wheel_Flipping_And_Launch_On_Page2();
            Scenario_PageKeys_And_Escape();
            Scenario_RightClick_Cancels();
            Scenario_EarlyDrag_CancelsPress();
            Scenario_EarlyRelease_CancelsPress();
            Scenario_Disabled_IgnoresPress();
            Scenario_CenterFollowsFolderIcon_AndCornerCapacity();
            Scenario_MultiLevel_Dwell_Pop_And_Pages();
            Scenario_EmptyFolder_EntersAndCancels();
            Scenario_AdvancedSpace_HoldsOnNonDesktop();
            Scenario_GameMode_DisablesAdvancedSpace();
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("UNEXPECTED EXCEPTION: " + ex);
        }
        finally
        {
            try { ReleaseButton(); } catch { }
            try { _c.Dispose(); } catch { }
            try { if (!string.IsNullOrEmpty(_nestedRoot) && Directory.Exists(_nestedRoot)) Directory.Delete(_nestedRoot, true); } catch { }
        }

        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }

    private static void OnError(string message)
    {
        _lastErrorText = message;
        Console.WriteLine("  [onError] " + message);
    }

    // ----- wheel-thread helpers -----

    private static T OnWheel<T>(Func<T> f)
    {
        WheelForm form = _c.TestForm;
        IAsyncResult ar = form.BeginInvoke((Func<T>)f);
        return (T)form.EndInvoke(ar);
    }

    private static void OnWheel(Action a)
    {
        WheelForm form = _c.TestForm;
        IAsyncResult ar = form.BeginInvoke((Action)a);
        form.EndInvoke(ar);
    }

    private static bool WaitFor(Func<bool> cond, int timeoutMs)
    {
        int end = unchecked(Environment.TickCount + timeoutMs);
        while (true)
        {
            bool ok;
            try { ok = cond(); }
            catch { ok = false; }
            if (ok) return true;
            if (unchecked(Environment.TickCount - end) >= 0) return false;
            Thread.Sleep(15);
        }
    }

    private static void Check(bool ok, string name)
    {
        if (ok)
        {
            _pass++;
            Console.WriteLine("  PASS " + name);
        }
        else
        {
            _fail++;
            Console.WriteLine("  FAIL " + name);
        }
    }

    private static void Press(int x, int y)
    {
        OnWheel(delegate
        {
            _c.TestSetCursor(x, y);
            _c.TestSetButton(true);
            _c.TestMouse(Native.WM_LBUTTONDOWN, x, y, 0);
        });
    }

    private static void ReleaseButton()
    {
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE);
        });
    }

    private static bool IsActive()
    {
        return OnWheel(delegate { return _c.TestActive; });
    }

    private static bool IsIdle()
    {
        return OnWheel(delegate { return !_c.TestActive; });
    }

    private static void StartWheelAndWaitLoaded(int x, int y)
    {
        Press(x, y);
        bool active = WaitFor(IsActive, 2000);
        Check(active, "long press enters the wheel");
        bool loaded = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && f.Page != null && f.CurrentLayout != null;
            });
        }, 6000);
        Check(loaded, "page data finished loading");
    }

    private static void ForceCancel()
    {
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE);
        });
        WaitFor(IsIdle, 1500);
    }

    private static void MakeLink(string lnkPath, string targetPath)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(shellType);
        object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
        Type sc = shortcut.GetType();
        sc.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
        sc.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }

    private static void MoveTo(int x, int y)
    {
        OnWheel(delegate
        {
            _c.TestSetCursor(x, y);
            _c.TestMouse(Native.WM_MOUSEMOVE, x, y, 0);
        });
    }

    private static bool HoverItemByPath(string path)
    {
        bool ok = OnWheel(delegate
        {
            WheelForm f = _c.TestForm;
            WheelLayout l = f.CurrentLayout;
            LoadedPage p = f.Page;
            if (l == null || p == null) return false;
            for (int i = 0; i < l.Items.Count; i++)
            {
                PlacedItem it = l.Items[i];
                int idx = it.ItemIndex;
                if (idx < 0 || idx >= p.Items.Count) continue;
                if (string.Equals(p.Items[idx].FullPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    _hoverCursorX = (int)Math.Round(it.X);
                    _hoverCursorY = (int)Math.Round(it.Y);
                    _c.TestSetCursor(_hoverCursorX, _hoverCursorY);
                    _c.TestMouse(Native.WM_MOUSEMOVE, _hoverCursorX, _hoverCursorY, 0);
                    return _c.TestHover == i;
                }
            }
            return false;
        });
        return ok;
    }

    private static bool HoverItemByIndex(int layoutIndex)
    {
        string path = null;
        bool ok = OnWheel(delegate
        {
            WheelForm f = _c.TestForm;
            WheelLayout l = f.CurrentLayout;
            LoadedPage p = f.Page;
            if (l == null || p == null || layoutIndex < 0 || layoutIndex >= l.Items.Count) return false;
            PlacedItem it = l.Items[layoutIndex];
            int idx = it.ItemIndex;
            if (idx < 0 || idx >= p.Items.Count) return false;
            path = p.Items[idx].FullPath;
            _hoverCursorX = (int)Math.Round(it.X);
            _hoverCursorY = (int)Math.Round(it.Y);
            _c.TestSetCursor(_hoverCursorX, _hoverCursorY);
            _c.TestMouse(Native.WM_MOUSEMOVE, _hoverCursorX, _hoverCursorY, 0);
            return _c.TestHover == layoutIndex;
        });
        _lastHoverPath = path;
        return ok;
    }

    // ----- scenarios -----

    private static void Scenario_LongPress_Load_And_Launch()
    {
        Console.WriteLine("[Scenario] long press, load, hover, launch");
        int launchedBefore = _c.TestLaunchCount;
        int start = Environment.TickCount;
        Press(100, 100);
        Thread.Sleep(280);
        Check(!IsActive(), "not active at ~280ms (below 0.5s threshold)");
        bool active = WaitFor(IsActive, 1500);
        int elapsed = unchecked(Environment.TickCount - start);
        Check(active, "active after holding past 0.5s");
        Check(elapsed >= 450 && elapsed < 1500, "activation latency is about 0.5s (was " + elapsed + "ms)");

        bool loaded = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return f.Page != null && f.CurrentLayout != null;
            });
        }, 6000);
        Check(loaded, "catalog and first page loaded");
        if (!loaded) { ForceCancel(); return; }

        int rings = OnWheel(delegate { return _c.TestForm.CurrentLayout.RingCount; });
        int items = OnWheel(delegate { return _c.TestForm.CurrentLayout.Items.Count; });
        int pageIndex = OnWheel(delegate { return _c.TestPageIndex; });
        float layoutCx = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterX; });
        float layoutCy = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterY; });
        int pageCount = OnWheel(delegate { return _c.TestForm.CurrentLayout.PageCount; });
        int total = OnWheel(delegate { return _c.TestForm.CurrentLayout.TotalCount; });
        Check(rings == 3, "125 items -> 3 rings, never more (got " + rings + ")");
        Check(items == 48, "page 1 holds the 48 visible slots (got " + items + ")");
        Check(pageIndex == 0, "page index is 0");
        Check(pageCount == 3 && total == 125, "125 items -> 3 pages (" + pageCount + " pages, " + total + " items)");
        Check(Math.Abs(layoutCx - 1280f) < 0.5f && Math.Abs(layoutCy - 800f) < 0.5f, "wheel centre follows the folder icon (" + layoutCx + "," + layoutCy + ")");

        int target = 7;
        string expected = null;
        float px = 0f, py = 0f;
        int itemIndex = -1;
        OnWheel(delegate
        {
            WheelLayout l = _c.TestForm.CurrentLayout;
            PlacedItem it = l.Items[target];
            px = it.X;
            py = it.Y;
            itemIndex = it.ItemIndex;
            expected = _c.TestForm.Page.Items[itemIndex].FullPath;
        });
        Check(!string.IsNullOrEmpty(expected), "expected launch path resolved");

        bool hookDown = OnWheel(delegate { return _c.TestHookLeftDown; });
        Check(hookDown, "hook tracks the left button as down during the gesture");
        IntPtr moveRet = OnWheel(delegate
        {
            _c.TestSetCursor((int)px, (int)py);
            return _c.TestMouse(Native.WM_MOUSEMOVE, (int)px, (int)py, 0);
        });
        Check(moveRet == IntPtr.Zero, "mouse move passes through while wheel is open (cursor is not frozen)");
        Check(_c.TestActive, "wheel stays open after moving the cursor");
        int hover = OnWheel(delegate { return _c.TestHover; });
        Check(hover == target, "cursor over item " + target + " sets hover (got " + hover + ")");

        IntPtr upRet = OnWheel(delegate
        {
            _c.TestSetButton(false);
            return _c.TestMouse(Native.WM_LBUTTONUP, (int)px, (int)py, 0);
        });
        Check(upRet == IntPtr.Zero, "button-up passes through while wheel is open (button state not stuck)");
        bool hookUp = OnWheel(delegate { return _c.TestHookLeftDown; });
        Check(!hookUp, "hook clears left button after release");
        Check(WaitFor(IsIdle, 1500), "releasing on an item closes the wheel");
        Check(_c.TestLaunchCount == launchedBefore + 1, "launch count incremented");
        Check(_c.TestLaunchedPath == expected, "launched the hovered item (" + _c.TestLaunchedPath + ")");
        bool hidden = OnWheel(delegate { return !_c.TestForm.Visible; });
        Check(hidden, "overlay hidden after launch");
    }

    private static void Scenario_ReleaseInPlace_Cancels()
    {
        Console.WriteLine("[Scenario] release in place cancels");
        int launchedBefore = _c.TestLaunchCount;
        StartWheelAndWaitLoaded(100, 100);
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, 100, 100, 0);
        });
        Check(WaitFor(IsIdle, 1500), "wheel closed");
        Check(_c.TestLaunchCount == launchedBefore, "no launch when released without dragging");
    }

    private static void Scenario_DragToEmpty_Cancels()
    {
        Console.WriteLine("[Scenario] drag to empty area cancels");
        int launchedBefore = _c.TestLaunchCount;
        StartWheelAndWaitLoaded(100, 100);
        OnWheel(delegate
        {
            _c.TestSetCursor(2500, 1500);
            _c.TestMouse(Native.WM_MOUSEMOVE, 2500, 1500, 0);
        });
        int hover = OnWheel(delegate { return _c.TestHover; });
        Check(hover == -1, "empty area has no hover (got " + hover + ")");
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, 2500, 1500, 0);
        });
        Check(WaitFor(IsIdle, 1500), "wheel closed");
        Check(_c.TestLaunchCount == launchedBefore, "no launch when released on empty area");
    }

    private static void Scenario_Wheel_Flipping_And_Launch_On_Page2()
    {
        Console.WriteLine("[Scenario] mouse wheel flips page and launches from page 2");
        int launchedBefore = _c.TestLaunchCount;
        StartWheelAndWaitLoaded(100, 100);
        if (!OnWheel(delegate { return _c.TestActive; })) return;

        int wheelDown = unchecked((int)((uint)(ushort)(short)-120 << 16));
        IntPtr ret = IntPtr.Zero;
        OnWheel(delegate { ret = _c.TestMouse(Native.WM_MOUSEWHEEL, 100, 100, wheelDown); });
        Check(ret == new IntPtr(1), "active wheel event is swallowed");

        bool page2 = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && _c.TestPageIndex == 1 && f.Page != null && f.Page.Items.Count == 48 && f.CurrentLayout != null;
            });
        }, 6000);
        Check(page2, "wheel down moved to page 2 (48 items)");
        if (!page2) { ForceCancel(); return; }
        int rings = OnWheel(delegate { return _c.TestForm.CurrentLayout.RingCount; });
        Check(rings == 3, "48 items -> 3 rings (got " + rings + ")");

        int target = 3;
        string expected = null;
        float px = 0f, py = 0f;
        OnWheel(delegate
        {
            WheelLayout l = _c.TestForm.CurrentLayout;
            PlacedItem it = l.Items[target];
            px = it.X;
            py = it.Y;
            expected = _c.TestForm.Page.Items[it.ItemIndex].FullPath;
        });
        OnWheel(delegate
        {
            _c.TestSetCursor((int)px, (int)py);
            _c.TestMouse(Native.WM_MOUSEMOVE, (int)px, (int)py, 0);
        });
        int hover = OnWheel(delegate { return _c.TestHover; });
        Check(hover == target, "hover on page 2 item (got " + hover + ")");
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, (int)px, (int)py, 0);
        });
        Check(WaitFor(IsIdle, 1500), "wheel closed");
        Check(_c.TestLaunchedPath == expected, "launched page 2 hovered item (" + _c.TestLaunchedPath + ")");
        Check(_c.TestLaunchCount == launchedBefore + 1, "launch count incremented");
    }

    private static void Scenario_PageKeys_And_Escape()
    {
        Console.WriteLine("[Scenario] PageDown/PageUp flip pages, Esc cancels");
        StartWheelAndWaitLoaded(100, 100);
        if (!OnWheel(delegate { return _c.TestActive; })) return;

        IntPtr ret = IntPtr.Zero;
        OnWheel(delegate { ret = _c.TestKey(Native.WM_KEYDOWN, Native.VK_NEXT); });
        Check(ret == new IntPtr(1), "PageDown swallowed while active");
        bool page2 = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestPageIndex == 1 && f.Page != null && f.Page.Items.Count == 48;
            });
        }, 6000);
        Check(page2, "PageDown -> page 2");
        OnWheel(delegate { ret = _c.TestKey(Native.WM_KEYUP, Native.VK_NEXT); });
        Check(ret == new IntPtr(1), "PageDown key-up swallowed");

        OnWheel(delegate { ret = _c.TestKey(Native.WM_KEYDOWN, Native.VK_PRIOR); });
        Check(ret == new IntPtr(1), "PageUp swallowed while active");
        bool page1 = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestPageIndex == 0 && f.Page != null && f.Page.Items.Count == 48;
            });
        }, 6000);
        Check(page1, "PageUp -> back to page 1");
        OnWheel(delegate { ret = _c.TestKey(Native.WM_KEYUP, Native.VK_PRIOR); });
        Check(ret == new IntPtr(1), "PageUp key-up swallowed");

        OnWheel(delegate { ret = _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); });
        Check(ret == new IntPtr(1), "Esc swallowed while active");
        Check(WaitFor(IsIdle, 1500), "Esc closes the wheel");
        OnWheel(delegate { ret = _c.TestKey(Native.WM_KEYUP, Native.VK_ESCAPE); });
        Check(ret == new IntPtr(1), "Esc key-up swallowed after cancel");
        OnWheel(delegate { _c.TestSetButton(false); });
    }

    private static void Scenario_RightClick_Cancels()
    {
        Console.WriteLine("[Scenario] right click cancels");
        int launchedBefore = _c.TestLaunchCount;
        StartWheelAndWaitLoaded(100, 100);
        if (!OnWheel(delegate { return _c.TestActive; })) return;
        IntPtr ret = IntPtr.Zero;
        OnWheel(delegate { ret = _c.TestMouse(Native.WM_RBUTTONDOWN, 100, 100, 0); });
        Check(ret == new IntPtr(1), "right click swallowed");
        Check(WaitFor(IsIdle, 1500), "right click closes the wheel");
        Check(_c.TestLaunchCount == launchedBefore, "right click does not launch");
        OnWheel(delegate { _c.TestSetButton(false); });
    }

    private static void Scenario_EarlyDrag_CancelsPress()
    {
        Console.WriteLine("[Scenario] dragging before 0.5s cancels long press");
        int launchedBefore = _c.TestLaunchCount;
        Press(100, 100);
        Thread.Sleep(120);
        OnWheel(delegate
        {
            _c.TestSetCursor(140, 140);
            _c.TestMouse(Native.WM_MOUSEMOVE, 140, 140, 0);
        });
        Thread.Sleep(650);
        Check(!IsActive(), "no wheel after early drag");
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, 140, 140, 0);
        });
        Check(_c.TestLaunchCount == launchedBefore, "no launch after early drag");
    }

    private static void Scenario_EarlyRelease_CancelsPress()
    {
        Console.WriteLine("[Scenario] releasing before 0.5s cancels long press");
        int launchedBefore = _c.TestLaunchCount;
        Press(100, 100);
        Thread.Sleep(150);
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, 100, 100, 0);
        });
        Thread.Sleep(650);
        Check(!IsActive(), "no wheel after early release");
        Check(_c.TestLaunchCount == launchedBefore, "no launch after early release");
    }

    private static void Scenario_Disabled_IgnoresPress()
    {
        Console.WriteLine("[Scenario] disabled controller ignores long press");
        int launchedBefore = _c.TestLaunchCount;
        OnWheel(delegate { _c.SetEnabled(false); });
        Thread.Sleep(80);
        Press(100, 100);
        Thread.Sleep(750);
        Check(!IsActive(), "no wheel while disabled");
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, 100, 100, 0);
            _c.SetEnabled(true);
        });
        Check(_c.TestLaunchCount == launchedBefore, "no launch while disabled");
    }

    private static void Scenario_CenterFollowsFolderIcon_AndCornerCapacity()
    {
        Console.WriteLine("[Scenario] centre follows folder icon; corner uses only visible quarter");
        int launchedBefore = _c.TestLaunchCount;
        int[] center = new int[] { 202, 125 };
        OnWheel(delegate { _c.TestCenterX = center[0]; _c.TestCenterY = center[1]; });
        StartWheelAndWaitLoaded(100, 100);
        if (!OnWheel(delegate { return _c.TestActive; })) return;

        int capacity = OnWheel(delegate
        {
            WheelGeometry g = new WheelGeometry(2560, 1600, 1.5f, 202f, 125f);
            return g.PageCapacity;
        });
        Check(capacity == 16, "corner position has 16 visible slots (got " + capacity + ")");

        float cx = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterX; });
        float cy = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterY; });
        Check(Math.Abs(cx - 202f) < 0.5f && Math.Abs(cy - 125f) < 0.5f, "wheel centre is the folder icon corner position (" + cx + "," + cy + ")");

        int items = OnWheel(delegate { return _c.TestForm.CurrentLayout.Items.Count; });
        int rings = OnWheel(delegate { return _c.TestForm.CurrentLayout.RingCount; });
        int pages = OnWheel(delegate { return _c.TestForm.CurrentLayout.PageCount; });
        Check(items == 16, "corner page 1 shows only the 16 visible items (got " + items + ")");
        Check(rings == 3, "corner page 1 uses 3 rings (got " + rings + ")");
        Check(pages == 8, "125 items at corner capacity 16 -> 8 pages (got " + pages + ")");

        bool allVisible = OnWheel(delegate
        {
            WheelLayout l = _c.TestForm.CurrentLayout;
            foreach (PlacedItem it in l.Items)
            {
                RectangleF fp = WheelLayout.GetItemFootprint(it.X, it.Y, l.IconPx, 1.5f);
                if (fp.Left < 0f || fp.Top < 0f || fp.Right > 2560f || fp.Bottom > 1600f) return false;
            }
            return true;
        });
        Check(allVisible, "every corner item (tile + label) stays on screen");

        // Page 2 at the corner still holds 16 items; the 8th page holds the remaining 13.
        int wheelDown = unchecked((int)((uint)(ushort)(short)-120 << 16));
        OnWheel(delegate { _c.TestMouse(Native.WM_MOUSEWHEEL, 100, 100, wheelDown); });
        bool page2 = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && _c.TestPageIndex == 1 && f.Page != null && f.Page.Items.Count == 16;
            });
        }, 6000);
        Check(page2, "corner page 2 has 16 items");
        if (!page2) { ForceCancel(); OnWheel(delegate { _c.TestCenterX = 1280; _c.TestCenterY = 800; }); return; }

        string expected = null;
        float px = 0f, py = 0f;
        OnWheel(delegate
        {
            WheelLayout l = _c.TestForm.CurrentLayout;
            PlacedItem it = l.Items[2];
            px = it.X;
            py = it.Y;
            expected = _c.TestForm.Page.Items[it.ItemIndex].FullPath;
        });
        OnWheel(delegate
        {
            _c.TestSetCursor((int)px, (int)py);
            _c.TestMouse(Native.WM_MOUSEMOVE, (int)px, (int)py, 0);
        });
        Check(OnWheel(delegate { return _c.TestHover; }) == 2, "corner item hover");
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, (int)px, (int)py, 0);
        });
        Check(WaitFor(IsIdle, 1500), "corner wheel closed");
        Check(_c.TestLaunchCount == launchedBefore + 1 && _c.TestLaunchedPath == expected, "launched the corner item");

        // A small folder uses fewer rings: 9 items -> 2 rings at the centre.
        OnWheel(delegate { _c.TestCenterX = 1280; _c.TestCenterY = 800; });
        string small = Path.Combine(Environment.CurrentDirectory, "tests", "fixtures", "small9");
        if (Directory.Exists(small))
        {
            OnWheel(delegate { _c.TestFolderPath = small; });
            StartWheelAndWaitLoaded(100, 100);
            if (OnWheel(delegate { return _c.TestActive; }))
            {
                int smallRings = OnWheel(delegate { return _c.TestForm.CurrentLayout.RingCount; });
                int smallItems = OnWheel(delegate { return _c.TestForm.CurrentLayout.Items.Count; });
                Check(smallRings == 2 && smallItems == 9, "9 items -> 2 rings, 9 placed (rings=" + smallRings + ", items=" + smallItems + ")");
                ForceCancel();
            }
            OnWheel(delegate { _c.TestFolderPath = _many; });
        }
    }

    private static void Scenario_MultiLevel_Dwell_Pop_And_Pages()
    {
        Console.WriteLine("[Scenario] multi-level: dwell 0.5s expand at cursor, blank 1s pop, pages per level");
        int launchedBefore = _c.TestLaunchCount;
        string root = Path.Combine(Path.GetTempPath(), "DesktopTurntableNested_" + Guid.NewGuid().ToString("N"));
        _nestedRoot = root;
        string inner = Path.Combine(root, "inner");
        Directory.CreateDirectory(inner);
        for (int i = 1; i <= 60; i++)
        {
            File.WriteAllText(Path.Combine(inner, "文件" + i.ToString("00") + ".txt"), "x");
        }
        string topFile = Path.Combine(root, "top.txt");
        File.WriteAllText(topFile, "x");
        string innerLink = Path.Combine(root, "innerlink.lnk");
        string fileLink = Path.Combine(root, "filelink.lnk");
        MakeLink(innerLink, inner);
        MakeLink(fileLink, topFile);

        OnWheel(delegate
        {
            _c.TestFolderPath = root;
            _c.TestSourcePath = null;
            _c.TestCenterX = 1280;
            _c.TestCenterY = 800;
        });
        StartWheelAndWaitLoaded(1280, 800);
        if (!OnWheel(delegate { return _c.TestActive; })) return;

        int rootItems = OnWheel(delegate { return _c.TestForm.CurrentLayout.Items.Count; });
        Check(rootItems == 4, "nested fixture root shows 4 entries (got " + rootItems + ")");

        // A shortcut to a file must NOT expand.
        Check(HoverItemByPath(fileLink), "hover file shortcut");
        Thread.Sleep(800);
        Check(OnWheel(delegate { return _c.TestActive && _c.TestDepth == 0; }), "shortcut to a file does not expand after 0.8s");

        // Hovering a folder for >0.5s expands it at the cursor position.
        Check(HoverItemByPath(inner), "hover inner folder");
        int t0 = Environment.TickCount;
        bool expanded = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && _c.TestDepth == 1 && f.State == OverlayState.Ready
                    && f.Page != null && f.CurrentLayout != null
                    && string.Equals(_c.TestCurrentFolderPath, inner, StringComparison.OrdinalIgnoreCase);
            });
        }, 6000);
        int expandMs = unchecked(Environment.TickCount - t0);
        Check(expanded, "hovering a folder 0.5s expands it (depth=1, took " + expandMs + " ms)");
        if (!expanded) { ForceCancel(); return; }
        Check(expandMs >= 400 && expandMs < 2500, "folder expansion happens after about 0.5s dwell (" + expandMs + " ms)");

        float ccx = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterX; });
        float ccy = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterY; });
        float curX = (float)_hoverCursorX;
        float curY = (float)_hoverCursorY;
        Check(Math.Abs(ccx - curX) <= 1f && Math.Abs(ccy - curY) <= 1f, "child wheel centre is at the cursor position, not the parent centre (" + ccx + "," + ccy + ")");

        int childPages = OnWheel(delegate { return _c.TestForm.CurrentLayout.PageCount; });
        Check(childPages >= 2, "child folder has its own pages (pages=" + childPages + ")");

        int wheelDown = unchecked((int)((uint)(ushort)(short)-120 << 16));
        OnWheel(delegate
        {
            _c.TestSetCursor(_hoverCursorX, _hoverCursorY);
            _c.TestMouse(Native.WM_MOUSEWHEEL, _hoverCursorX, _hoverCursorY, wheelDown);
        });
        bool childPage2 = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && _c.TestDepth == 1 && _c.TestPageIndex == 1 && f.Page != null && f.State == OverlayState.Ready;
            });
        }, 6000);
        Check(childPage2, "mouse wheel flips pages inside the child folder");
        if (!childPage2) { ForceCancel(); return; }

        // Blank area for >1s pops back to the parent level.
        MoveTo(30, 1500);
        t0 = Environment.TickCount;
        bool popped = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && _c.TestDepth == 0 && f.State == OverlayState.Ready
                    && f.Page != null && string.Equals(_c.TestCurrentFolderPath, root, StringComparison.OrdinalIgnoreCase);
            });
        }, 5000);
        int popMs = unchecked(Environment.TickCount - t0);
        Check(popped, "blank area for about 1s returns to the parent level (took " + popMs + " ms)");
        if (!popped) { ForceCancel(); return; }
        Check(popMs >= 900 && popMs < 3000, "pop returns after about 1s of blank dwell (" + popMs + " ms)");

        int pItems = OnWheel(delegate { return _c.TestForm.CurrentLayout.Items.Count; });
        int pPage = OnWheel(delegate { return _c.TestPageIndex; });
        float pcx = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterX; });
        float pcy = OnWheel(delegate { return _c.TestForm.CurrentLayout.CenterY; });
        Check(pItems == 4 && pPage == 0, "parent level restored its page (items=" + pItems + ", page=" + pPage + ")");
        Check(Math.Abs(pcx - 1280f) < 0.5f && Math.Abs(pcy - 800f) < 0.5f, "parent wheel centre restored (" + pcx + "," + pcy + ")");

        // A folder shortcut (target is a directory) expands too, preserving the .lnk as source path.
        Check(HoverItemByPath(innerLink), "hover folder shortcut");
        bool expanded2 = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && _c.TestDepth == 1 && f.State == OverlayState.Ready
                    && f.Page != null && string.Equals(_c.TestCurrentFolderPath, inner, StringComparison.OrdinalIgnoreCase);
            });
        }, 6000);
        Check(expanded2, "folder shortcut expands its target folder (depth=1)");
        if (!expanded2) { ForceCancel(); return; }
        bool srcOk = OnWheel(delegate { return string.Equals(_c.TestCurrentSourcePath, innerLink, StringComparison.OrdinalIgnoreCase); });
        Check(srcOk, "folder shortcut keeps the .lnk as the level source path");

        int depthBeforeLaunch = OnWheel(delegate { return _c.TestDepth; });
        Check(HoverItemByIndex(0), "hover an item in the nested level");
        string expected = _lastHoverPath;
        Check(!string.IsNullOrEmpty(expected), "nested level item path resolved");
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, _hoverCursorX, _hoverCursorY, 0);
        });
        Check(WaitFor(IsIdle, 2000), "nested wheel closes on release");
        Check(_c.TestLaunchCount == launchedBefore + 1 && string.Equals(_c.TestLaunchedPath, expected, StringComparison.OrdinalIgnoreCase), "launched the nested item (" + _c.TestLaunchedPath + ")");
        Check(OnWheel(delegate { return _c.TestDepth; }) == 0, "level stack cleared when the wheel ends (" + depthBeforeLaunch + " -> 0)");

        OnWheel(delegate
        {
            _c.TestFolderPath = _many;
            _c.TestSourcePath = null;
            _c.TestCenterX = 1280;
            _c.TestCenterY = 800;
        });
    }

    private static void Scenario_EmptyFolder_EntersAndCancels()
    {
        Console.WriteLine("[Scenario] empty folder enters the wheel and cancels");
        int launchedBefore = _c.TestLaunchCount;
        OnWheel(delegate { _c.TestFolderPath = _empty; });
        Press(100, 100);
        Check(WaitFor(IsActive, 2000), "empty folder still enters the wheel");
        bool loaded = WaitFor(delegate
        {
            return OnWheel(delegate { return _c.TestForm.Page != null; });
        }, 6000);
        Check(loaded, "empty catalog page loaded");
        OnWheel(delegate
        {
            _c.TestSetCursor(600, 600);
            _c.TestMouse(Native.WM_MOUSEMOVE, 600, 600, 0);
        });
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, 600, 600, 0);
        });
        Check(WaitFor(IsIdle, 1500), "empty folder wheel closed");
        Check(_c.TestLaunchCount == launchedBefore, "no launch from empty folder");
        OnWheel(delegate { _c.TestFolderPath = _many; });
    }

    private static void Scenario_AdvancedSpace_HoldsOnNonDesktop()
    {
        Console.WriteLine("[Scenario] advanced space opens on non-desktop with both buttons held");
        bool oldEnabled = AppSettings.IsEnabled();
        bool oldAdvanced = AppSettings.IsAdvancedSpaceEnabled();
        bool oldGame = AppSettings.IsGameModeOn();
        bool oldSpace = AppSettings.IsSpaceEnabled();
        int oldDelay = AppSettings.GetPressDelayMs();
        int launchedBefore = _c.TestLaunchCount;
        try
        {
            AppSettings.SetEnabled(true);
            AppSettings.SetSpaceEnabled(true);
            AppSettings.SetAdvancedSpaceEnabled(true);
            AppSettings.SetGameModeOn(false);
            AppSettings.SetPressDelayMs(320);
            OnWheel(delegate
            {
                _c.TestNonDesktopPress = true;
                _c.TestFolderPath = _many;
            });
            // Right down is delivered to the underlying app first (not swallowed); our hook remembers it.
            OnWheel(delegate { return _c.TestMouse(Native.WM_RBUTTONDOWN, 300, 300, 0); });
            Press(300, 300);
            Check(OnWheel(delegate { return _c.TestAdvancedCandidate; }), "non-desktop press becomes an advanced-mode candidate");
            Check(WaitFor(IsActive, 2500), "holding both buttons on a non-desktop page opens the wheel");
            Check(OnWheel(delegate { return _c.TestAdvancedMode; }), "the opened wheel is in advanced mode");
            Check(OnWheel(delegate { return _c.TestSpaceMode; }), "advanced mode opens the space ring, not a folder");
            IntPtr rightUp = OnWheel(delegate { return _c.TestMouse(Native.WM_RBUTTONUP, 300, 300, 0); });
            Check(rightUp == new IntPtr(1), "right button release is swallowed in advanced mode");
            Thread.Sleep(220);
            Check(IsActive(), "releasing the right button does not close the advanced wheel");
            OnWheel(delegate
            {
                _c.TestSetButton(false);
                _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0);
            });
            Check(WaitFor(IsIdle, 2000), "releasing the left button closes the advanced wheel");
            Check(_c.TestLaunchCount == launchedBefore, "advanced press without hovering an item launches nothing");
        }
        finally
        {
            try { OnWheel(delegate { _c.TestSetButton(false); _c.TestNonDesktopPress = false; _c.TestMouse(Native.WM_RBUTTONUP, 300, 300, 0); _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0); }); } catch { }
            Thread.Sleep(80);
            try { ForceCancel(); } catch { }
            AppSettings.SetPressDelayMs(oldDelay);
            AppSettings.SetAdvancedSpaceEnabled(oldAdvanced);
            AppSettings.SetGameModeOn(oldGame);
            AppSettings.SetSpaceEnabled(oldSpace);
            AppSettings.SetEnabled(oldEnabled);
        }
    }

    private static void Scenario_GameMode_DisablesAdvancedSpace()
    {
        Console.WriteLine("[Scenario] game mode suppresses advanced space on non-desktop pages");
        bool oldEnabled = AppSettings.IsEnabled();
        bool oldAdvanced = AppSettings.IsAdvancedSpaceEnabled();
        bool oldGame = AppSettings.IsGameModeOn();
        bool oldSpace = AppSettings.IsSpaceEnabled();
        int oldDelay = AppSettings.GetPressDelayMs();
        try
        {
            AppSettings.SetEnabled(true);
            AppSettings.SetSpaceEnabled(true);
            AppSettings.SetAdvancedSpaceEnabled(true);
            AppSettings.SetGameModeOn(true);
            AppSettings.SetPressDelayMs(300);
            OnWheel(delegate { _c.TestNonDesktopPress = true; });
            Press(320, 320);
            Check(!OnWheel(delegate { return _c.TestAdvancedCandidate; }), "game mode blocks the non-desktop candidate");
            Thread.Sleep(520);
            Check(!IsActive(), "game mode keeps advanced space closed after the delay");
            OnWheel(delegate
            {
                _c.TestSetButton(false);
                _c.TestMouse(Native.WM_LBUTTONUP, 320, 320, 0);
            });
            Thread.Sleep(80);
            Check(WaitFor(IsIdle, 800), "game mode leaves the controller idle");
        }
        finally
        {
            try { OnWheel(delegate { _c.TestSetButton(false); _c.TestNonDesktopPress = false; _c.TestMouse(Native.WM_LBUTTONUP, 320, 320, 0); }); } catch { }
            AppSettings.SetPressDelayMs(oldDelay);
            AppSettings.SetAdvancedSpaceEnabled(oldAdvanced);
            AppSettings.SetGameModeOn(oldGame);
            AppSettings.SetSpaceEnabled(oldSpace);
            AppSettings.SetEnabled(oldEnabled);
        }
    }
}
