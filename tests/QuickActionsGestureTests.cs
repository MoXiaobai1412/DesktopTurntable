using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using DesktopTurntable;

internal static class QuickActionsGestureTests
{
    private static WheelController _c;
    private static int _pass;
    private static int _fail;
    private static string _lastError;

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string root = Path.Combine(Path.GetTempPath(), "DesktopTurntable-qg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string fileA = Path.Combine(root, "sample-a.txt");
        string fileB = Path.Combine(root, "sample-b.md");
        string folder = Path.Combine(root, "folder");
        File.WriteAllText(fileA, "alpha");
        File.WriteAllText(fileB, "beta");
        Directory.CreateDirectory(folder);
        string storeDir = Path.Combine(root, "store");
        Directory.CreateDirectory(storeDir);

        string oldStore = QuickPinStore.RootOverride;
        bool oldEnabled = AppSettings.IsEnabled();
        bool oldSpace = AppSettings.IsSpaceEnabled();
        bool oldAdvanced = AppSettings.IsAdvancedSpaceEnabled();
        bool oldGame = AppSettings.IsGameModeOn();
        bool oldGrab = AppSettings.IsQuickGrabEnabled();
        int oldGrabButton = AppSettings.GetQuickGrabButton();
        int oldGrabKey = AppSettings.GetQuickGrabKey();
        int oldDelay = AppSettings.GetPressDelayMs();

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        WheelForm.SuppressWindow = true;
        try
        {
            QuickPinStore.RootOverride = storeDir;
            Check(QuickPinStore.Pin(fileA), "fixture file A pins");
            Check(QuickPinStore.Pin(fileB), "fixture file B pins");
            Check(QuickPinStore.Pin(folder), "fixture folder pins");
            // Deterministic recency: A was opened before the folder, B is still unopened.
            Thread.Sleep(20);
            QuickPinStore.RecordOpened(folder);
            Thread.Sleep(20);
            QuickPinStore.RecordOpened(fileA);
            AppSettings.SetEnabled(true);
            AppSettings.SetSpaceEnabled(true);
            AppSettings.SetAdvancedSpaceEnabled(true);
            AppSettings.SetGameModeOn(false);
            AppSettings.SetPressDelayMs(120);
            AppSettings.SetQuickGrabEnabled(true);
            AppSettings.SetQuickGrabButton(1);

            _c = new WheelController(delegate(string message) { _lastError = message; Console.WriteLine("[onError] " + message); }, true);
            string error;
            if (!_c.Start(out error))
            {
                Console.WriteLine("Controller start failed: " + error);
                return 2;
            }
            _c.TestFolderPath = root;
            _c.TestCenterX = 1280;
            _c.TestCenterY = 800;

            // The right button is both the quick-grab button and part of the advanced-space
            // activation chord. Opening with the chord must not start a grab or close the wheel.
            Check(StartAdvancedSpace(), "right+left chord opens advanced space while right is configured for quick grab");
            Check(OnWheel(delegate { return _c.TestSpaceMode; }), "wheel is in space mode");
            Check(OnWheel(delegate { return _c.TestGrabCount == 0 && _c.TestGrabbedPaths == null; }), "entering advanced space does not trigger a grab");
            IntPtr rightUp = OnWheel(delegate { return _c.TestMouse(Native.WM_RBUTTONUP, 300, 300, 0); });
            Check(rightUp == new IntPtr(1), "releasing the activation chord right button is swallowed");
            Thread.Sleep(80);
            Check(OnWheel(delegate { return _c.TestActive && _c.TestGrabCount == 0; }), "chord release keeps space open without grabbing");

            QuickSnapshot first = Snapshot();
            Check(first.Paths.Length == 3, "all three local quick pins appear on the outer ring");
            Check(first.Paths.Length == 3
                && SamePath(first.Paths[0], fileA) && SamePath(first.Paths[1], folder) && SamePath(first.Paths[2], fileB),
                "quick pins are ordered by most recent open time, with unopened items last");
            Check(first.Unopened.Length == 3 && !first.Unopened[0] && !first.Unopened[1] && first.Unopened[2],
                "only the never-opened quick pin is marked for dimming");
            Check(first.Folders.Length == 3 && !first.Folders[0] && first.Folders[1] && !first.Folders[2],
                "a pinned directory keeps its expandable folder kind");

            Check(HoverPath(fileA), "hovered file A to reveal its remove badge");
            Check(first.BadgeX[0] > 0 && first.BadgeY[0] > 0, "outer-ring quick pin exposes a top-left badge");
            int removeX = first.BadgeX[0], removeY = first.BadgeY[0];
            OnWheel(delegate
            {
                _c.TestSetCursor(removeX, removeY);
                _c.TestMouse(Native.WM_MOUSEMOVE, removeX, removeY, 0);
            });
            Check(OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return f.IsCloseButtonAt(removeX - _c.TestMonitorRect.Left, removeY - _c.TestMonitorRect.Top);
            }), "moving to the quick pin top-left badge hits remove, not open");
            int launchesBeforeRemove = OnWheel(delegate { return _c.TestLaunchCount; });
            OnWheel(delegate { _c.TestMouse(Native.WM_LBUTTONUP, removeX, removeY, 0); });
            Check(WaitForIdle(), "releasing left on the top-left badge closes the wheel");
            Check(OnWheel(delegate { return _c.TestQuickRemoveCount == 1 && SamePath(_c.TestRemovedQuickPath, fileA); }),
                "top-left badge records removing only the quick pin");
            Check(File.Exists(fileA) && !QuickPinStore.IsPinned(fileA) && QuickPinStore.Load().Count == 2,
                "removing a quick pin leaves the real file and the other pins intact");
            Check(OnWheel(delegate { return _c.TestLaunchCount == launchesBeforeRemove; }),
                "removing a quick pin neither launches nor records it as opened");
            Check(QuickPinStore.Pin(fileA), "re-pin fixture A for the drag and open checks");
            Thread.Sleep(20);
            QuickPinStore.RecordOpened(fileA);

