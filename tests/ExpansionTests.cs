using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using DesktopTurntable;

/// <summary>
/// Tests the wheel expansion plugin pipeline: discovering DLLs in the expansions directory,
/// resolving the best match for a window, Expand/Activate and graceful handling of broken files.
/// Run from the repository root; uses the system csc to build throw-away plugin DLLs in TEMP.
/// </summary>
internal static class ExpansionTests
{
    private static int _pass;
    private static int _fail;
    private static string _tempRoot;
    private static string _csc;

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }

    private static WheelExpansionContext Ctx(string processPath, string processName)
    {
        WheelExpansionContext c = new WheelExpansionContext();
        c.WindowHandle = new IntPtr(0x1234);
        c.ProcessPath = processPath;
        c.ProcessName = processName;
        c.WindowTitle = "Test window";
        c.DpiScale = 1.5f;
        c.IconPx = 70;
        return c;
    }

    private static bool Compile(string outDll, string source, out string errors)
    {
        string cs = Path.Combine(_tempRoot, Path.GetFileNameWithoutExtension(outDll) + ".cs");
        File.WriteAllText(cs, source, new UTF8Encoding(false));
        string exe = Assembly.GetExecutingAssembly().Location;
        string args = "/nologo /target:library /optimize+ /debug- /out:\"" + outDll + "\" /reference:\"" + exe
            + "\" /reference:System.dll /reference:System.Core.dll \"" + cs + "\"";
        ProcessStartInfo psi = new ProcessStartInfo(_csc, args);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardError = true;
        psi.RedirectStandardOutput = true;
        using (Process p = Process.Start(psi))
        {
            string o = p.StandardOutput.ReadToEnd();
            string e = p.StandardError.ReadToEnd();
            p.WaitForExit();
            errors = (o + e).Trim();
            return p.ExitCode == 0;
        }
    }

    private const string ProbeSource = @"
using System;
using System.Collections.Generic;
using DesktopTurntable;

public class ProbeExpansion : WheelExpansion
{
    public static int Activated;
    public static string LastData;
    public override string Id { get { return ""probe-ext""; } }
    public override string DisplayName { get { return ""Probe 拓展""; } }
    public override bool Matches(WheelExpansionContext context)
    {
        return context != null && string.Equals(context.ProcessName, ""probe.exe"", StringComparison.OrdinalIgnoreCase);
    }
    public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
    {
        List<WheelExpansionItem> list = new List<WheelExpansionItem>();
        WheelExpansionItem a = new WheelExpansionItem();
        a.Title = ""Alpha"";
        a.Data = 42;
        a.Expandable = true;
        list.Add(a);
        WheelExpansionItem b = new WheelExpansionItem();
        b.Title = ""Beta"";
        b.IconPath = context.ProcessPath;
        b.IconPng = new byte[] { 137, 80, 78, 71 };
        list.Add(b);
        return list;
    }
    public override IList<WheelExpansionItem> ExpandItem(WheelExpansionContext context, WheelExpansionItem item)
    {
        if (item == null) return null;
        List<WheelExpansionItem> list = new List<WheelExpansionItem>();
        WheelExpansionItem child = new WheelExpansionItem();
        child.Title = ""Child of "" + item.Title;
        child.Expandable = true;
        list.Add(child);
        return list;
    }
    public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
    {
        Activated++;
        LastData = item == null ? null : Convert.ToString(item.Data);
    }
}
";

    private const string PrioritySource = @"
using System.Collections.Generic;
using DesktopTurntable;

public class LowPriorityExpansion : WheelExpansion
{
    public override string Id { get { return ""prio-low""; } }
    public override string DisplayName { get { return ""Low""; } }
    public override int Priority { get { return 1; } }
    public override bool Matches(WheelExpansionContext context) { return context != null && context.ProcessName == ""prio.exe""; }
    public override IList<WheelExpansionItem> Expand(WheelExpansionContext context) { return new List<WheelExpansionItem>(); }
}

public class HighPriorityExpansion : WheelExpansion
{
    public override string Id { get { return ""prio-high""; } }
    public override string DisplayName { get { return ""High""; } }
    public override int Priority { get { return 9; } }
    public override bool Matches(WheelExpansionContext context) { return context != null && context.ProcessName == ""prio.exe""; }
    public override IList<WheelExpansionItem> Expand(WheelExpansionContext context) { return new List<WheelExpansionItem>(); }
}

