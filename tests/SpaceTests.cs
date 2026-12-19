using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DesktopTurntable;

internal static class SpaceTests
{
    private static WheelController _c;
    private static int _pass;
    private static int _fail;
    private static string _tempRoot;
    private static string _folderPin;
    private static string _appPin;
    private static string _spaceFile;
    private static int _hoverX;
    private static int _hoverY;
    private static readonly IntPtr Win1 = new IntPtr(0x1111);
    private static readonly IntPtr Win2 = new IntPtr(0x2222);

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        _tempRoot = Path.Combine(Path.GetTempPath(), "DT_SpaceTests_" + Guid.NewGuid().ToString("N"));
        _folderPin = Path.Combine(_tempRoot, "PinnedFolder");
        Directory.CreateDirectory(_folderPin);
        File.WriteAllText(Path.Combine(_folderPin, "a.txt"), "a");
        File.WriteAllText(Path.Combine(_folderPin, "b.txt"), "b");
        _appPin = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        if (!File.Exists(_appPin)) _appPin = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        _spaceFile = Path.Combine(_tempRoot, "space.txt");
        SpacePins.OverrideFile = _spaceFile;
        WheelSpaceBuilder.TestWindows = new List<OpenWindowInfo>();
        WheelSpaceBuilder.TestWindows.Add(new OpenWindowInfo { Hwnd = Win1, Title = "测试窗口一", ProcessPath = _appPin });
        WheelSpaceBuilder.TestWindows.Add(new OpenWindowInfo { Hwnd = Win2, Title = "测试窗口二", ProcessPath = _appPin });

