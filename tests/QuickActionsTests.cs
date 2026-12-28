using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using DesktopTurntable;

internal static class QuickActionsTests
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main()
    {
        string temp = Path.Combine(Path.GetTempPath(), "DesktopTurntable-quick-tests-" + Guid.NewGuid().ToString("N"));
        string oldRoot = QuickPinStore.RootOverride;
        Directory.CreateDirectory(temp);
        try
        {
            QuickPinStore.RootOverride = temp;
            TestPolicy();
            TestBindings();
            TestGameStyleBindings();
            TestStore(temp);
            TestCleanup(temp);
            TestLockedCleanup(temp);
            TestPlugin(temp);
            Console.WriteLine("QuickActionsTests: " + _passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine("FATAL: " + ex);
            return 2;
        }
        finally
        {
            QuickPinStore.RootOverride = oldRoot;
            try { Directory.Delete(temp, true); } catch { }
        }
    }

    private static void Check(bool ok, string name)
    {
        if (ok) _passed++;
        else { _failed++; Console.WriteLine("FAIL: " + name); }
    }

    private static void Equal<T>(T expected, T actual, string name)
    {
        Check(EqualityComparer<T>.Default.Equals(expected, actual), name + " (expected " + expected + ", got " + actual + ")");
    }

    private static void TestPolicy()
    {
        for (int total = 0; total <= 20; total++)
            Equal((total + 1) / 2, QuickCleanupPolicy.InitialCount(total), "half up " + total);
        Equal(50, QuickCleanupPolicy.InitialCount(100), "half of 100");
        Equal(0, QuickCleanupPolicy.InitialCount(-5), "negative total");
        Equal(4, QuickCleanupPolicy.NextCount(3, 1, 5), "step up");
        Equal(0, QuickCleanupPolicy.NextCount(3, -99, 5), "large step down clamps");
        Equal(5, QuickCleanupPolicy.NextCount(1, 99, 5), "large step up clamps");
        Equal(0, QuickCleanupPolicy.NextCount(-4, 0, 2), "bad current clamps");
        Equal(0, QuickCleanupPolicy.NextCount(4, 0, -3), "bad total clamps");
    }

    private static void TestBindings()
    {
        Equal("Ctrl+B", QuickInputBinding.FormatShortcut(Keys.B, true, false, false, false), "format Ctrl+B");
        Equal("Ctrl+Alt+Shift+Win+F8", QuickInputBinding.FormatShortcut(Keys.F8, true, true, true, true), "format modifier order");
        Equal("", QuickInputBinding.FormatShortcut(Keys.ControlKey, true, false, false, false), "modifier-only is empty");
        Equal("Ctrl+B", QuickInputBinding.NormalizeShortcut(" B + CTRL "), "normalize case and order");
        Equal("Ctrl+Alt+Shift+Win+F8", QuickInputBinding.NormalizeShortcut("windows+shift+f8+control+alt"), "normalize aliases");
        Equal("Ctrl+B", QuickInputBinding.NormalizeShortcut("Ctrl+Ctrl+B"), "dedup modifiers");
        Equal("", QuickInputBinding.NormalizeShortcut("Ctrl+"), "missing key rejected");
        Equal("", QuickInputBinding.NormalizeShortcut("NotAKey"), "unknown key rejected");
        Check(QuickInputBinding.IsModifierKey(Keys.LControlKey), "left control is modifier");
        Check(QuickInputBinding.IsModifierKey(Keys.LWin), "left win is modifier");
        Check(!QuickInputBinding.IsModifierKey(Keys.B), "B is not modifier");
        Equal("鼠标右键", QuickInputBinding.GrabButtonName(1), "button name right");
        Equal("鼠标中键", QuickInputBinding.GrabButtonName(2), "button name middle");
        Equal("鼠标侧键 X1", QuickInputBinding.GrabButtonName(3), "button name X1");
        Equal("鼠标侧键 X2", QuickInputBinding.GrabButtonName(4), "button name X2");
        Equal("键盘按键", QuickInputBinding.GrabButtonName(0), "button name keyboard");
        Equal("键盘按键", QuickInputBinding.GrabKeyName(0), "empty key name");
        Check(QuickInputBinding.GrabKeyName((int)Keys.F8).Contains("F8"), "F8 key name");
        Check(!QuickInputBinding.GrabKeyName((int)Keys.F8).Contains("\u0001"), "key name has no prefix control char");
    }

    private static void WriteRows(params QuickPinStore.Entry[] entries)
    {
        StringBuilder sb = new StringBuilder();
        foreach (QuickPinStore.Entry e in entries)
            sb.Append(e.Pinned ? "1" : "0").Append('\t').Append(e.PinnedTicks).Append('\t').Append(e.LastOpenedTicks).Append('\t')
              .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(e.Path))).Append('\t').Append(e.Locked ? '1' : '0').Append("\r\n");
        File.WriteAllText(QuickPinStore.StoreFile, sb.ToString(), new UTF8Encoding(false));
    }

    private static void TestGameStyleBindings()
    {
        QuickBinding grab = QuickBinding.DefaultGrab;
        Equal("右键", grab.DisplayText.Replace("鼠标", ""), "default grab is right mouse");
        Equal("Ctrl + B", QuickBinding.DefaultPin.DisplayText, "default pin is Ctrl+B");

        // These are examples, not a preset list: modifiers plus ordinary, function, navigation,
        // numpad and punctuation keys all survive the same storage round trip.
        Keys[] keys = { Keys.J, Keys.F6, Keys.F12, Keys.Home, Keys.Insert, Keys.Delete,
                        Keys.NumPad3, Keys.OemPipe, Keys.Oemtilde, Keys.PageDown, Keys.Space };
        for (int i = 0; i < keys.Length; i++)
        {
            QuickBinding made = QuickBinding.Key(keys[i], i % 2 == 0, i % 3 == 0, i % 2 == 1, i % 5 == 0);
            string saved = made.ToStorageString();
            QuickBinding restored;
            Check(made.IsValid && restoredOK(saved, out restored) && restored.Equals(made), "arbitrary key roundtrip " + keys[i]);
            Check(!string.IsNullOrEmpty(restoredOK(saved, out restored) ? restored.DisplayText : ""), "arbitrary key display " + keys[i]);
        }
        QuickBinding parsed;
        Check(QuickBinding.TryParse("ctrl + shift + j", out parsed) &&
              parsed.Equals(QuickBinding.Key(Keys.J, true, false, true, false)), "lowercase mixed chord imported");
        Check(QuickBinding.TryParse("alt+oemplus", out parsed) && parsed.Alt && parsed.Code == (int)Keys.Oemplus, "punctuation key alias imported");
        for (int b = 1; b <= 4; b++)
        {
            QuickBinding restored;
            Check(QuickBinding.TryParse(QuickBinding.Mouse(b).ToStorageString(), out restored) && restored.Code == b && restored.IsMouse,
                  "mouse slot roundtrip " + b);
        }
        Check(!QuickBinding.TryParse("Ctrl+Mouse1", out parsed), "mouse binding cannot carry hidden modifiers");
        Check(!QuickBinding.Key(Keys.ControlKey, false, false, false, false).IsValid, "modifier alone is not a shortcut");
        using (QuickBindingBox grabBox = new QuickBindingBox())
        using (QuickBindingBox pinBox = new QuickBindingBox())
        {
            pinBox.AllowMouse = false;
            Check(grabBox.AllowMouse && !pinBox.AllowMouse, "pin box is keyboard-only while grab accepts a mouse key");
        }
    }

    private static bool restoredOK(string saved, out QuickBinding restored)
    {
        return QuickBinding.TryParse(saved, out restored);
    }

    private static QuickPinStore.Entry Row(string path, bool pinned, long pinTicks, long openedTicks, bool locked)
    {
        QuickPinStore.Entry e = new QuickPinStore.Entry();
        e.Path = path; e.Pinned = pinned; e.PinnedTicks = pinTicks; e.LastOpenedTicks = openedTicks; e.Locked = locked;
        return e;
    }

    private static string Touch(string root, string relative)
    {
        string p = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p));
        File.WriteAllText(p, "test");
        return p;
    }

    private static void TestStore(string root)
    {
        string storeDir = Path.Combine(root, "store");
        QuickPinStore.RootOverride = storeDir;
        string a = Touch(root, "store-files\\资料 一.txt");
        string b = Touch(root, "store-files\\b.txt");
        string folder = Path.Combine(root, "store-folder");
        Directory.CreateDirectory(folder);
        Check(!QuickPinStore.Pin("https://example.com/a"), "URL cannot be pinned");
        Check(!QuickPinStore.Pin(Path.Combine(root, "missing.txt")), "missing file cannot be pinned");
        Check(QuickPinStore.Pin(folder), "folder can be pinned");
        Check(QuickPinStore.Pin(a), "first pin adds");
        Check(!QuickPinStore.Pin(a.ToUpperInvariant()), "duplicate pin");
        Check(QuickPinStore.Pin(b), "second pin adds");
        Equal(3, QuickPinStore.Load().Count, "loads files and folder including Unicode path");
        Check(QuickPinStore.Load().Exists(delegate(QuickPinStore.Entry e) { return string.Equals(e.Path, a, StringComparison.OrdinalIgnoreCase); }), "Unicode roundtrip");
        Check(QuickPinStore.LastOpenedTicks(a) == 0, "new pin never opened");
        QuickPinStore.Remove(a);
        Check(!QuickPinStore.IsPinned(a), "remove unpins item");
        Check(QuickPinStore.Toggle(a), "toggle unpinned adds");
        Check(QuickPinStore.IsPinned(a), "toggle leaves pinned true");
        QuickPinStore.RecordOpened(b);
        long opened = QuickPinStore.LastOpenedTicks(b);
        Check(opened > 0, "record opened timestamp");
        Check(QuickPinStore.LastOpenedUtc(b).HasValue, "last opened UTC view");
        QuickPinStore.SetLocked(b, true);
        Check(QuickPinStore.IsLocked(b), "set locked");
        QuickPinStore.Remove(b);
        Check(!QuickPinStore.IsPinned(b) && QuickPinStore.IsLocked(b), "remove keeps locked tombstone");
        Check(QuickPinStore.Toggle(b), "toggle re-pins locked item");
        Check(QuickPinStore.IsLocked(b) && QuickPinStore.LastOpenedTicks(b) == opened, "re-pin keeps lock and history");
        QuickPinStore.SetLocked(b, false);
        Check(!QuickPinStore.IsLocked(b) && QuickPinStore.IsPinned(b), "unlock keeps pin");
        QuickPinStore.SetLocked("relative-unpinned-key", true);
        Check(QuickPinStore.IsLocked("relative-unpinned-key") && !QuickPinStore.IsPinned("relative-unpinned-key"), "lock-only row");
        QuickPinStore.SetLocked("relative-unpinned-key", false);
        Check(!QuickPinStore.IsLocked("relative-unpinned-key") && !QuickPinStore.IsPinned("relative-unpinned-key"), "unlock-only row removed");
        QuickPinStore.Remove(folder);
        QuickPinStore.RootOverride = root;
    }

    private static void TestCleanup(string root)
    {
        string storeDir = Path.Combine(root, "cleanup");
        QuickPinStore.RootOverride = storeDir;
        Directory.CreateDirectory(storeDir);
        string p = Path.Combine(root, "cleanup-files");
        Directory.CreateDirectory(p);

        WriteRows(Row("a", true, 10, 5, false), Row("b", true, 20, 0, false), Row("c", true, 30, 8, false),
                  Row("d", true, 40, 0, true), Row("e", false, 50, 9, true), Row("f", false, 60, 4, false));
        Equal(1, QuickPinStore.CleanUnopened(), "clean unopened count");
        List<QuickPinStore.Entry> rows = QuickPinStore.LoadAll();
        Check(!rows.Exists(delegate(QuickPinStore.Entry e) { return e.Path == "b"; }), "unopened unlocked removed");
        Check(rows.Exists(delegate(QuickPinStore.Entry e) { return e.Path == "d" && e.Pinned && e.Locked; }), "unopened locked stays pinned");
        Check(rows.Exists(delegate(QuickPinStore.Entry e) { return e.Path == "e" && !e.Pinned && e.Locked; }), "pre-existing pinned lock tombstone kept");
        Check(rows.Exists(delegate(QuickPinStore.Entry e) { return e.Path == "a" && e.Pinned; }), "opened survives unopened cleanup");
        Equal(0, QuickPinStore.CleanUnopened(), "second clean unopened no-op");

        WriteRows(Row("a", true, 10, 5, false), Row("b", true, 20, 0, false), Row("c", true, 30, 8, false),
                  Row("d", true, 40, 7, true), Row("e", false, 50, 9, true));
        Equal(3, QuickPinStore.CleanAll(), "clean all count excludes locked pins");
        Equal(1, QuickPinStore.Load().Count, "clean all keeps locked pin");
        Check(QuickPinStore.IsPinned("d") && QuickPinStore.IsLocked("d"), "clean all leaves locked pin active");
        Equal(2, QuickPinStore.LoadAll().Count, "clean all keeps locked pin and locked-only row");
        Equal(0, QuickPinStore.CleanAll(), "clean all again no-op");

        WriteRows(Row("a", true, 10, 5, false), Row("b", true, 20, 0, true), Row("c", false, 30, 0, true), Row("d", true, 40, 8, false));
        Equal(2, QuickPinStore.CleanExceptLocked(), "clean except locked count");
        Equal(1, QuickPinStore.Load().Count, "only pinned locked survives");
        Check(QuickPinStore.IsPinned("b") && QuickPinStore.IsLocked("b"), "locked pinned untouched");
        Check(QuickPinStore.IsLocked("c") && !QuickPinStore.IsPinned("c"), "locked unpinned untouched");
        Equal(0, QuickPinStore.CleanExceptLocked(), "clean except locked again no-op");

        WriteRows(Row("a", true, 100, 0, false), Row("b", true, 300, 0, false), Row("c", true, 100, 20, false),
                  Row("d", true, 200, 10, true), Row("e", true, 300, 5, false), Row("g", false, 1, 0, false));
        Equal(2, QuickPinStore.CleanOldest(2), "clean oldest count");
        rows = QuickPinStore.LoadAll();
        Check(!rows.Exists(delegate(QuickPinStore.Entry e) { return e.Path == "a" || e.Path == "b"; }), "never-opened pins cleaned first by pin ticks");
        Check(rows.Exists(delegate(QuickPinStore.Entry e) { return e.Path == "e" && e.Pinned; }), "most recently opened zero-tie survives first pass");
        Equal(1, QuickPinStore.CleanOldest(1), "clean one more oldest");
        Check(!QuickPinStore.Load().Exists(delegate(QuickPinStore.Entry e) { return e.Path == "e"; }), "earliest opened remaining cleaned");
        Equal(1, QuickPinStore.CleanOldest(1), "next oldest unlocked item is cleaned");
        rows = QuickPinStore.LoadAll();
        Check(!rows.Exists(delegate(QuickPinStore.Entry e) { return e.Path == "c"; }), "locked item does not consume a cleanup slot");
        Equal(1, QuickPinStore.Load().Count, "only locked pin remains");
        Check(QuickPinStore.IsPinned("d") && QuickPinStore.IsLocked("d"), "locked pin survives every oldest selection");
        Equal(0, QuickPinStore.CleanOldest(999), "overlarge count clamps to unlocked pins");
        Equal(1, QuickPinStore.Load().Count, "locked pin still present after overlarge selection");
        QuickPinStore.SetLocked("d", false);
        Equal(1, QuickPinStore.CleanOldest(999), "unlocked pin can now be cleaned");
        Equal(0, QuickPinStore.Load().Count, "all unlocked pins cleared");
        Equal(0, QuickPinStore.CleanOldest(0), "zero count no-op");
        Equal(0, QuickPinStore.CleanOldest(-5), "negative count no-op");
        QuickPinStore.RootOverride = root;
    }

    private static void TestLockedCleanup(string root)
    {
        QuickPinStore.RootOverride = root;
        QuickPinStore.SetLocked("lock-only", true);
        WriteRows(Row("a", true, 10, 0, false), Row("b", true, 20, 0, true),
                  Row("c", true, 30, 0, false), Row("d", false, 40, 0, true));
        QuickPinStore.SetLocked("lock-only", true);
        Equal(2, QuickPinStore.CountClearable(), "locked pins excluded from clearable total");
        QuickCleanupResidentPlugin plugin = new QuickCleanupResidentPlugin();
        IList<WheelExpansionItem> items = plugin.Expand(new WheelExpansionContext());
        WheelExpansionItem oldest = items[2];
        Equal(1, ChoiceCount(oldest), "half of clearable pins selected");
        Check(Math.Abs(oldest.ArcProgress - 0.5f) < 0.0001f, "progress denominator excludes locked pins");
        plugin.Activate(new WheelExpansionContext(), oldest);
        Equal(2, QuickPinStore.Load().Count, "oldest leaves locked pin and the other unlocked pin");
        Check(QuickPinStore.IsPinned("b") && QuickPinStore.IsLocked("b"), "locked pin untouched by oldest");
        items = plugin.Expand(new WheelExpansionContext());
        plugin.Activate(new WheelExpansionContext(), Item(items, "清理未打开项"));
        Equal(1, QuickPinStore.Load().Count, "unopened cleanup clears only remaining unlocked pin");
        Check(QuickPinStore.IsPinned("b") && QuickPinStore.IsLocked("b"), "locked pin untouched by unopened cleanup");
        plugin.Activate(new WheelExpansionContext(), Item(items, "全部清理"));
        Equal(1, QuickPinStore.Load().Count, "all cleanup cannot remove locked pin");
        plugin.Activate(new WheelExpansionContext(), Item(items, "仅保留锁定项"));
        Equal(1, QuickPinStore.Load().Count, "keep-locked keeps locked pin");
        Equal(0, QuickPinStore.CountClearable(), "nothing clearable while only locked pin remains");
        Equal(0, QuickPinStore.CleanAll(), "all cleanup no-op with only locked pins");
        Equal(0, QuickPinStore.CleanUnopened(), "unopened cleanup no-op with only locked pins");
        Equal(0, QuickPinStore.CleanOldest(99), "oldest cleanup no-op with only locked pins");
        QuickPinStore.SetLocked("b", false);
        QuickPinStore.SetLocked("d", false);
        QuickPinStore.SetLocked("lock-only", false);
        Equal(1, QuickPinStore.CleanAll(), "unlocked pin can be cleared again");
        Equal(0, QuickPinStore.LoadAll().Count, "cleanup leaves no rows after all locks removed");
    }

    private static WheelExpansionItem Item(IList<WheelExpansionItem> items, string titleStart)
    {
        foreach (WheelExpansionItem item in items)
            if (item.Title != null && item.Title.StartsWith(titleStart, StringComparison.Ordinal)) return item;
        return null;
    }

    private static int ChoiceCount(WheelExpansionItem item)
    {
        FieldInfo field = item.Data.GetType().GetField("Count", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return (int)field.GetValue(item.Data);
    }

    private static void TestPlugin(string root)
    {
        string storeDir = Path.Combine(root, "plugin");
        QuickPinStore.RootOverride = storeDir;
        Directory.CreateDirectory(storeDir);
        QuickCleanupResidentPlugin plugin = new QuickCleanupResidentPlugin();
        Equal("quick-cleanup", plugin.Id, "plugin id");
        Check(!string.IsNullOrEmpty(plugin.DisplayName), "plugin display name");
        Check(plugin.IconSvg != null && plugin.IconSvg.Contains("<svg"), "plugin icon svg");
        IList<WheelExpansionItem> items = plugin.Expand(new WheelExpansionContext());
        Equal(5, items.Count, "five cleanup actions");
        for (int i = 0; i < items.Count; i++) Check(items[i] != null && !string.IsNullOrEmpty(items[i].Title), "action has title " + i);
        WheelExpansionItem adjustItem = items[2];
        Check(adjustItem.WheelAdjustable, "third action adjustable");
        Equal(0, ChoiceCount(adjustItem), "zero pins default count");
        Equal("0 项", adjustItem.ArcText, "zero pins arc text");
        Check(!plugin.Adjust(new WheelExpansionContext(), adjustItem, 1), "adjust empty no-op");

        for (int i = 0; i < 5; i++) Check(QuickPinStore.Pin(Touch(root, "plugin-files\\f" + i + ".txt")), "seed pin " + i);
        items = plugin.Expand(new WheelExpansionContext());
        adjustItem = items[2];
        Equal(3, ChoiceCount(adjustItem), "five pins default cleans three");
        Equal("3 项", adjustItem.ArcText, "five pins arc text");
        Check(Math.Abs(adjustItem.ArcProgress - 0.6f) < 0.0001f, "five pins arc progress");
        Check(plugin.Adjust(new WheelExpansionContext(), adjustItem, -1), "adjust down");
        Equal(2, ChoiceCount(adjustItem), "adjusted choice count");
        Equal("2 项", adjustItem.ArcText, "adjusted text");
        Check(Math.Abs(adjustItem.ArcProgress - 0.4f) < 0.0001f, "adjusted progress");
        Check(plugin.Adjust(new WheelExpansionContext(), adjustItem, -99), "large adjust down accepted");
        Equal(0, ChoiceCount(adjustItem), "adjust clamps to zero");
        Check(!plugin.Adjust(new WheelExpansionContext(), adjustItem, -1), "adjust at zero is no-op");
        Check(plugin.Adjust(new WheelExpansionContext(), adjustItem, 99), "large adjust up accepted");
        Equal(5, ChoiceCount(adjustItem), "adjust clamps to total");
        Check(!plugin.Adjust(new WheelExpansionContext(), adjustItem, 1), "adjust at total is no-op");
        Equal(5, QuickPinStore.Load().Count, "adjust never changes store");

        // Activate "oldest" with the plugin's default of three.
        items = plugin.Expand(new WheelExpansionContext());
        plugin.Activate(new WheelExpansionContext(), items[2]);
        Equal(2, QuickPinStore.Load().Count, "oldest activation removes default count");

        QuickPinStore.CleanAll();
        for (int i = 0; i < 3; i++) QuickPinStore.Pin(Touch(root, "plugin-all\\f" + i + ".txt"));
        items = plugin.Expand(new WheelExpansionContext());
        plugin.Activate(new WheelExpansionContext(), Item(items, "全部清理"));
        Equal(0, QuickPinStore.Load().Count, "clean-all activation");

        for (int i = 0; i < 3; i++) QuickPinStore.Pin(Touch(root, "plugin-unopened\\f" + i + ".txt"));
        QuickPinStore.RecordOpened(QuickPinStore.Load()[1].Path);
        items = plugin.Expand(new WheelExpansionContext());
        plugin.Activate(new WheelExpansionContext(), Item(items, "清理未打开项"));
        Equal(1, QuickPinStore.Load().Count, "unopened activation keeps opened pin");

        for (int i = 0; i < 3; i++) QuickPinStore.Pin(Touch(root, "plugin-locked\\f" + i + ".txt"));
        QuickPinStore.SetLocked(QuickPinStore.Load()[1].Path, true);
        items = plugin.Expand(new WheelExpansionContext());
        plugin.Activate(new WheelExpansionContext(), Item(items, "仅保留锁定项"));
        Equal(1, QuickPinStore.Load().Count, "keep-locked activation leaves one pin");
        Check(QuickPinStore.IsLocked(QuickPinStore.Load()[0].Path), "remaining pin is locked");
        QuickPinStore.RootOverride = root;
    }
}