public class DuplicateIdExpansion : WheelExpansion
{
    public override string Id { get { return ""prio-high""; } }
    public override string DisplayName { get { return ""Duplicate id""; } }
    public override int Priority { get { return 100; } }
    public override bool Matches(WheelExpansionContext context) { return false; }
    public override IList<WheelExpansionItem> Expand(WheelExpansionContext context) { return new List<WheelExpansionItem>(); }
}

public class NotAnExpansion { }
";

    private static int Main()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        _tempRoot = Path.Combine(Path.GetTempPath(), "DT_ExpansionTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
        try
        {
            _csc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
            TestBuiltIns();
            TestPluginLoading();
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("UNEXPECTED EXCEPTION: " + ex);
        }
        finally
        {
            WheelExpansionRegistry.DirectoryOverride = null;
            WheelExpansionRegistry.Reload();
            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { }
        }
        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }

    private static void TestBuiltIns()
    {
        Console.WriteLine("Built-in wheel expansions");
        WheelExpansionRegistry.DirectoryOverride = Path.Combine(_tempRoot, "no-such-directory");
        WheelExpansionRegistry.Reload();
        List<WheelExpansionEntry> all = WheelExpansionRegistry.All();
        Check(all.Count == 0 && WheelExpansionRegistry.PluginCount == 0,
            "no built-in expansions: everything comes from plugins (browser tabs included)");
        Check(WheelExpansionRegistry.PluginCount == 0, "PluginCount is 0 without plugins");
        Check(WheelExpansionRegistry.Find("browser-tabs") == null, "the old built-in browser-tabs id is gone");
        Check(WheelExpansionRegistry.Find(null) == null && WheelExpansionRegistry.Find("") == null, "Find(null/empty) returns null");
        Check(WheelExpansionRegistry.Find("no-such-expansion") == null, "Find returns null for unknown ids");

        WheelExpansionContext chrome = Ctx(@"C:\Apps\chrome.exe", "chrome.exe");
        WheelExpansionTarget target = WheelExpansionRegistry.Resolve(chrome);
        Check(target == null, "a browser executable is a plain window slot until a browser plugin provides an expansion");
        Check(WheelExpansionRegistry.Resolve(Ctx(@"C:\Apps\firefox.exe", "firefox.exe")) == null, "other browsers need plugins too");
        Check(WheelExpansionRegistry.Resolve(Ctx(@"C:\Apps\notepad.exe", "notepad.exe")) == null,
            "an application without a matching expansion stays a plain window slot");
        Check(WheelExpansionRegistry.Resolve(null) == null, "Resolve(null) returns null");
    }

    private static void TestPluginLoading()
    {
        Console.WriteLine("Plugin DLL loading");
        string dir = Path.Combine(_tempRoot, "expansions");
        Directory.CreateDirectory(dir);
        string errors;

        string probeDll = Path.Combine(dir, "ProbeExpansion.dll");
        bool probeOk = Compile(probeDll, ProbeSource, out errors);
        Check(probeOk, "compiled the sample probe plugin" + (probeOk ? "" : " :: " + errors));
        string priorityDll = Path.Combine(dir, "PriorityExpansion.dll");
        bool priorityOk = Compile(priorityDll, PrioritySource, out errors);
        Check(priorityOk, "compiled the priority/duplicate test plugin" + (priorityOk ? "" : " :: " + errors));
        File.WriteAllBytes(Path.Combine(dir, "Broken.dll"), new byte[] { 0x4D, 0x5A, 0x00, 0x01, 0x02, 0x03, 0xFF, 0x10 });
        if (!probeOk || !priorityOk) return;

        WheelExpansionRegistry.DirectoryOverride = dir;
        WheelExpansionRegistry.Reload();
        List<WheelExpansionEntry> all = null;
        Exception thrown = null;
        try { all = WheelExpansionRegistry.All(); }
        catch (Exception ex) { thrown = ex; }
        Check(thrown == null && all != null, "a broken DLL in the directory does not prevent discovery");

        WheelExpansionEntry probe = WheelExpansionRegistry.Find("probe-ext");
        Check(probe != null && !probe.BuiltIn && probe.DisplayName == "Probe 拓展" && probe.Priority == 0,
            "a valid plugin DLL is discovered with its id, name and priority");
        Check(probe != null && string.Equals(Path.GetFullPath(probe.Source ?? ""), Path.GetFullPath(probeDll), StringComparison.OrdinalIgnoreCase),
            "the entry records the DLL it came from as Source");
        Check(WheelExpansionRegistry.Find("prio-low") != null && WheelExpansionRegistry.Find("prio-high") != null,
            "all concrete WheelExpansion classes of a DLL are registered");
        Check(WheelExpansionRegistry.Find("prio-high").Priority == 9, "a second plugin claiming an existing plugin id does not replace the first");
        Check(WheelExpansionRegistry.PluginCount == 3, "PluginCount counts probe + prio-low + prio-high");
        Check(all.Count == 3, "All lists the three discovered plugins");
        int highIds = 0;
        for (int i = 0; i < all.Count; i++) if (string.Equals(all[i].Id, "prio-high", StringComparison.OrdinalIgnoreCase)) highIds++;
        Check(highIds == 1, "ids are unique in the registry (case-insensitively)");

        WheelExpansionContext probeCtx = Ctx(@"C:\Tools\probe.exe", "PROBE.EXE");
        WheelExpansionTarget probeTarget = WheelExpansionRegistry.Resolve(probeCtx);
        Check(probeTarget != null && probeTarget.Expansion.GetType().Name == "ProbeExpansion" && probeTarget.Context == probeCtx,
            "a matching plugin expansion is resolved for its process (process name is case-insensitive)");
        Check(WheelExpansionRegistry.Resolve(Ctx(@"C:\Tools\other.exe", "other.exe")) == null, "no plugin matches an unrelated process");
        WheelExpansionTarget browser = WheelExpansionRegistry.Resolve(Ctx(@"C:\Apps\chrome.exe", "chrome.exe"));
        Check(browser == null, "browser resolution only comes from plugins");

        IList<WheelExpansionItem> items = null;
        Exception expandError = null;
        try { items = probeTarget.Expansion.Expand(probeTarget.Context); }
        catch (Exception ex) { expandError = ex; }
        Check(expandError == null && items != null && items.Count == 2, "plugin Expand returns its items");
        Check(items != null && items.Count == 2 && items[0].Title == "Alpha" && Convert.ToInt32(items[0].Data) == 42,
            "plugin items carry title and data");
        Check(items != null && items.Count == 2 && items[0].Expandable, "plugin items can be marked Expandable");
        Check(items != null && items.Count == 2 && items[1].IconPng != null && items[1].IconPng.Length == 4,
            "plugin items can carry raw icon image bytes in IconPng");
        Check(items != null && items.Count == 2 && items[1].Title == "Beta" && items[1].IconPath == probeCtx.ProcessPath,
            "plugin items may specify an icon path");
        Check(!items[1].Expandable, "Expandable defaults to false");

        IList<WheelExpansionItem> children = null;
        Exception childError = null;
        try { children = probeTarget.Expansion.ExpandItem(probeTarget.Context, items[0]); }
        catch (Exception ex) { childError = ex; }
        Check(childError == null && children != null && children.Count == 1 && children[0].Title == "Child of Alpha" && children[0].Expandable,
            "ExpandItem builds the child level of an Expandable item");
        Check(probeTarget.Expansion.ExpandItem(probeTarget.Context, null) == null, "ExpandItem returns null for a null item");

        probeTarget.Expansion.Activate(probeTarget.Context, items[0]);
        FieldInfo activated = probeTarget.Expansion.GetType().GetField("Activated");
        FieldInfo lastData = probeTarget.Expansion.GetType().GetField("LastData");
        Check(activated != null && (int)activated.GetValue(null) == 1, "plugin Activate is called with the released item");
        Check(lastData != null && object.Equals(lastData.GetValue(null), "42"), "Activate receives the payload stored in item.Data");

        WheelExpansionTarget priority = WheelExpansionRegistry.Resolve(Ctx(@"C:\Apps\prio.exe", "prio.exe"));
        Check(priority != null && priority.Expansion.Id == "prio-high", "the matching expansion with the highest priority wins");
        Check(priority != null && priority.Expansion.ExpandItem(probeCtx, items[0]) == null,
            "ExpandItem has a default implementation returning null");

        WheelExpansionRegistry.Reload();
        List<WheelExpansionEntry> again = WheelExpansionRegistry.All();
        Check(again.Count == all.Count && WheelExpansionRegistry.PluginCount == 3, "Reload rebuilds the list without duplicating plugins");
    }
}