        try
        {
            Scenario_Pins();
            Scenario_SpaceLayout();
            Scenario_Builder();
            Scenario_Controller();
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("UNEXPECTED EXCEPTION: " + ex);
        }
        finally
        {
            try { if (_c != null) { _c.Dispose(); _c = null; } } catch { }
            SpacePins.OverrideFile = null;
            WheelSpaceBuilder.TestWindows = null;
            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { }
        }
        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }

    private static void Scenario_Pins()
    {
        Console.WriteLine("SpacePins");
        List<string> eight = new List<string>();
        for (int i = 0; i < 8; i++) eight.Add(@"C:\pins\item" + i);
        Check(SpacePins.Save(eight), "Save accepts a list");
        List<string> loaded = SpacePins.Load();
        Check(loaded.Count == 6, "at most 6 pins are kept (" + loaded.Count + ")");
        Check(loaded[0] == @"C:\pins\item0" && loaded[5] == @"C:\pins\item5", "pin order is preserved");
        List<string> dup = new List<string>();
        dup.Add(_folderPin); dup.Add(_folderPin.ToUpperInvariant()); dup.Add(_appPin);
        Check(SpacePins.Save(dup), "Save with duplicates succeeds");
        loaded = SpacePins.Load();
        Check(loaded.Count == 2, "duplicate pins are collapsed (" + loaded.Count + ")");
        File.Delete(_spaceFile);
        Check(SpacePins.Load().Count == 0, "missing pin file loads as empty");
    }

    private static void Scenario_SpaceLayout()
    {
        Console.WriteLine("BuildSpace layout");
        Rectangle bounds = new Rectangle(0, 0, 2560, 1600);
        WheelLayout l = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 6, 18);
        Check(l.IsSpace && l.RingCount == 2 && l.Items.Count == 24, "6 pins + 18 windows yields 24 items over 2 rings (got " + l.Items.Count + ")");
        bool ringsOk = true;
        bool inBounds = true;
        bool hitOk = true;
        double rmax = Math.Min(2560, 1600) * 0.44;
        for (int i = 0; i < l.Items.Count; i++)
        {
            PlacedItem it = l.Items[i];
            if (i < 6 && it.Ring != 0) ringsOk = false;
            if (i >= 6 && it.Ring != 1) ringsOk = false;
            double dist = Math.Sqrt((it.X - 1280.0) * (it.X - 1280.0) + (it.Y - 800.0) * (it.Y - 800.0));
            double expected = i < 6 ? rmax * 0.32 : rmax * 0.70;
            if (Math.Abs(dist - expected) > 1.0) ringsOk = false;
            RectangleF fp = WheelLayout.GetItemFootprint(it.X, it.Y, l.IconPx, l.DpiScale);
            if (fp.Left < 0 || fp.Right > bounds.Width || fp.Top < 58 * 1.5 || fp.Bottom > bounds.Height - 90 * 1.5) inBounds = false;
            if (l.HitTest(it.X, it.Y) != i) hitOk = false;
        }
        Check(ringsOk, "items sit on the two space radii in order");
        Check(inBounds, "all footprints avoid the edges and title/hint bars");
        Check(hitOk, "HitTest finds every space item");
        Check(l.HubRadius > 20f && l.HubRadius < 200f, "space hub stays reasonable (" + l.HubRadius + ")");
        WheelLayout empty = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 0, 0);
        Check(empty.RingCount == 0 && empty.Items.Count == 0, "empty space has no rings or items");
        WheelLayout pinsOnly = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 6, 0);
        Check(pinsOnly.RingCount == 1 && pinsOnly.Items.Count == 6, "pins only uses a single ring");
        WheelLayout winOnly = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 0, 3);
        Check(winOnly.Items.Count == 3 && winOnly.HitTest(winOnly.Items[0].X, winOnly.Items[0].Y) == 0, "windows without pins still lay out");
    }

    private static void Scenario_Builder()
    {
        Console.WriteLine("WheelSpaceBuilder");
        SpacePins.Save(new List<string> { _folderPin, _appPin });
        WheelGeometry geo = new WheelGeometry(2560, 1600, 1.5f, 1280f, 800f);
        int pins, wins;
        LoadedPage page = WheelSpaceBuilder.Build(geo, out pins, out wins);
        try
        {
            Check(pins == 2, "two valid pins are reported (" + pins + ")");
            Check(wins == 2, "two test windows are reported (" + wins + ")");
            Check(page.Items.Count == 4, "page contains pins + windows (" + page.Items.Count + ")");
            Check(page.Sprites != null && page.Sprites.Length == page.Items.Count, "sprites are built for every space item");
            Check(page.Items[0].SpaceKind == WheelItem.KindSpaceFolder && page.Items[0].Entry.IsDirectory && string.Equals(page.Items[0].FullPath, _folderPin, StringComparison.OrdinalIgnoreCase), "pinned folder is classified and resolved");
            Check(page.Items[1].SpaceKind == WheelItem.KindSpaceApp, "pinned application is classified as app");
            Check(page.Items[2].SpaceKind == WheelItem.KindSpaceWindow && page.Items[2].WindowHandle == Win1, "open window keeps its handle");
            Check(page.Items[3].SpaceKind == WheelItem.KindSpaceWindow && page.Items[3].WindowHandle == Win2, "second window is listed");
            Check(page.IconPx == WheelLayout.SpaceIconPx(1.5f), "space icon size matches the layout");
        }
        finally { page.Dispose(); }
    }

    // ----- wheel thread helpers -----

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
            try { ok = cond(); } catch { ok = false; }
            if (ok) return true;
            if (unchecked(Environment.TickCount - end) >= 0) return false;
            Thread.Sleep(15);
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

    private static void MoveTo(int x, int y)
    {
        OnWheel(delegate
        {
            _c.TestSetCursor(x, y);
            _c.TestMouse(Native.WM_MOUSEMOVE, x, y, 0);
        });
    }

    private static bool HoverKind(int kind)
    {
        return OnWheel(delegate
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
                if (p.Items[idx].SpaceKind != kind) continue;
                _hoverX = (int)Math.Round(it.X);
                _hoverY = (int)Math.Round(it.Y);
                _c.TestSetCursor(_hoverX, _hoverY);
                _c.TestMouse(Native.WM_MOUSEMOVE, _hoverX, _hoverY, 0);
                return _c.TestHover == i;
            }
            return false;
        });
    }

    private static void ReleaseAtHover()
    {
        OnWheel(delegate
        {
            _c.TestSetButton(false);
            _c.TestMouse(Native.WM_LBUTTONUP, _hoverX, _hoverY, 0);
        });
    }

    private static bool IsActive()
    {
        return OnWheel(delegate { return _c.TestActive; });
    }

    private static bool StartSpaceAndWaitLoaded()
    {
        Press(300, 300);
        bool active = WaitFor(IsActive, 2500);
        bool loaded = active && WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && f.State == OverlayState.Ready && f.CurrentLayout != null && f.Page != null;
            });
        }, 8000);
        return active && loaded;
    }

    private static void Scenario_Controller()
    {
        Console.WriteLine("Wheel space controller");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        SpacePins.Save(new List<string> { _folderPin, _appPin });
        _c = new WheelController(delegate(string m) { Console.WriteLine("  [onError] " + m); }, true);
        string error;
        if (!_c.Start(out error)) { Check(false, "controller start: " + error); return; }
        _c.TestBlank = true;

        Check(StartSpaceAndWaitLoaded(), "blank long press opens the wheel space");
        Check(OnWheel(delegate { return _c.TestSpaceMode && _c.TestSpacePinCount == 2 && _c.TestSpaceWindowCount == 2 && _c.TestForm.CurrentLayout.Items.Count == 4 && _c.TestForm.CurrentLayout.RingCount == 2; }), "space reports 2 pins + 2 windows on 2 rings");

        Check(HoverKind(WheelItem.KindSpaceFolder), "pinned folder can be highlighted");
        bool expanded = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                return _c.TestActive && _c.TestDepth == 1 && !_c.TestSpaceMode
                    && string.Equals(_c.TestCurrentFolderPath, _folderPin, StringComparison.OrdinalIgnoreCase);
            });
        }, 4000);
        Check(expanded, "dwelling 0.5s on the pinned folder expands its wheel");
        bool folderLoaded = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && f.State == OverlayState.Ready && f.CurrentLayout != null && f.CurrentLayout.Items.Count == 2;
            });
        }, 5000);
        Check(folderLoaded, "expanded folder shows its items");

        MoveTo(60, 800);
        WaitFor(delegate { return OnWheel(delegate { return _c.TestHover < 0; }); }, 500);
        bool popped = WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && _c.TestDepth == 0 && _c.TestSpaceMode && f.CurrentLayout != null && f.CurrentLayout.Items.Count == 4;
            });
        }, 4500);
        Check(popped, "dwelling 1s on blank returns to the wheel space");

        int launchesBefore = 0, switchesBefore = 0;
        OnWheel(delegate { launchesBefore = _c.TestLaunchCountValue; switchesBefore = _c.TestSwitchCount; });
        Check(HoverKind(WheelItem.KindSpaceWindow), "open window can be highlighted");
        ReleaseAtHover();
        bool switched = WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        Check(switched && OnWheel(delegate { return _c.TestSwitchCount == switchesBefore + 1 && _c.TestSwitchedHwnd == Win1 && _c.TestLaunchCountValue == launchesBefore; }), "releasing on an open window switches to that window");

        Check(StartSpaceAndWaitLoaded(), "space opens again");
        Check(HoverKind(WheelItem.KindSpaceApp), "pinned application can be highlighted");
        ReleaseAtHover();
        WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        Check(OnWheel(delegate { return _c.TestLaunchCountValue == launchesBefore + 1 && string.Equals(_c.TestLaunchedPath, _appPin, StringComparison.OrdinalIgnoreCase) && _c.TestSwitchCount == switchesBefore + 1; }), "releasing on a pinned app launches it");

        Check(StartSpaceAndWaitLoaded(), "space opens again for cancel test");
        OnWheel(delegate { _c.TestSetButton(false); _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0); _c.TestSetCursor(300, 300); });
        WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        Check(OnWheel(delegate { return _c.TestLaunchCountValue == launchesBefore + 1 && _c.TestSwitchCount == switchesBefore + 1 && _c.TestLaunchedPath == _appPin; }), "releasing in place cancels without launching");

        // empty space
        List<OpenWindowInfo> savedWindows = WheelSpaceBuilder.TestWindows;
        WheelSpaceBuilder.TestWindows = new List<OpenWindowInfo>();
        SpacePins.Save(new List<string>());
        try
        {
            Press(300, 300);
            WaitFor(IsActive, 2500);
            bool emptyOk = WaitFor(delegate
            {
                return OnWheel(delegate
                {
                    return _c.TestActive && _c.TestSpaceMode && _c.TestForm.State == OverlayState.Empty;
                });
            }, 4000);
            Check(emptyOk, "space without pins or windows reports Empty");
            OnWheel(delegate { _c.TestSetButton(false); _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0); });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        }
        finally
        {
            WheelSpaceBuilder.TestWindows = savedWindows;
            SpacePins.Save(new List<string> { _folderPin, _appPin });
        }
    }
}
