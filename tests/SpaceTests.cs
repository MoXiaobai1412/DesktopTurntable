using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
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
    private static string _subParent;
    private static string _subFolder;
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
        // The Settings resident plugin was extracted to the store in v1.8.0.
        // Tests register their own resident plugin through TESTHOOKS, with no built-in fallback.
        WheelExpansionRegistry.TestExpansions.Add(new TestResidentExpansion());

        try
        {
            _subParent = Path.Combine(_tempRoot, "HubReleaseParent");
            _subFolder = Path.Combine(_subParent, "子文件夹");
            Directory.CreateDirectory(_subFolder);
            File.WriteAllText(Path.Combine(_subParent, "z.txt"), "z");
            File.WriteAllText(Path.Combine(_subFolder, "inner.txt"), "i");
            Scenario_Pins();
            Scenario_SpaceLayout();
            Scenario_Builder();
            Scenario_Controller();
            Scenario_Paging();
            Scenario_HoverAnimation();
            Scenario_HubReleaseOpensFolder();
            Scenario_CloseButtonAndTabs();
            Scenario_WindowExpansion();
            Scenario_CommunicationApps();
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
            BrowserTabs.TestTabs = null;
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
        string msg;
        Check(SpacePins.TryAdd(_folderPin, out msg) && SpacePins.Load().Count == 1, "TryAdd pins a new item");
        Check(!SpacePins.TryAdd(_folderPin, out msg) && msg.Length > 0, "TryAdd reports an existing pin");
        for (int i = 2; i <= 6; i++) SpacePins.Save(AddPins(i));
        Check(!SpacePins.TryAdd(_appPin, out msg) && msg.IndexOf("6") >= 0, "TryAdd refuses a 7th pin");
    }

    private static List<string> AddPins(int count)
    {
        List<string> pins = new List<string>();
        for (int i = 0; i < count; i++) pins.Add(@"C:\pins\item" + i);
        return pins;
    }

    private static void Scenario_SpaceLayout()
    {
        Console.WriteLine("BuildSpace layout");
        Rectangle bounds = new Rectangle(0, 0, 2560, 1600);
        WheelLayout l = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 6, 18, 0);
        Check(l.IsSpace && l.RingCount == 2 && l.Items.Count == 24, "6 pins + 18 windows yields 24 items over 2 rings (got " + l.Items.Count + ")");
        bool ringsOk = true;
        bool inBounds = true;
        bool hitOk = true;
        double rmax = Math.Min(2560, 1600) * 0.44;
        float r0 = WheelLayout.GetSpaceRadius(0, 1.5f, l.IconPx);
        float r1 = WheelLayout.GetSpaceRadius(1, 1.5f, l.IconPx);
        int pinItems = 0, windowItems = 0;
        for (int i = 0; i < l.Items.Count; i++)
        {
            PlacedItem it = l.Items[i];
            if (it.Ring == 0) { pinItems++; if (it.ItemIndex < 0 || it.ItemIndex >= 6) ringsOk = false; }
            else { windowItems++; if (it.ItemIndex < 6 || it.ItemIndex >= 24) ringsOk = false; }
            double dist = Math.Sqrt((it.X - 1280.0) * (it.X - 1280.0) + (it.Y - 800.0) * (it.Y - 800.0));
            double expected = it.Ring == 0 ? r0 : r1;
            if (Math.Abs(dist - expected) > 1.0) ringsOk = false;
            RectangleF fp = WheelLayout.GetItemFootprint(it.X, it.Y, l.IconPx, l.DpiScale);
            if (fp.Left < 0 || fp.Right > bounds.Width || fp.Top < 58 * 1.5 || fp.Bottom > bounds.Height - 90 * 1.5) inBounds = false;
            if (l.HitTest(it.X, it.Y) != i) hitOk = false;
        }
        Check(pinItems == 6 && windowItems == 18, "ring 0 holds the 6 pins and ring 1 the 18 windows");
        Check(ringsOk, "items sit on the two space radii with expected indices");
        Check(inBounds, "all footprints avoid the edges and title/hint bars");
        Check(hitOk, "HitTest finds every space item");
        Check(l.PageCount == 1 && l.PageIndex == 0, "center space fits on one page");
        Check(l.HubRadius > 20f && l.HubRadius < 200f, "space hub stays reasonable (" + l.HubRadius + ")");
        float footprintW = Math.Max(WheelLayout.TileRadius(l.IconPx) * 2f, WheelLayout.LabelMaxWidth(l.IconPx, 1.5f));
        // Six slots sit 60° apart on the pin ring, so the chord between neighbours is exactly r0.
        Check(Math.Abs(r0 - footprintW) < 0.01f, "the pin ring radius equals one item footprint width (chord " + r0.ToString("0.0") + "px, footprint " + footprintW.ToString("0.0") + "px)");
        // 18 window slots sit 20° apart on the outer ring: chord = 2 * r1 * sin(10°).
        // Sizing that chord to one footprint keeps the window ring large enough for its own items
        // and well away from the compact pin ring.
        float outerChord = 2f * r1 * (float)Math.Sin(Math.PI / WheelLayout.SpaceWindowCap);
        Check(Math.Abs(outerChord - footprintW) < 0.05f, "the window ring fits 18 items without touching (chord " + outerChord.ToString("0.0") + "px)");
        Check(r1 - r0 > footprintW * 1.5f, "the window ring sits well clear of the pin ring (gap " + (r1 - r0).ToString("0") + "px)");
        bool crossRingOverlap = false;
        for (int i = 0; i < l.Items.Count; i++)
        {
            if (l.Items[i].Ring != 0) continue;
            RectangleF fa = WheelLayout.GetItemFootprint(l.Items[i].X, l.Items[i].Y, l.IconPx, l.DpiScale);
            for (int j = 0; j < l.Items.Count; j++)
            {
                if (l.Items[j].Ring != 1) continue;
                RectangleF fb = WheelLayout.GetItemFootprint(l.Items[j].X, l.Items[j].Y, l.IconPx, l.DpiScale);
                if (fa.IntersectsWith(fb)) crossRingOverlap = true;
            }
        }
        Check(!crossRingOverlap, "pin and window footprints do not intersect");
        float minPinCenterDistance = float.MaxValue;
        for (int i = 0; i < l.Items.Count; i++)
        {
            if (l.Items[i].Ring != 0) continue;
            for (int j = i + 1; j < l.Items.Count; j++)
            {
                if (l.Items[j].Ring != 0) continue;
                float dx = l.Items[i].X - l.Items[j].X;
                float dy = l.Items[i].Y - l.Items[j].Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d < minPinCenterDistance) minPinCenterDistance = d;
            }
        }
        Check(minPinCenterDistance >= footprintW - 0.5f, "six pin items just fit around the ring without touching (closest centres " + minPinCenterDistance.ToString("0.0") + "px)");
        Check(r0 < rmax * 0.40 * 0.6, "the pin ring is much closer to the centre than the old 0.40 x rmax radius (" + r0.ToString("0.0") + "px)");
        Check(r1 > rmax * 0.5 && r1 < rmax * 0.65, "the window ring is big enough for its items (" + r1.ToString("0.0") + "px)");

        WheelLayout empty = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 0, 0, 0);
        Check(empty.RingCount == 0 && empty.Items.Count == 0, "empty space has no rings or items");
        WheelLayout pinsOnly = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 6, 0, 0);
        Check(pinsOnly.RingCount == 1 && pinsOnly.Items.Count == 6, "pins only uses a single ring");
        WheelLayout winOnly = WheelLayout.BuildSpace(bounds, 1.5f, 1280f, 800f, 0, 3, 0);
        Check(winOnly.Items.Count == 3 && winOnly.HitTest(winOnly.Items[0].X, winOnly.Items[0].Y) == 0, "windows without pins still lay out");

        // Near the right edge: fewer visible window slots, so windows page; pins stay on ring 0.
        WheelLayout edge = WheelLayout.BuildSpace(bounds, 1.5f, 2400f, 800f, 6, 20, 0);
        int visibleSlots = 0;
        for (int i = 0; i < edge.Items.Count; i++) if (edge.Items[i].Ring == 1) visibleSlots++;
        Check(edge.PageIndex == 0 && edge.PageCount > 1, "edge center paginates the window ring (" + edge.PageCount + " pages)");
        Check(edge.PageCount == (20 + visibleSlots - 1) / visibleSlots, "space page count follows visible window slots");
        int edgePinCount = 0;
        bool edgePinsOk = true;
        for (int i = 0; i < edge.Items.Count; i++) if (edge.Items[i].Ring == 0) edgePinCount++;
        WheelLayout edge2 = WheelLayout.BuildSpace(bounds, 1.5f, 2400f, 800f, 6, 20, 1);
        int edgePinCount2 = 0;
        bool pinIdxSame = true;
        System.Collections.Generic.List<int> p1 = new System.Collections.Generic.List<int>();
        System.Collections.Generic.List<int> p2 = new System.Collections.Generic.List<int>();
        for (int i = 0; i < edge.Items.Count; i++) if (edge.Items[i].Ring == 0) p1.Add(edge.Items[i].ItemIndex);
        for (int i = 0; i < edge2.Items.Count; i++) if (edge2.Items[i].Ring == 0) p2.Add(edge2.Items[i].ItemIndex);
        edgePinCount = p1.Count; edgePinCount2 = p2.Count;
        if (p1.Count != p2.Count) pinIdxSame = false;
        else for (int i = 0; i < p1.Count; i++) if (p1[i] != p2[i]) pinIdxSame = false;
        Check(edge2.PageIndex == 1 && pinIdxSame && edgePinCount == edgePinCount2, "paging only changes the window ring; the pin ring stays identical");
        bool edgeWindowsOk = true;
        for (int i = 0; i < edge2.Items.Count; i++)
        {
            if (edge2.Items[i].Ring != 1) continue;
            if (edge2.Items[i].ItemIndex < 6 + visibleSlots || edge2.Items[i].ItemIndex >= 26) edgeWindowsOk = false;
        }
        Check(edgeWindowsOk, "second page shows the next slice of windows");
        WheelLayout corner = WheelLayout.BuildSpace(bounds, 1.5f, 2510f, 1510f, 6, 18, 0);
        Check(corner.PageCount > 1, "corner center offsets the space with paging (" + corner.PageCount + " pages)");
        bool cornerVisible = true;
        for (int i = 0; i < corner.Items.Count; i++)
        {
            PlacedItem it = corner.Items[i];
            RectangleF fp = WheelLayout.GetItemFootprint(it.X, it.Y, corner.IconPx, corner.DpiScale);
            if (fp.Left < 0 || fp.Right > bounds.Width || fp.Top < 58 * 1.5 || fp.Bottom > bounds.Height - 90 * 1.5) cornerVisible = false;
        }
        Check(cornerVisible, "corner space drops slots that would leave the screen");

        // First ring at a corner: instead of dropping pins whose evenly-spread slot is off-screen,
        // the fixed slots that remain visible take the first pins so a partial ring is still shown.
        WheelLayout cornerPins = WheelLayout.BuildSpace(bounds, 1.5f, 2510f, 200f, 6, 0, 0);
        int cpCount = 0;
        bool cpOrder = true;
        for (int i = 0; i < cornerPins.Items.Count; i++)
        {
            if (cornerPins.Items[i].Ring != 0) continue;
            if (cornerPins.Items[i].ItemIndex != cpCount) cpOrder = false;
            cpCount++;
        }
        Check(cpCount > 0 && cpCount < 6, "corner space shows a partial first ring (" + cpCount + " of 6 pins)");
        Check(cpOrder, "partial corner pins keep the first pin order (0..n-1)");
        WheelLayout twoAtCorner = WheelLayout.BuildSpace(bounds, 1.5f, 2510f, 130f, 2, 0, 0);
        Check(twoAtCorner.Items.Count == 1, "a corner with one visible slot still shows one of two pins (got " + twoAtCorner.Items.Count + ")");
        bool twoVisible = true;
        for (int i = 0; i < twoAtCorner.Items.Count; i++)
        {
            PlacedItem it = twoAtCorner.Items[i];
            RectangleF fp = WheelLayout.GetItemFootprint(it.X, it.Y, twoAtCorner.IconPx, twoAtCorner.DpiScale);
            if (fp.Left < 0 || fp.Right > bounds.Width || fp.Top < 58 * 1.5 || fp.Bottom > bounds.Height - 90 * 1.5) twoVisible = false;
        }
        Check(twoVisible, "corner pins stay inside the screen");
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
        Press(1280, 800);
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

    private static void Scenario_Paging()
    {
        Console.WriteLine("Wheel space paging");
        if (_c == null) return;
        List<OpenWindowInfo> saved = WheelSpaceBuilder.TestWindows;
        List<OpenWindowInfo> many = new List<OpenWindowInfo>();
        for (int i = 0; i < 20; i++)
        {
            many.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x3000 + i), Title = "测试窗口 " + (i + 1), ProcessPath = _appPin });
        }
        WheelSpaceBuilder.TestWindows = many;
        SpacePins.Save(new List<string> { _folderPin, _appPin });
        try
        {
            Check(StartSpaceAndWaitLoaded(), "space with 20 windows opens");
            Check(OnWheel(delegate
            {
                WheelLayout l = _c.TestForm.CurrentLayout;
                if (!_c.TestSpaceMode || _c.TestSpacePinCount != 2 || _c.TestSpaceWindowCount != 20) return false;
                if (l.PageCount != 2 || l.PageIndex != 0) return false;
                int pins = 0, wins = 0;
                for (int i = 0; i < l.Items.Count; i++) { if (l.Items[i].Ring == 0) pins++; else wins++; }
                return pins == 2 && wins == 18;
            }), "20 windows paginate as 18 + 2 with both pins on ring 0");

            int switchBefore = 0, launchBefore = 0;
            OnWheel(delegate { switchBefore = _c.TestSwitchCount; launchBefore = _c.TestLaunchCountValue; });
            OnWheel(delegate { _c.TestMouse(Native.WM_MOUSEWHEEL, 1280, 800, unchecked((int)((uint)(ushort)(short)(-120) << 16))); });
            bool page2 = WaitFor(delegate { return OnWheel(delegate { return _c.TestForm.CurrentLayout != null && _c.TestForm.CurrentLayout.PageIndex == 1; }); }, 1500);
            Check(page2, "mouse wheel flips the space to page 2");
            Check(OnWheel(delegate
            {
                WheelLayout l = _c.TestForm.CurrentLayout;
                int pins = 0, wins = 0, residents = 0, firstWin = -1;
                for (int i = 0; i < l.Items.Count; i++)
                {
                    if (l.Items[i].Ring == 0) pins++;
                    else if (_c.TestForm.Page.Items[l.Items[i].ItemIndex].SpaceKind == WheelItem.KindSpaceResident) residents++;
                    else { wins++; if (firstWin < 0) firstWin = l.Items[i].ItemIndex; }
                }
                // pins keep indices 0,1; the resident Settings item keeps the first outer slot on every page,
                // so page 2 (17 windows per page) starts at 2 + 1 + 17 = 20.
                return pins == 2 && wins == 3 && residents == 1 && firstWin == 20 && l.PageIndex == 1 && l.PageCount == 2;
            }), "page 2 shows the resident Settings item plus the remaining 3 windows and the same pin ring");
            OnWheel(delegate { _c.TestKey(Native.WM_KEYDOWN, Native.VK_PRIOR); _c.TestKey(Native.WM_KEYUP, Native.VK_PRIOR); });
            Check(WaitFor(delegate { return OnWheel(delegate { return _c.TestForm.CurrentLayout != null && _c.TestForm.CurrentLayout.PageIndex == 0; }); }, 1500), "PageUp returns to page 1");
            OnWheel(delegate { _c.TestKey(Native.WM_KEYDOWN, Native.VK_NEXT); _c.TestKey(Native.WM_KEYUP, Native.VK_NEXT); });
            Check(WaitFor(delegate { return OnWheel(delegate { return _c.TestForm.CurrentLayout != null && _c.TestForm.CurrentLayout.PageIndex == 1; }); }, 1500), "PageDown returns to page 2");

            Check(HoverKind(WheelItem.KindSpaceWindow), "window on page 2 can be highlighted");
            ReleaseAtHover();
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(OnWheel(delegate { return _c.TestSwitchCount == switchBefore + 1 && _c.TestSwitchedHwnd == new IntPtr(0x3011) && _c.TestLaunchCountValue == launchBefore; }), "releasing on page 2 switches to the 18th window");
            Check(OnWheel(delegate { return _c.TestLaunchCountValue == launchBefore; }), "paging itself launches nothing");
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("PAGING EXCEPTION: " + ex);
            try { OnWheel(delegate { _c.TestSetButton(false); if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); }); } catch { }
        }
        finally
        {
            WheelSpaceBuilder.TestWindows = saved;
            SpacePins.Save(new List<string> { _folderPin, _appPin });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1000);
        }
    }

    private static float FormFieldFloat(string name)
    {
        FieldInfo fi = typeof(WheelForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return (float)fi.GetValue(_c.TestForm);
    }

    private static int FormFieldInt(string name)
    {
        FieldInfo fi = typeof(WheelForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return (int)fi.GetValue(_c.TestForm);
    }

    private static void Scenario_HoverAnimation()
    {
        Console.WriteLine("Smooth hover animation");
        if (_c == null) return;
        List<OpenWindowInfo> saved = WheelSpaceBuilder.TestWindows;
        List<OpenWindowInfo> pair = new List<OpenWindowInfo>();
        pair.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x4101), Title = "动画窗口一", ProcessPath = _appPin });
        pair.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x4102), Title = "动画窗口二", ProcessPath = _appPin });
        WheelSpaceBuilder.TestWindows = pair;
        SpacePins.Save(new List<string> { _folderPin, _appPin });
        try
        {
            Check(StartSpaceAndWaitLoaded(), "space opens for the hover animation test");
            Check(OnWheel(delegate { return FormFieldFloat("_hoverProgress") == 0f && FormFieldInt("_hoverIndex") == -1; }), "hover animation starts idle");
            Check(HoverKind(WheelItem.KindSpaceFolder), "hover target is highlighted");
            float early = OnWheel(delegate { return FormFieldFloat("_hoverProgress"); });
            Check(early < 0.9f, "hover starts from a partial progress, not an instant jump (got " + early.ToString("0.00") + ")");
            bool grew = WaitFor(delegate { return OnWheel(delegate { return FormFieldFloat("_hoverProgress") > 0.97f; }); }, 900);
            Check(grew, "hover progress eases up to full over time");
            // Move to empty space: the previous item fades out smoothly instead of vanishing instantly.
            MoveTo(60, 800);
            int outIdx = OnWheel(delegate { return FormFieldInt("_hoverOutIndex"); });
            float outStart = OnWheel(delegate { return FormFieldFloat("_hoverOutProgress"); });
            bool outDropped = WaitFor(delegate { return OnWheel(delegate { float q = FormFieldFloat("_hoverOutProgress"); return q > 0f && q < 0.999f; }); }, 400);
            Check(outIdx >= 0 && outStart > 0.05f && outDropped, "old hover item fades out gradually (idx " + outIdx + ", start " + outStart.ToString("0.00") + ")");
            bool faded = WaitFor(delegate { return OnWheel(delegate { return FormFieldInt("_hoverOutIndex") == -1 && FormFieldFloat("_hoverOutProgress") == 0f; }); }, 900);
            Check(faded, "fade-out completes and clears the old hover state");
            OnWheel(delegate { _c.TestSetButton(false); _c.TestMouse(Native.WM_LBUTTONUP, 60, 800, 0); _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("HOVER EXCEPTION: " + ex);
            try { OnWheel(delegate { _c.TestSetButton(false); if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); }); } catch { }
        }
        finally
        {
            WheelSpaceBuilder.TestWindows = saved;
            SpacePins.Save(new List<string> { _folderPin, _appPin });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1000);
        }
    }

    private static bool HoverDirectoryItem()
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
                WheelItem wi = p.Items[idx];
                if (wi.Entry == null || !wi.Entry.IsDirectory) continue;
                _hoverX = (int)Math.Round(it.X);
                _hoverY = (int)Math.Round(it.Y);
                _c.TestSetCursor(_hoverX, _hoverY);
                _c.TestMouse(Native.WM_MOUSEMOVE, _hoverX, _hoverY, 0);
                return _c.TestHover == i;
            }
            return false;
        });
    }

    private static void Scenario_HubReleaseOpensFolder()
    {
        Console.WriteLine("Releasing on the hub of an expanded folder opens it");
        if (_c == null) return;
        List<OpenWindowInfo> saved = WheelSpaceBuilder.TestWindows;
        List<OpenWindowInfo> pair = new List<OpenWindowInfo>();
        pair.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x5101), Title = "窗口甲", ProcessPath = _appPin });
        pair.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x5102), Title = "窗口乙", ProcessPath = _appPin });
        WheelSpaceBuilder.TestWindows = pair;
        SpacePins.Save(new List<string> { _folderPin, _appPin });
        try
        {
            // 1. Wheel space: hovering the pinned folder expands it; releasing without moving opens it.
            _c.TestBlank = true;
            int launches = 0;
            OnWheel(delegate { launches = _c.TestLaunchCountValue; });
            Check(StartSpaceAndWaitLoaded(), "space opens for the hub-release test");
            Check(HoverKind(WheelItem.KindSpaceFolder), "hover pinned folder in space");
            bool expanded = WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestDepth == 1 && string.Equals(_c.TestCurrentFolderPath, _folderPin, StringComparison.OrdinalIgnoreCase) && _c.TestForm.State == OverlayState.Ready; }); }, 5000);
            Check(expanded, "pinned folder expands into its own wheel");
            ReleaseAtHover();
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(OnWheel(delegate { return _c.TestLaunchCountValue == launches + 1 && string.Equals(_c.TestLaunchedPath, _folderPin, StringComparison.OrdinalIgnoreCase); }), "releasing on the hub opens the expanded folder (" + _c.TestLaunchedPath + ")");

            // 2. Folder wheel: dwelling on a subfolder expands it; releasing there opens the subfolder.
            OnWheel(delegate
            {
                _c.TestBlank = false;
                _c.TestFolderPath = _subParent;
                _c.TestSourcePath = null;
                _c.TestCenterX = 1280;
                _c.TestCenterY = 800;
            });
            launches = OnWheel(delegate { return _c.TestLaunchCountValue; });
            Press(1280, 800);
            Check(WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestForm.State == OverlayState.Ready && _c.TestForm.Page != null && _c.TestForm.CurrentLayout != null; }); }, 3000), "folder wheel opens on the test folder");
            Check(HoverDirectoryItem(), "hover subfolder in folder wheel");
            bool expanded2 = WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestDepth == 1 && string.Equals(_c.TestCurrentFolderPath, _subFolder, StringComparison.OrdinalIgnoreCase) && _c.TestForm.State == OverlayState.Ready; }); }, 5000);
            Check(expanded2, "subfolder expands into its own wheel");
            ReleaseAtHover();
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(OnWheel(delegate { return _c.TestLaunchCountValue == launches + 1 && string.Equals(_c.TestLaunchedPath, _subFolder, StringComparison.OrdinalIgnoreCase); }), "releasing on the hub opens the expanded subfolder");

            // 3. Releasing away from the hub in the expanded level still cancels.
            OnWheel(delegate { _c.TestSetCursor(1280, 800); });
            launches = OnWheel(delegate { return _c.TestLaunchCountValue; });
            Press(1280, 800);
            WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestForm.State == OverlayState.Ready && _c.TestForm.Page != null && _c.TestForm.CurrentLayout != null; }); }, 3000);
            Check(HoverDirectoryItem(), "hover subfolder again");
            bool expanded3 = WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestDepth == 1 && string.Equals(_c.TestCurrentFolderPath, _subFolder, StringComparison.OrdinalIgnoreCase) && _c.TestForm.State == OverlayState.Ready; }); }, 5000);
            Check(expanded3, "subfolder expands again");
            MoveTo(60, 800);
            OnWheel(delegate { _c.TestSetButton(false); _c.TestMouse(Native.WM_LBUTTONUP, 60, 800, 0); });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(OnWheel(delegate { return _c.TestLaunchCountValue == launches && _c.TestActive == false; }), "releasing far away from the hub in the expanded level still cancels");
            _c.TestBlank = true;
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("HUB RELEASE EXCEPTION: " + ex);
            try { OnWheel(delegate { _c.TestSetButton(false); if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); }); } catch { }
        }
        finally
        {
            WheelSpaceBuilder.TestWindows = saved;
            SpacePins.Save(new List<string> { _folderPin, _appPin });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1000);
        }
    }

    private static string FindBrowserExe()
    {
        string[] candidates = new string[]
        {
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"
        };
        for (int i = 0; i < candidates.Length; i++) if (File.Exists(candidates[i])) return candidates[i];
        return null;
    }

    private static void Scenario_CloseButtonAndTabs()
    {
        Console.WriteLine("Close badge and browser tabs");
        if (_c == null) return;
        List<OpenWindowInfo> saved = WheelSpaceBuilder.TestWindows;
        try
        {
            // ---- 1. Close badge on a window icon ----
            List<OpenWindowInfo> pair = new List<OpenWindowInfo>();
            pair.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x7101), Title = "关闭测试一", ProcessPath = _appPin });
            pair.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x7102), Title = "关闭测试二", ProcessPath = _appPin });
            WheelSpaceBuilder.TestWindows = pair;
            BrowserTabs.TestTabs = null;
            _c.TestBlank = true;
            SpacePins.Save(new List<string> { _folderPin, _appPin });
            int launchesBefore = 0, switchesBefore = 0, closesBefore = 0;
            OnWheel(delegate { launchesBefore = _c.TestLaunchCountValue; switchesBefore = _c.TestSwitchCount; closesBefore = _c.TestCloseCount; });
            Check(StartSpaceAndWaitLoaded(), "space opens for close badge test");
            Check(HoverKind(WheelItem.KindSpaceWindow), "hover a window icon in the second ring");
            int closeX = 0, closeY = 0, hoverWin = 0;
            bool badgeOk = OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                WheelLayout l = f.CurrentLayout;
                hoverWin = _c.TestHover;
                if (hoverWin < 0 || l == null) return false;
                PlacedItem it = l.Items[hoverWin];
                RectangleF br = WheelLayout.GetCloseBadgeRect(it.X, it.Y, l.IconPx, l.DpiScale);
                closeX = (int)Math.Round(br.X + br.Width * 0.5f);
                closeY = (int)Math.Round(br.Y + br.Height * 0.5f);
                _c.TestSetCursor(closeX, closeY);
                _c.TestMouse(Native.WM_MOUSEMOVE, closeX, closeY, 0);
                return _c.TestHover == hoverWin && f.IsCloseButtonAt(closeX, closeY);
            });
            Check(badgeOk, "moving onto the close badge keeps the window hovered and arms the close button");
            OnWheel(delegate
            {
                _c.TestSetButton(false);
                _c.TestMouse(Native.WM_LBUTTONUP, closeX, closeY, 0);
            });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(OnWheel(delegate { return _c.TestCloseCount == closesBefore + 1 && _c.TestClosedHwnd == new IntPtr(0x7101) && _c.TestSwitchCount == switchesBefore && _c.TestLaunchCountValue == launchesBefore; }), "releasing on the close badge closes that window");

            // ---- 2. Browser tabs expansion ----
            string browserExe = FindBrowserExe();
            if (browserExe == null) { Console.WriteLine("  SKIP browser exe not found"); return; }
            List<OpenWindowInfo> browser = new List<OpenWindowInfo>();
            browser.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x7201), Title = "浏览器测试窗口", ProcessPath = browserExe });
            WheelSpaceBuilder.TestWindows = browser;
            BrowserTabs.TestTabs = new List<BrowserTabInfo>();
            string[] titles = new string[] { "第一个标签", "第二个标签", "第三个标签" };
            for (int i = 0; i < titles.Length; i++) { BrowserTabInfo t = new BrowserTabInfo(); t.Index = i; t.Title = titles[i]; BrowserTabs.TestTabs.Add(t); }
            BrowserTabs.LastSelectedHwnd = IntPtr.Zero; BrowserTabs.LastSelectedTab = -1; BrowserTabs.TestSelectCount = 0;
            // Browser tabs are a plugin now: register a test plugin that exposes BrowserTabs.GetTabs
            // as expansion items and selects the tab on Activate.
            TestWheelExpansion.TargetProcessName = Path.GetFileName(browserExe);
            TestWheelExpansion.TabMode = true;
            TestWheelExpansion.ExpandCount = 0;
            TestWheelExpansion.ActivateCount = 0;
            TestWheelExpansion.ReturnEmpty = false;
            WheelExpansionRegistry.TestExpansions.Clear();
            WheelExpansionRegistry.TestExpansions.Add(new TestWheelExpansion());
            WheelExpansionRegistry.TestExpansions.Add(new TestResidentExpansion());
            WheelExpansionRegistry.Reload();
            SpacePins.Save(new List<string> { _folderPin });
            int launches2 = 0, switches2 = 0;
            OnWheel(delegate { launches2 = _c.TestLaunchCountValue; switches2 = _c.TestSwitchCount; });
            Check(StartSpaceAndWaitLoaded(), "space opens with the browser window in ring 2");
            Check(HoverKind(WheelItem.KindSpaceWindow), "hover the browser window icon");
            bool tabsExpanded = WaitFor(delegate
            {
                return OnWheel(delegate
                {
                    WheelForm f = _c.TestForm;
                    return _c.TestActive && _c.TestExpansionMode && _c.TestDepth == 1 && f.State == OverlayState.Ready
                        && f.Page != null && f.Page.Items.Count == 3 && f.CurrentLayout != null && f.CurrentLayout.Items.Count == 3;
                });
            }, 6000);
            Check(tabsExpanded, "browser window expands into its tab ring after 0.5s");
            bool namesOk = OnWheel(delegate
            {
                LoadedPage pg = _c.TestForm.Page;
                if (pg == null || pg.Items.Count != 3) return false;
                return pg.Items[0].Name == "第一个标签" && pg.Items[1].Name == "第二个标签" && pg.Items[2].Name == "第三个标签";
            });
            Check(namesOk, "tab ring shows the browser's tab titles");
            bool hoverTab = OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                WheelLayout l = f.CurrentLayout;
                LoadedPage pg = f.Page;
                if (l == null || pg == null) return false;
                for (int i = 0; i < l.Items.Count; i++)
                {
                    int idx = l.Items[i].ItemIndex;
                    if (idx < 0 || idx >= pg.Items.Count) continue;
                    if (pg.Items[idx].Name != "第二个标签") continue;
                    _hoverX = (int)Math.Round(l.Items[i].X);
                    _hoverY = (int)Math.Round(l.Items[i].Y);
                    _c.TestSetCursor(_hoverX, _hoverY);
                    _c.TestMouse(Native.WM_MOUSEMOVE, _hoverX, _hoverY, 0);
                    return _c.TestHover == i;
                }
                return false;
            });
            Check(hoverTab, "can hover the second tab");
            ReleaseAtHover();
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(BrowserTabs.TestSelectCount == 1 && BrowserTabs.LastSelectedHwnd == new IntPtr(0x7201) && BrowserTabs.LastSelectedTab == 1, "releasing on a tab selects that tab of the browser window");
            Check(OnWheel(delegate { return _c.TestLaunchCountValue == launches2 && _c.TestSwitchCount == switches2 && !_c.TestExpansionMode; }), "selecting a tab does not launch or switch windows");

            // ---- 3. Blank dwell from the tab ring returns to the wheel space ----
            Check(StartSpaceAndWaitLoaded(), "space opens again for tab pop test");
            Check(HoverKind(WheelItem.KindSpaceWindow), "hover browser window again");
            bool expandedAgain = WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestExpansionMode && _c.TestForm.State == OverlayState.Ready && _c.TestForm.Page != null; }); }, 6000);
            Check(expandedAgain, "tabs expand again");
            MoveTo(60, 800);
            WaitFor(delegate { return OnWheel(delegate { return _c.TestHover < 0; }); }, 500);
            bool popped = WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestDepth == 0 && _c.TestSpaceMode && !_c.TestExpansionMode; }); }, 4500);
            Check(popped, "1s blank dwell returns from the tab ring to the wheel space");
            OnWheel(delegate { _c.TestSetButton(false); _c.TestMouse(Native.WM_LBUTTONUP, 60, 800, 0); });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("CLOSE/TABS EXCEPTION: " + ex);
            try { OnWheel(delegate { _c.TestSetButton(false); if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); }); } catch { }
        }
        finally
        {
            WheelSpaceBuilder.TestWindows = saved;
            BrowserTabs.TestTabs = null;
            BrowserTabs.LastSelectedHwnd = IntPtr.Zero;
            BrowserTabs.LastSelectedTab = -1;
            TestWheelExpansion.TabMode = false;
            TestWheelExpansion.TargetProcessName = null;
            WheelExpansionRegistry.TestExpansions.Clear();
            WheelExpansionRegistry.TestExpansions.Add(new TestResidentExpansion());
            WheelExpansionRegistry.Reload();
            SpacePins.Save(new List<string> { _folderPin, _appPin });
            _c.TestBlank = true;
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1000);
        }
    }

    /// <summary>Test double for a wheel expansion plugin: expands windows of one process.</summary>
    private sealed class TestWheelExpansion : WheelExpansion
    {
        public static string TargetProcessName;
        public static int ExpandCount;
        public static int ActivateCount;
        public static string LastActivatedData;
        public static bool ReturnEmpty;
        public static bool TabMode;
        public override string Id { get { return "test-expansion"; } }
        public override string DisplayName { get { return "测试拓展"; } }
        public override int Priority { get { return 5; } }
        public override bool Matches(WheelExpansionContext context)
        {
            return context != null && string.Equals(context.ProcessName, TargetProcessName, StringComparison.OrdinalIgnoreCase);
        }
        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            ExpandCount++;
            List<WheelExpansionItem> list = new List<WheelExpansionItem>();
            if (ReturnEmpty) return list;
            if (TabMode)
            {
                List<BrowserTabInfo> tabs = BrowserTabs.GetTabs(context.WindowHandle);
                for (int t = 0; t < tabs.Count; t++)
                {
                    WheelExpansionItem tab = new WheelExpansionItem();
                    tab.Title = tabs[t].Title;
                    tab.Data = tabs[t].Index;
                    list.Add(tab);
                }
                return list;
            }
            for (int i = 0; i < 3; i++)
            {
                WheelExpansionItem item = new WheelExpansionItem();
                item.Title = "拓展项" + i;
                item.Data = "payload-" + i;
                if (i == 1) item.IconPath = @"C:\Windows\System32\shell32.dll";
                list.Add(item);
            }
            return list;
        }
        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            ActivateCount++;
            LastActivatedData = item == null ? null : item.Data as string;
            if (TabMode && item != null && item.Data is int)
            {
                BrowserTabs.SelectTab(context.WindowHandle, (int)item.Data);
            }
        }
    }

    private static void Scenario_WindowExpansion()
    {
        Console.WriteLine("Window expansion plugins");
        if (_c == null) return;
        List<OpenWindowInfo> saved = WheelSpaceBuilder.TestWindows;
        try
        {
            TestWheelExpansion.TargetProcessName = Path.GetFileName(_appPin);
            TestWheelExpansion.ExpandCount = 0;
            TestWheelExpansion.ActivateCount = 0;
            TestWheelExpansion.LastActivatedData = null;
            TestWheelExpansion.ReturnEmpty = false;
            WheelExpansionRegistry.TestExpansions.Clear();
            WheelExpansionRegistry.TestExpansions.Add(new TestWheelExpansion());
            WheelExpansionRegistry.TestExpansions.Add(new TestResidentExpansion());
            WheelExpansionRegistry.Reload();
            _c.TestBlank = true;

            WheelExpansionContext ctx = new WheelExpansionContext();
            ctx.WindowHandle = new IntPtr(0x7301);
            ctx.ProcessPath = @"C:\Apps\notepad.exe";
            ctx.ProcessName = "notepad.exe";
            ctx.WindowTitle = "记事本";
            WheelExpansionTarget target = WheelExpansionRegistry.Resolve(ctx);
            Check(target != null && target.Expansion is TestWheelExpansion, "registry resolves a plugin expansion by process name");
            ctx.ProcessPath = @"C:\Apps\other.exe";
            ctx.ProcessName = "other.exe";
            Check(WheelExpansionRegistry.Resolve(ctx) == null, "a window no expansion matches stays a plain window slot");
            Check(WheelExpansionRegistry.Find("test-expansion") != null, "registry Find returns the plugin entry by id");
            Check(WheelExpansionRegistry.Find("TEST-EXPANSION") != null, "registry Find ignores case");
            Check(WheelExpansionRegistry.Find("browser-tabs") == null, "no built-in browser-tabs expansion: browser tabs come from plugins");

            List<OpenWindowInfo> windows = new List<OpenWindowInfo>();
            windows.Add(new OpenWindowInfo { Hwnd = new IntPtr(0x7301), Title = "记事本测试窗口", ProcessPath = _appPin });
            WheelSpaceBuilder.TestWindows = windows;
            BrowserTabs.TestTabs = null;
            SpacePins.Save(new List<string> { _folderPin });
            int launches = 0, switches = 0;
            OnWheel(delegate { launches = _c.TestLaunchCountValue; switches = _c.TestSwitchCount; });
            Check(StartSpaceAndWaitLoaded(), "space opens for the plugin expansion test");
            Check(HoverKind(WheelItem.KindSpaceWindow), "hover a window whose process has a plugin expansion");
            bool expanded = WaitFor(delegate
            {
                return OnWheel(delegate
                {
                    WheelForm f = _c.TestForm;
                    return _c.TestActive && _c.TestExpansionMode && _c.TestDepth == 1 && f.State == OverlayState.Ready
                        && f.Page != null && f.Page.Items.Count == 3 && f.CurrentLayout != null && f.CurrentLayout.Items.Count == 3;
                });
            }, 6000);
            Check(expanded, "plugin expansion fills the second layer after 0.5s");
            Check(TestWheelExpansion.ExpandCount == 1, "plugin Expand is called once");
            bool namesOk = OnWheel(delegate
            {
                LoadedPage pg = _c.TestForm.Page;
                return pg != null && pg.Items.Count == 3 && pg.Items[0].Name == "拓展项0" && pg.Items[1].Name == "拓展项1" && pg.Items[2].Name == "拓展项2";
            });
            Check(namesOk, "expanded level shows the item titles returned by the plugin");
            Check(OnWheel(delegate
            {
                LoadedPage pg = _c.TestForm.Page;
                return pg != null && pg.Items[1].Entry != null && pg.Items[1].Entry.IconPath == @"C:\Windows\System32\shell32.dll"
                    && string.IsNullOrEmpty(pg.Items[0].Entry.IconPath);
            }), "an expansion item's IconPath is forwarded to the icon extractor");
            bool hoverSecond = OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                WheelLayout l = f.CurrentLayout;
                LoadedPage pg = f.Page;
                if (l == null || pg == null) return false;
                for (int i = 0; i < l.Items.Count; i++)
                {
                    int idx = l.Items[i].ItemIndex;
                    if (idx < 0 || idx >= pg.Items.Count) continue;
                    if (pg.Items[idx].Name != "拓展项1") continue;
                    _hoverX = (int)Math.Round(l.Items[i].X);
                    _hoverY = (int)Math.Round(l.Items[i].Y);
                    _c.TestSetCursor(_hoverX, _hoverY);
                    _c.TestMouse(Native.WM_MOUSEMOVE, _hoverX, _hoverY, 0);
                    return _c.TestHover == i;
                }
                return false;
            });
            Check(hoverSecond, "can hover an item of the expanded level");
            ReleaseAtHover();
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(TestWheelExpansion.ActivateCount == 1 && TestWheelExpansion.LastActivatedData == "payload-1", "releasing an expansion item hands its payload back to the plugin");
            Check(OnWheel(delegate { return _c.TestLaunchCountValue == launches && _c.TestSwitchCount == switches && !_c.TestExpansionMode; }), "activating an expansion item does not launch or switch windows");

            // An expansion that returns nothing falls back to the wheel space and is not retried for the same window.
            TestWheelExpansion.ReturnEmpty = true;
            Check(StartSpaceAndWaitLoaded(), "space opens again for the empty expansion test");
            Check(HoverKind(WheelItem.KindSpaceWindow), "hover the window with an empty expansion");
            bool triedEmpty = WaitFor(delegate
            {
                return OnWheel(delegate
                {
                    return TestWheelExpansion.ExpandCount == 2 && _c.TestActive && _c.TestSpaceMode && !_c.TestExpansionMode && _c.TestDepth == 0;
                });
            }, 6000);
            Check(triedEmpty, "an empty expansion returns to the wheel space instead of showing an empty ring");
            Thread.Sleep(1200);
            Check(TestWheelExpansion.ExpandCount == 2, "a window whose expansion was empty is not expanded again in the same session");
            OnWheel(delegate
            {
                _c.TestSetButton(false);
                _c.TestMouse(Native.WM_LBUTTONUP, _hoverX, _hoverY, 0);
            });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("EXPANSION EXCEPTION: " + ex);
            try { OnWheel(delegate { _c.TestSetButton(false); if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); }); } catch { }
        }
        finally
        {
            TestWheelExpansion.ReturnEmpty = false;
            WheelExpansionRegistry.TestExpansions.Clear();
            WheelExpansionRegistry.TestExpansions.Add(new TestResidentExpansion());
            WheelExpansionRegistry.Reload();
            WheelSpaceBuilder.TestWindows = saved;
            SpacePins.Save(new List<string> { _folderPin, _appPin });
            _c.TestBlank = true;
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1000);
        }
    }

    private static void Scenario_Controller()
    {
        Console.WriteLine("Wheel space controller");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        WheelForm.SuppressWindow = true;
        SpacePins.Save(new List<string> { _folderPin, _appPin });
        _c = new WheelController(delegate(string m) { Console.WriteLine("  [onError] " + m); }, true);
        string error;
        if (!_c.Start(out error)) { Check(false, "controller start: " + error); return; }
        _c.TestBlank = true;

        Check(StartSpaceAndWaitLoaded(), "blank long press opens the wheel space");
        Check(OnWheel(delegate { return _c.TestSpaceMode && _c.TestSpacePinCount == 2 && _c.TestSpaceWindowCount == 2 && _c.TestSpaceResidentCount == 1 && _c.TestForm.CurrentLayout.Items.Count == 5 && _c.TestForm.CurrentLayout.RingCount == 2; }), "space reports 2 pins + 1 resident Settings item + 2 windows on 2 rings");
        Check(OnWheel(delegate { WheelLayout l = _c.TestForm.CurrentLayout; return Math.Abs(l.CenterX - 1280f) < 1f && Math.Abs(l.CenterY - 800f) < 1f; }), "space is centred on the mouse press point, not the screen centre");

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
                return _c.TestActive && _c.TestDepth == 0 && _c.TestSpaceMode && f.CurrentLayout != null && f.CurrentLayout.Items.Count == 5;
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
        OnWheel(delegate { _c.TestSetButton(false); _c.TestMouse(Native.WM_LBUTTONUP, 1280, 800, 0); _c.TestSetCursor(1280, 800); });
        WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        Check(OnWheel(delegate { return _c.TestLaunchCountValue == launchesBefore + 1 && _c.TestSwitchCount == switchesBefore + 1 && _c.TestLaunchedPath == _appPin; }), "releasing in place cancels without launching");

        // empty space
        List<OpenWindowInfo> savedWindows = WheelSpaceBuilder.TestWindows;
        WheelSpaceBuilder.TestWindows = new List<OpenWindowInfo>();
        SpacePins.Save(new List<string>());
        try
        {
            Press(1280, 800);
            WaitFor(IsActive, 2500);
            bool emptyOk = WaitFor(delegate
            {
                return OnWheel(delegate
                {
                    WheelLayout l = _c.TestForm.CurrentLayout;
                    return _c.TestActive && _c.TestSpaceMode && _c.TestForm.State == OverlayState.Ready && l != null
                        && _c.TestSpacePinCount == 0 && _c.TestSpaceWindowCount == 0 && _c.TestSpaceResidentCount == 1
                        && l.Items.Count == 1 && _c.TestForm.Page != null && _c.TestForm.Page.Items[0].SpaceKind == WheelItem.KindSpaceResident;
                });
            }, 4000);
            Check(emptyOk, "space without pins or windows still shows the resident Settings plug-in");
            OnWheel(delegate { _c.TestSetButton(false); _c.TestMouse(Native.WM_LBUTTONUP, 1280, 800, 0); });
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
        }
        finally
        {
            WheelSpaceBuilder.TestWindows = savedWindows;
            SpacePins.Save(new List<string> { _folderPin, _appPin });
        }
    }

    /// <summary>Hover a communication app slot and wait until the form reports it as the active hover.</summary>
    private static bool HoverCommunication(string id)
    {
        return WaitFor(delegate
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
                    WheelItem item = p.Items[idx];
                    if (item.SpaceKind != WheelItem.KindSpaceComm || item.CommAppId != id) continue;
                    _hoverX = (int)Math.Round(it.X);
                    _hoverY = (int)Math.Round(it.Y);
                    _c.TestSetCursor(_hoverX, _hoverY);
                    _c.TestMouse(Native.WM_MOUSEMOVE, _hoverX, _hoverY, 0);
                    return _c.TestHover == i;
                }
                return false;
            });
        }, 2500);
    }

    private static void Scenario_CommunicationApps()
    {
        Console.WriteLine("Communication apps on the wheel space");
        int n;
        Check(CommunicationApps.TryParseUnreadText("微信（3条未读）", out n) && n == 3, "parses 'N条未读'");
        Check(CommunicationApps.TryParseUnreadText("未读消息 12", out n) && n == 12, "parses '未读消息 N'");
        Check(CommunicationApps.TryParseUnreadText("新消息5条", out n) && n == 5, "parses '新消息N条'");
        Check(CommunicationApps.TryParseUnreadText("暂无未读", out n) && n == 0, "parses an explicit zero");
        Check(!CommunicationApps.TryParseUnreadText("微信", out n), "a bare app name is unknown, not zero");
        Check(!CommunicationApps.TryParseUnreadText("新消息", out n), "text without a number is unknown");
        string[] wechatNames = new string[] { "Weixin", "WeChat" };
        Check(CommunicationApps.TestTryParseTitleUnread("微信(3)", "微信", wechatNames, out n) && n == 3,
            "a title starting with the app name reports its bracketed unread count");
        Check(CommunicationApps.TestTryParseTitleUnread("WeChat (12)", "微信", wechatNames, out n) && n == 12,
            "an English process-name title also reports its bracketed count");
        Check(CommunicationApps.TestTryParseTitleUnread("微信（暂无未读）", "微信", wechatNames, out n) && n == 0,
            "an explicit zero in the title stays known zero");
        Check(!CommunicationApps.TestTryParseTitleUnread("张三(5)", "微信", wechatNames, out n),
            "a chat title with a bracketed number is not mistaken for the app's unread count");

        List<CommAppInfo> savedApps = CommunicationApps.TestApps;
        List<OpenWindowInfo> savedWindows = WheelSpaceBuilder.TestWindows;
        List<string> savedPins = SpacePins.Load();
        IntPtr qqHwnd = new IntPtr(0x7777);
        IntPtr wxHwnd = new IntPtr(0x6666);
        IntPtr ddHwnd = new IntPtr(0x5555);
        IntPtr normalHwnd = new IntPtr(0x4444);
        IntPtr wxChildHwnd = new IntPtr(0x3333);
        IntPtr wxSiblingHwnd = new IntPtr(0x3334);
        string ordinaryPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        List<CommAppInfo> apps = new List<CommAppInfo>();
        apps.Add(new CommAppInfo { Id = "qq", DisplayName = "QQ", ExePath = _appPin, ProcessId = 7001, Hwnd = qqHwnd, Visible = false, UnreadKnown = true, UnreadCount = 5 });
        apps.Add(new CommAppInfo { Id = "wechat", DisplayName = "微信", ExePath = _appPin, ProcessId = 7002, Hwnd = wxHwnd, Visible = true, Minimized = true, UnreadKnown = false });
        apps.Add(new CommAppInfo { Id = "dingtalk", DisplayName = "钉钉", ExePath = _appPin, ProcessId = 7003, Hwnd = ddHwnd, Visible = true, UnreadKnown = true, UnreadCount = 0 });
        CommunicationApps.TestApps = apps;
        WheelSpaceBuilder.TestWindows = new List<OpenWindowInfo>();
        WheelSpaceBuilder.TestWindows.Add(new OpenWindowInfo { Hwnd = wxHwnd, Title = "微信", ProcessPath = _appPin });
        // A minimized WeChat is also visible to the ordinary window scan, and Qt may expose
        // several top-level windows of the same process. None of them may become a second icon.
        WheelSpaceBuilder.TestWindows.Add(new OpenWindowInfo { Hwnd = wxChildHwnd, Title = "微信 - 另一个窗口", ProcessPath = _appPin, ProcessId = 7999 });
        WheelSpaceBuilder.TestWindows.Add(new OpenWindowInfo { Hwnd = wxSiblingHwnd, Title = "微信 - 同一进程", ProcessPath = ordinaryPath, ProcessId = 7002 });
        WheelSpaceBuilder.TestWindows.Add(new OpenWindowInfo { Hwnd = normalHwnd, Title = "普通测试窗口", ProcessPath = ordinaryPath });
        SpacePins.Save(new List<string>());
        try
        {
            int pins, windows, residents;
            LoadedPage page = WheelSpaceBuilder.Build(null, out pins, out windows, out residents);
            try
            {
                Check(pins == 0 && residents == 1 && windows == 4, "three communication apps plus one ordinary window count in the window ring (pins " + pins + ", residents " + residents + ", windows " + windows + ")");
                int first = residents;
                string listed = "";
                for (int i = 0; i < page.Items.Count; i++) listed += page.Items[i].Entry.Name + "/" + page.Items[i].SpaceKind + "/0x" + page.Items[i].WindowHandle.ToInt64().ToString("X") + " ";
                Check(page.Items.Count == 5, "page holds the resident, three apps and the ordinary window (got " + listed + ")");
                Check(page.Items[first].SpaceKind == WheelItem.KindSpaceComm && page.Items[first].CommAppId == "qq"
                    && page.Items[first].CommUnreadKnown && page.Items[first].CommUnreadCount == 5
                    && page.Items[first].WindowHandle == qqHwnd, "tray-hidden QQ is kept with its known unread count and handle");
                Check(page.Items[first + 1].SpaceKind == WheelItem.KindSpaceComm && page.Items[first + 1].CommAppId == "wechat"
                    && !page.Items[first + 1].CommUnreadKnown && page.Items[first + 1].WindowHandle == wxHwnd, "hidden WeChat with no exposed count stays unknown");
                Check(page.Items[first + 2].SpaceKind == WheelItem.KindSpaceComm && page.Items[first + 2].CommAppId == "dingtalk"
                    && page.Items[first + 2].CommUnreadKnown && page.Items[first + 2].CommUnreadCount == 0, "known zero unread is preserved");
                Check(first + 3 < page.Items.Count && page.Items[first + 3].SpaceKind == WheelItem.KindSpaceWindow && page.Items[first + 3].WindowHandle == normalHwnd, "ordinary windows follow the communication apps");
                bool duplicate = false;
                for (int i = 0; i < page.Items.Count; i++)
                    if (page.Items[i].SpaceKind == WheelItem.KindSpaceWindow && page.Items[i].WindowHandle == wxHwnd) duplicate = true;
                Check(!duplicate, "the WeChat main window is not listed twice");
                bool otherWechatWindow = false;
                for (int i = 0; i < page.Items.Count; i++)
                {
                    if (page.Items[i].SpaceKind != WheelItem.KindSpaceWindow) continue;
                    if (page.Items[i].WindowHandle == wxChildHwnd || page.Items[i].WindowHandle == wxSiblingHwnd) otherWechatWindow = true;
                }
                Check(!otherWechatWindow, "other WeChat windows from the same executable or process do not become ordinary window items");
                Check(page.Items[first + 1].WindowHandle == wxHwnd,
                    "the minimized WeChat keeps its own main-window handle and is not replaced by a child window");
            }
            finally { page.Dispose(); }

            if (_c == null) { Check(false, "controller not available for communication gesture tests"); return; }
            Check(StartSpaceAndWaitLoaded(), "space opens with communication apps");
            Check(OnWheel(delegate
            {
                WheelLayout l = _c.TestForm.CurrentLayout;
                if (!_c.TestSpaceMode || _c.TestSpacePinCount != 0 || _c.TestSpaceResidentCount != 1 || _c.TestSpaceWindowCount != 4) return false;
                int comm = 0, outer = 0, normal = 0;
                for (int i = 0; i < l.Items.Count; i++)
                {
                    if (l.Items[i].Ring == 0) continue;
                    outer++;
                    WheelItem it = _c.TestForm.Page.Items[l.Items[i].ItemIndex];
                    if (it.SpaceKind == WheelItem.KindSpaceComm) comm++;
                    else if (it.SpaceKind == WheelItem.KindSpaceWindow) normal++;
                }
                return outer == 5 && comm == 3 && normal == 1;
            }), "communication apps occupy the outer ring alongside the resident");
            Check(OnWheel(delegate
            {
                int red = BadgePixels(new WheelItem(new FolderEntry(), null) { SpaceKind = WheelItem.KindSpaceComm, CommUnreadKnown = true, CommUnreadCount = 7 }, false);
                int unknown = BadgePixels(new WheelItem(new FolderEntry(), null) { SpaceKind = WheelItem.KindSpaceComm, CommUnreadKnown = false }, false)
                    + BadgePixels(new WheelItem(new FolderEntry(), null) { SpaceKind = WheelItem.KindSpaceComm, CommUnreadKnown = false }, true);
                int zero = BadgePixels(new WheelItem(new FolderEntry(), null) { SpaceKind = WheelItem.KindSpaceComm, CommUnreadKnown = true, CommUnreadCount = 0 }, false)
                    + BadgePixels(new WheelItem(new FolderEntry(), null) { SpaceKind = WheelItem.KindSpaceComm, CommUnreadKnown = true, CommUnreadCount = 0 }, true);
                return red > 30 && unknown == 0 && zero == 0;
            }), "known unread draws a red badge, while unknown and zero draw no badge");
            int switchesBefore = 0, launchesBefore = 0;
            OnWheel(delegate { switchesBefore = _c.TestSwitchCount; launchesBefore = _c.TestLaunchCountValue; });
            Check(HoverCommunication("qq"), "tray-hidden QQ can be highlighted");
            ReleaseAtHover();
            bool closed = WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(closed && OnWheel(delegate { return _c.TestSwitchCount == switchesBefore + 1 && _c.TestSwitchedHwnd == qqHwnd && _c.TestLaunchCountValue == launchesBefore; }),
                "releasing on hidden QQ switches to its real window without launching a new instance");

            CommunicationApps.TestApps = new List<CommAppInfo>();
            CommunicationApps.TestApps.Add(new CommAppInfo { Id = "wechat", DisplayName = "微信", ExePath = _appPin, Hwnd = IntPtr.Zero, UnreadKnown = false });
            WheelSpaceBuilder.TestWindows = new List<OpenWindowInfo>();
            Check(StartSpaceAndWaitLoaded(), "space opens when a communication app has no window handle");
            Check(HoverCommunication("wechat"), "communication item without a handle can be highlighted");
            OnWheel(delegate { switchesBefore = _c.TestSwitchCount; launchesBefore = _c.TestLaunchCountValue; });
            ReleaseAtHover();
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1500);
            Check(OnWheel(delegate { return _c.TestLaunchCountValue == launchesBefore + 1 && _c.TestSwitchCount == switchesBefore && string.Equals(_c.TestLaunchedPath, _appPin, StringComparison.OrdinalIgnoreCase); }),
                "a communication app with no live window falls back to launching its executable");
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("COMMUNICATION EXCEPTION: " + ex);
            try { OnWheel(delegate { _c.TestSetButton(false); if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE); }); } catch { }
        }
        finally
        {
            CommunicationApps.TestApps = savedApps;
            WheelSpaceBuilder.TestWindows = savedWindows;
            SpacePins.Save(savedPins);
            WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, 1000);
        }
    }

    private static int BadgePixels(WheelItem item, bool gray)
    {
        WheelForm f = _c.TestForm;
        WheelLayout l = f.CurrentLayout;
        if (l == null) return -1;
        MethodInfo draw = typeof(WheelForm).GetMethod("DrawCommBadge", BindingFlags.Instance | BindingFlags.NonPublic);
        using (Bitmap bmp = new Bitmap(320, 320))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Black);
            draw.Invoke(f, new object[] { g, 160f, 160f, l, item, 40f, 1f });
            int n = 0;
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    if (gray ? (c.B > c.R + 10 && c.R > 40 && c.B < 200 && c.G > c.R) : (c.R > 180 && c.G < 120 && c.B < 130)) n++;
                }
            return n;
        }
    }

    /// <summary>A resident plugin fixture: it stays on the outer ring without owning any window.</summary>
    private sealed class TestResidentExpansion : WheelResidentPlugin
    {
        public static int ExpandCount;
        public static int AdjustCount;
        public static int ActivateCount;
        public override string Id { get { return "test-resident"; } }
        public override string DisplayName { get { return "测试常驻"; } }
        public override string IconSvg
        {
            get { return "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='#0EA5E9'/><circle cx='32' cy='32' r='14' fill='#fff'/></svg>"; }
        }
        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            ExpandCount++;
            List<WheelExpansionItem> list = new List<WheelExpansionItem>();
            WheelExpansionItem item = new WheelExpansionItem();
            item.Title = "常驻测试项";
            item.Data = "resident-payload";
            item.WheelAdjustable = true;
            list.Add(item);
            return list;
        }
        public override bool Adjust(WheelExpansionContext context, WheelExpansionItem item, int steps)
        {
            AdjustCount++;
            return true;
        }
        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            ActivateCount++;
        }
    }
}