            Check(StartAdvancedSpace(), "reopen space after removing and re-pinning file A");
            Check(HoverPath(fileA), "hovered quickly pinned real file in outer ring");
            OnWheel(delegate { _c.TestMouse(Native.WM_RBUTTONDOWN, CursorX, CursorY, 0); });
            Check(WaitForIdle(), "right-button quick grab closes the wheel");
            Check(OnWheel(delegate { return _c.TestGrabCount == 1; }), "right-button grab records exactly one action");
            Check(SamePaths(OnWheel(delegate { return _c.TestGrabbedPaths; }), fileA), "right-button grab exposes the hovered file as FileDrop");
            OnWheel(delegate { _c.TestMouse(Native.WM_RBUTTONUP, CursorX, CursorY, 0); });

            // The middle button is bound now; an extra right press must neither grab nor exit advanced space.
            AppSettings.SetQuickGrabButton(2);
            Check(StartAdvancedSpace(), "right+left chord still opens advanced space when middle button is bound");
            Check(HoverPath(fileB), "hovered second quickly pinned file");
            OnWheel(delegate { _c.TestMouse(Native.WM_RBUTTONDOWN, CursorX, CursorY, 0); });
            Check(OnWheel(delegate { return _c.TestActive && _c.TestGrabCount == 1; }), "unbound right press in advanced mode does not grab or exit");
            OnWheel(delegate { _c.TestMouse(Native.WM_RBUTTONUP, CursorX, CursorY, 0); });
            OnWheel(delegate { _c.TestMouse(Native.WM_MBUTTONDOWN, CursorX, CursorY, 0); });
            Check(WaitForIdle(), "middle-button quick grab closes the wheel");
            Check(OnWheel(delegate { return _c.TestGrabCount == 2 && SamePaths(_c.TestGrabbedPaths, fileB); }), "middle-button grab records the second file");
            OnWheel(delegate { _c.TestMouse(Native.WM_MBUTTONUP, CursorX, CursorY, 0); });

