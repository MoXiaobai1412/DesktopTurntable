using System;
using System.IO;
using System.Reflection;
using DesktopTurntable;

static class ShortcutTests
{
    static int passed = 0, failed = 0;

    static void Check(bool ok, string name)
    {
        if (ok) passed++; else { failed++; Console.WriteLine("FAIL: " + name); }
    }

    static void MakeLink(string lnkPath, string targetPath)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(shellType);
        object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
        Type sc = shortcut.GetType();
        sc.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
        sc.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }

    [STAThread]
    static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "DesktopTurntableShortcutTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            string targetFolder = Path.Combine(root, "targetFolder");
            Directory.CreateDirectory(targetFolder);
            File.WriteAllText(Path.Combine(targetFolder, "a.txt"), "a");
            string targetFile = Path.Combine(root, "targetFile.txt");
            File.WriteAllText(targetFile, "x");

            string lnkFolder = Path.Combine(root, "folder.lnk");
            string lnkFile = Path.Combine(root, "file.lnk");
            string lnkChain = Path.Combine(root, "chain.lnk");
            string lnkBroken = Path.Combine(root, "broken.lnk");
            string lnkMissing = Path.Combine(root, "missing.lnk");
            MakeLink(lnkFolder, targetFolder);
            MakeLink(lnkFile, targetFile);
            MakeLink(lnkBroken, Path.Combine(root, "does-not-exist"));
            MakeLink(lnkChain, lnkFolder);

            string r = ShortcutResolver.ResolveFolder(lnkFolder);
            Check(r != null && string.Equals(Path.GetFullPath(r), Path.GetFullPath(targetFolder), StringComparison.OrdinalIgnoreCase), "shortcut to folder resolves to that folder (got " + (r ?? "null") + ")");

            r = ShortcutResolver.ResolveFolder(lnkFile);
            Check(r == null, "shortcut to a file resolves to null (got " + (r ?? "null") + ")");

            r = ShortcutResolver.ResolveFolder(lnkBroken);
            Check(r == null, "broken shortcut resolves to null");

            r = ShortcutResolver.ResolveFolder(lnkMissing);
            Check(r == null, "non-existent .lnk resolves to null");

            r = ShortcutResolver.ResolveFolder(lnkChain);
            Console.WriteLine("chain -> " + (r ?? "null"));

            Check(ShortcutResolver.ResolveFolder(targetFile) == null, "plain file passed as link resolves to null");
            Check(ShortcutResolver.ResolveLinkTarget(lnkFolder).Length > 0, "ResolveLinkTarget reads folder target");
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine("EXCEPTION: " + ex);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
        Console.WriteLine("Passed: " + passed + ", Failed: " + failed);
        return failed == 0 ? 0 : 1;
    }
}