            // X buttons carry their identity in the high word of mouseData. Exercise both
            // sides so X1 and X2 cannot silently collapse into the same binding.
            AppSettings.SetQuickGrabButton(3);
            Check(StartAdvancedSpace(), "advanced space opens with side button X1 configured");
            Check(HoverPath(fileA), "hovered file for X1 quick grab");
            OnWheel(delegate { _c.TestMouse(Native.WM_XBUTTONDOWN, CursorX, CursorY, 2 << 16); });
            Check(OnWheel(delegate { return _c.TestActive && _c.TestGrabCount == 2; }), "unbound side button X2 does not grab when X1 is configured");
            OnWheel(delegate { _c.TestMouse(Native.WM_XBUTTONUP, CursorX, CursorY, 2 << 16); });
            OnWheel(delegate { _c.TestMouse(Native.WM_XBUTTONDOWN, CursorX, CursorY, 1 << 16); });
            Check(WaitForIdle(), "side button X1 quick grab closes the wheel");
            Check(OnWheel(delegate { return _c.TestGrabCount == 3 && SamePaths(_c.TestGrabbedPaths, fileA); }), "X1 grab records the hovered file");
            OnWheel(delegate { _c.TestMouse(Native.WM_XBUTTONUP, CursorX, CursorY, 1 << 16); });

            AppSettings.SetQuickGrabButton(4);
            Check(StartAdvancedSpace(), "advanced space opens with side button X2 configured");
            Check(HoverPath(fileB), "hovered file for X2 quick grab");
            OnWheel(delegate { _c.TestMouse(Native.WM_XBUTTONDOWN, CursorX, CursorY, 2 << 16); });
            Check(WaitForIdle(), "side button X2 quick grab closes the wheel");
            Check(OnWheel(delegate { return _c.TestGrabCount == 4 && SamePaths(_c.TestGrabbedPaths, fileB); }), "X2 grab records the hovered file");
            OnWheel(delegate { _c.TestMouse(Native.WM_XBUTTONUP, CursorX, CursorY, 2 << 16); });

            // A keyboard trigger must not be mistaken for a mouse chord, and lowercase/aliases
            // in shortcut normalization are covered by QuickActionsTests.
            AppSettings.SetQuickGrabKeyboard((int)Keys.F8);
            Check(StartAdvancedSpace(), "advanced space opens with keyboard grab configured");
            Check(HoverPath(folder), "hovered quickly pinned directory");
            int before = OnWheel(delegate { return _c.TestGrabCount; });
            OnWheel(delegate { _c.TestMouse(Native.WM_RBUTTONDOWN, CursorX, CursorY, 0); });
            Check(OnWheel(delegate { return _c.TestActive && _c.TestGrabCount == before; }), "directory is not draggable by quick grab");
            OnWheel(delegate { _c.TestMouse(Native.WM_RBUTTONUP, CursorX, CursorY, 0); });
            Check(HoverPath(fileA), "hovered file for keyboard quick grab");
            OnWheel(delegate { _c.TestKey(Native.WM_KEYDOWN, (int)Keys.F8); });
            Check(WaitForIdle(), "F8 quick grab closes the wheel");
            Check(OnWheel(delegate { return _c.TestGrabCount == before + 1 && SamePaths(_c.TestGrabbedPaths, fileA); }), "F8 grabs the hovered file");
            OnWheel(delegate { _c.TestKey(Native.WM_KEYUP, (int)Keys.F8); });

            // A direct launch records the open time, refreshes the ring sort and removes dimming.
            Check(StartAdvancedSpace(), "advanced space opens for direct quick-pin launch");
            Check(HoverPath(fileB), "hovered the never-opened quick pinned file");
            Check(OnWheel(delegate { return QuickPinStore.LastOpenedTicks(fileB) == 0; }), "file B starts unopened");
            int launchesBeforeOpen = OnWheel(delegate { return _c.TestLaunchCount; });
            OnWheel(delegate { _c.TestMouse(Native.WM_LBUTTONUP, CursorX, CursorY, 0); });
            Check(WaitForIdle(), "releasing left on a quick pinned file closes the wheel");
            Check(OnWheel(delegate { return _c.TestLaunchCount == launchesBeforeOpen + 1 && SamePath(_c.TestLaunchedPath, fileB); }),
                "directly launching the quick pinned file targets that file");
            Check(QuickPinStore.LastOpenedTicks(fileB) > 0, "direct launch records the file open time");

            // A chord can end in two orders while the other button is still physically held.
            // In both cases the release of the chord's right button belongs to the gesture,
            // including when left is released first and the wheel has already closed. Letting
            // that late right-up reach Explorer opens a context menu over the desktop.
            TryCleanup();
            Check(StartAdvancedSpace(), "right-first chord opens advanced space for held-release check");
            OnWheel(delegate
            {
                _c.TestSetButton(false);
                _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0);
            });
            Check(WaitForIdle(), "releasing left first closes the right-first chord wheel");
            Check(OnWheel(delegate { return _c.TestHookRightDown; }), "right button remains physically held after left release");
            Check(OnWheel(delegate { return _c.TestMouse(Native.WM_RBUTTONUP, 300, 300, 0) == new IntPtr(1); }),
                "late right release after left-first chord exit is swallowed");
            Check(OnWheel(delegate { return !_c.TestHookRightDown && !_c.TestActive; }),
                "held-release ownership is cleared after the swallowed right release");

            TryCleanup();
            OnWheel(delegate
            {
                _c.TestNonDesktopPress = true;
                _c.TestSetCursor(300, 300);
                _c.TestSetButton(true);
                _c.TestMouse(Native.WM_LBUTTONDOWN, 300, 300, 0);
                _c.TestMouse(Native.WM_RBUTTONDOWN, 300, 300, 0);
            });
            Check(WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestAdvancedMode && _c.TestSpaceMode; }); }, 3000),
                "left-first chord still opens advanced space");
            int grabsBeforeHeldRelease = OnWheel(delegate { return _c.TestGrabCount; });
            OnWheel(delegate
            {
                _c.TestSetButton(false);
                _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0);
            });
            Check(WaitForIdle(), "releasing left first closes the left-first chord wheel");
            Check(OnWheel(delegate { return _c.TestGrabCount == grabsBeforeHeldRelease; }),
                "left-first chord neither grabs nor launches while the right button is held");
            Check(OnWheel(delegate { return _c.TestMouse(Native.WM_RBUTTONUP, 300, 300, 0) == new IntPtr(1); }),
                "late right release after left-first chord exit is swallowed for left-first order");
            Check(OnWheel(delegate { return !_c.TestHookRightDown && !_c.TestActive; }),
                "left-first held-release ownership is cleared cleanly");

            // While a settings box records a binding, neither recording mouse clicks nor
            // pressing the current wheel shortcuts may arm the wheel. Otherwise recording
            // right mouse or Ctrl+B could open a menu, grab a file, or pin something.
            TryCleanup();
            int grabsBeforeRecording = OnWheel(delegate { return _c.TestGrabCount; });
            QuickBindingCaptureState.TestSetCapturing(true);
            try
            {
                OnWheel(delegate
                {
                    _c.TestNonDesktopPress = true;
                    _c.TestSetCursor(300, 300);
                    _c.TestSetButton(true);
                    _c.TestMouse(Native.WM_LBUTTONDOWN, 300, 300, 0);
                    _c.TestMouse(Native.WM_RBUTTONDOWN, 300, 300, 0);
                    _c.TestKey(Native.WM_KEYDOWN, (int)Keys.ControlKey);
                    _c.TestKey(Native.WM_KEYDOWN, (int)Keys.B);
                });
                Thread.Sleep(180);
                Check(OnWheel(delegate { return !_c.TestActive && !_c.TestHookLeftDown && !_c.TestHookRightDown; }),
                    "binding capture suppresses wheel activation and mouse gestures");
                Check(OnWheel(delegate { return _c.TestGrabCount == grabsBeforeRecording; }) && QuickPinStore.Load().Count == 3,
                    "recording right mouse or Ctrl+B does not grab or change quick pins");
            }
            finally
            {
                QuickBindingCaptureState.TestSetCapturing(false);
                OnWheel(delegate
                {
                    _c.TestSetButton(false);
                    _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0);
                    _c.TestMouse(Native.WM_RBUTTONUP, 300, 300, 0);
                    _c.TestKey(Native.WM_KEYUP, (int)Keys.B);
                    _c.TestKey(Native.WM_KEYUP, (int)Keys.ControlKey);
                });
            }

            Check(StartAdvancedSpace(), "advanced space reopens after recording an open");
            QuickSnapshot afterOpen = Snapshot();
            Check(afterOpen.Paths.Length == 3
                && SamePath(afterOpen.Paths[0], fileB) && SamePath(afterOpen.Paths[1], fileA) && SamePath(afterOpen.Paths[2], folder),
                "the directly opened file moves to the front of the outer-ring quick pins");
            Check(afterOpen.Unopened.Length == 3 && !afterOpen.Unopened[0] && !afterOpen.Unopened[1] && !afterOpen.Unopened[2],
                "opened quick pins are no longer dimmed");
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("UNEXPECTED: " + ex);
        }
        finally
        {
            try { if (_c != null) Cleanup(); } catch { }
            try { if (_c != null) _c.Dispose(); } catch { }
            AppSettings.SetPressDelayMs(oldDelay);
            AppSettings.SetQuickGrabButton(oldGrabButton);
            if (oldGrabKey > 0) AppSettings.SetQuickGrabKeyboard(oldGrabKey);
            AppSettings.SetQuickGrabEnabled(oldGrab);
            AppSettings.SetGameModeOn(oldGame);
            AppSettings.SetAdvancedSpaceEnabled(oldAdvanced);
            AppSettings.SetSpaceEnabled(oldSpace);
            AppSettings.SetEnabled(oldEnabled);
            QuickPinStore.RootOverride = oldStore;
            try { Directory.Delete(root, true); } catch { }
        }
        Console.WriteLine("QuickActionsGestureTests: " + _pass + " passed, " + _fail + " failed");
        return _fail == 0 ? 0 : 1;
    }

    private static int CursorX, CursorY;

    private sealed class QuickSnapshot
    {
        public string[] Paths = new string[0];
        public bool[] Unopened = new bool[0];
        public bool[] Folders = new bool[0];
        public int[] BadgeX = new int[0];
        public int[] BadgeY = new int[0];
    }

    private static QuickSnapshot Snapshot()
    {
        return OnWheel(delegate
        {
            WheelForm f = _c.TestForm;
            WheelLayout layout = f.CurrentLayout;
            LoadedPage page = f.Page;
            QuickSnapshot snap = new QuickSnapshot();
            if (layout == null || page == null)
                return snap;
            System.Collections.Generic.List<WheelItem> quick = new System.Collections.Generic.List<WheelItem>();
            System.Collections.Generic.List<int> badgesX = new System.Collections.Generic.List<int>();
            System.Collections.Generic.List<int> badgesY = new System.Collections.Generic.List<int>();
            foreach (WheelItem item in page.Items)
            {
                if (item == null || !item.QuickPinned) continue;
                quick.Add(item);
                int bx = 0, by = 0;
                for (int i = 0; i < layout.Items.Count; i++)
                {
                    PlacedItem placed = layout.Items[i];
                    if (placed.ItemIndex < 0 || placed.ItemIndex >= page.Items.Count) continue;
                    if (!object.ReferenceEquals(page.Items[placed.ItemIndex], item)) continue;
                    System.Drawing.RectangleF r = WheelLayout.GetCloseBadgeRect(placed.X, placed.Y, layout.IconPx, layout.DpiScale);
                    bx = (int)Math.Round(r.X + r.Width * 0.5f) + _c.TestMonitorRect.Left;
                    by = (int)Math.Round(r.Y + r.Height * 0.5f) + _c.TestMonitorRect.Top;
                    break;
                }
                badgesX.Add(bx);
                badgesY.Add(by);
            }
            snap.Paths = new string[quick.Count];
            snap.Unopened = new bool[quick.Count];
            snap.Folders = new bool[quick.Count];
            for (int i = 0; i < quick.Count; i++)
            {
                snap.Paths[i] = quick[i].FullPath;
                snap.Unopened[i] = quick[i].QuickUnopened;
                snap.Folders[i] = quick[i].SpaceKind == WheelItem.KindSpaceFolder;
            }
            snap.BadgeX = badgesX.ToArray();
            snap.BadgeY = badgesY.ToArray();
            return snap;
        });
    }

    private static bool SamePath(string actual, string expected)
    {
        if (string.IsNullOrEmpty(actual)) return false;
        return string.Equals(Path.GetFullPath(actual).TrimEnd('\\'), Path.GetFullPath(expected).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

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

    private static void Cleanup()
    {
        try
        {
            OnWheel(delegate
            {
                _c.TestSetButton(false);
                _c.TestNonDesktopPress = false;
                _c.TestMouse(Native.WM_LBUTTONUP, 300, 300, 0);
                _c.TestMouse(Native.WM_RBUTTONUP, 300, 300, 0);
                _c.TestKey(Native.WM_KEYUP, (int)Keys.F8);
                if (_c.TestActive) _c.TestKey(Native.WM_KEYDOWN, Native.VK_ESCAPE);
            });
        }
        catch { }
        WaitForIdle(1000);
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

    private static bool WaitForIdle(int timeoutMs = 2000) { return WaitFor(delegate { return OnWheel(delegate { return !_c.TestActive; }); }, timeoutMs); }

    private static bool StartAdvancedSpace()
    {
        TryCleanup();
        OnWheel(delegate
        {
            _c.TestNonDesktopPress = true;
            _c.TestSetCursor(300, 300);
            _c.TestMouse(Native.WM_RBUTTONDOWN, 300, 300, 0);
            _c.TestSetButton(true);
            _c.TestMouse(Native.WM_LBUTTONDOWN, 300, 300, 0);
        });
        bool active = WaitFor(delegate { return OnWheel(delegate { return _c.TestActive && _c.TestAdvancedMode && _c.TestSpaceMode; }); }, 3000);
        if (!active) return false;
        return WaitFor(delegate
        {
            return OnWheel(delegate
            {
                WheelForm f = _c.TestForm;
                return _c.TestActive && f.Page != null && f.CurrentLayout != null && f.CurrentLayout.Items.Count > 0;
            });
        }, 5000);
    }

    private static void TryCleanup()
    {
        try { Cleanup(); } catch { }
    }

    private static bool HoverPath(string path)
    {
        return OnWheel(delegate
        {
            WheelForm f = _c.TestForm;
            WheelLayout layout = f.CurrentLayout;
            LoadedPage page = f.Page;
            if (layout == null || page == null) return false;
            for (int i = 0; i < layout.Items.Count; i++)
            {
                PlacedItem placed = layout.Items[i];
                if (placed.ItemIndex < 0 || placed.ItemIndex >= page.Items.Count) continue;
                string candidate = page.Items[placed.ItemIndex].FullPath;
                string normalized;
                try { normalized = Path.GetFullPath(candidate).TrimEnd('\\'); } catch { continue; }
                if (!string.Equals(normalized, Path.GetFullPath(path).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                CursorX = (int)Math.Round(placed.X);
                CursorY = (int)Math.Round(placed.Y);
                _c.TestSetCursor(CursorX, CursorY);
                _c.TestMouse(Native.WM_MOUSEMOVE, CursorX, CursorY, 0);
                if (_c.TestHover < 0) return false;
                return true;
            }
            return false;
        });
    }

    private static bool SamePaths(string[] actual, params string[] expected)
    {
        if (actual == null || actual.Length != expected.Length) return false;
        for (int i = 0; i < actual.Length; i++)
            if (!string.Equals(Path.GetFullPath(actual[i]), Path.GetFullPath(expected[i]), StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }
}
