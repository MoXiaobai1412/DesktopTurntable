using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopTurntable.Tests
{
    internal static class DesktopIconTests
    {
        private static int _pass;
        private static int _fail;
        private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 64 64\"><circle cx=\"32\" cy=\"32\" r=\"28\" fill=\"#36c2ff\"/><path d=\"M18 33 L28 43 L47 21\" fill=\"none\" stroke=\"#fff\" stroke-width=\"6\"/></svg>";

        private static void Check(bool condition, string name)
        {
            if (condition) { _pass++; Console.WriteLine("  PASS  " + name); }
            else { _fail++; Console.WriteLine("  FAIL  " + name); }
        }

        private static void CreateShortcut(string lnkPath, string targetPath)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object shortcut = null;
            try
            {
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, new object[0]);
            }
            finally
            {
                if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "DT_IconTests_" + Guid.NewGuid().ToString("N"));
            string iconsDir = Path.Combine(root, "icons");
            Directory.CreateDirectory(iconsDir);
            string oldOverride = CustomIcons.RootOverride;
            CustomIcons.RootOverride = iconsDir;
            try
            {
                TestIcoBuilder();
                TestFolderWithoutIni(root);
                TestFolderWithIni(root);
                TestFolderWithAnsiIni(root);
                TestDoubleApplyAndRestore(root);
                TestShortcut(root);
                TestInvalidTargets(root);
            }
            catch (Exception ex)
            {
                _fail++;
                Console.WriteLine("EXCEPTION: " + ex);
            }
            finally
            {
                CustomIcons.RootOverride = oldOverride;
                try
                {
                    string[] files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
                    for (int i = 0; i < files.Length; i++)
                    {
                        try { File.SetAttributes(files[i], FileAttributes.Normal); } catch { }
                    }
                    string[] dirs = Directory.GetDirectories(root, "*", SearchOption.AllDirectories);
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        try { File.SetAttributes(dirs[i], FileAttributes.Normal); } catch { }
                    }
                    Directory.Delete(root, true);
                }
                catch { }
            }
            Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
            return _fail == 0 ? 0 : 1;
        }

        private static void TestIcoBuilder()
        {
            Console.WriteLine("Ico builder");
            string error;
            byte[] ico = DesktopIconApplier.BuildIcoBytes(Svg, out error);
            Check(ico != null && error == null, "BuildIcoBytes returns data for valid SVG");
            if (ico == null) return;
            Check(ico[0] == 0 && ico[1] == 0 && ico[2] == 1 && ico[3] == 0, "ICO header type=1");
            int count = ico[4] | (ico[5] << 8);
            Check(count == 9, "ICO contains 9 frames");
            int[] expected = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            bool allOk = true;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                int off = 6 + 16 * i;
                int w = ico[off];
                int h = ico[off + 1];
                int bw = expected[i] == 256 ? 0 : expected[i];
                if (w != bw || h != bw) allOk = false;
                int size = BitConverter.ToInt32(ico, off + 8);
                int dataOffset = BitConverter.ToInt32(ico, off + 12);
                if (size <= 8 || dataOffset + size > ico.Length) { allOk = false; continue; }
                if (!(ico[dataOffset] == 0x89 && ico[dataOffset + 1] == 0x50 && ico[dataOffset + 2] == 0x4E && ico[dataOffset + 3] == 0x47)) allOk = false;
            }
            Check(allOk, "ICO entries have sizes/offsets and PNG signatures");
            string badError;
            Check(DesktopIconApplier.BuildIcoBytes("<svg><broken", out badError) == null && !string.IsNullOrEmpty(badError), "invalid SVG produces error");
        }

        private static void TestFolderWithoutIni(string root)
        {
            Console.WriteLine("Folder apply/restore without existing desktop.ini");
            string folder = Path.Combine(root, "folder_a");
            Directory.CreateDirectory(folder);
            FileAttributes orig = File.GetAttributes(folder);
            string error;
            bool ok = DesktopIconApplier.Apply(folder, Svg, out error);
            Check(ok && error == null, "Apply to folder succeeds: " + (error ?? ""));
            string ini = Path.Combine(folder, "desktop.ini");
            string icoPath = DesktopIconApplier.GetIcoFile(folder);
            Check(File.Exists(ini), "desktop.ini created");
            Check(File.Exists(icoPath), "ico file created");
            Check(CustomIcons.HasCustomIcon(folder), "SVG stored for wheel");
            string content = File.Exists(ini) ? File.ReadAllText(ini) : "";
            Check(content.IndexOf("IconResource=" + icoPath + ",0", StringComparison.OrdinalIgnoreCase) >= 0, "desktop.ini points IconResource at our ico");
            Check((File.GetAttributes(ini) & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System), "desktop.ini is hidden+system");
            Check((File.GetAttributes(folder) & FileAttributes.ReadOnly) == FileAttributes.ReadOnly, "folder marked ReadOnly");
            Check(DesktopIconApplier.CanRestore(folder), "CanRestore true after apply");
            ok = DesktopIconApplier.Restore(folder, out error);
            Check(ok && error == null, "Restore succeeds: " + (error ?? ""));
            Check(!File.Exists(ini), "desktop.ini removed on restore");
            Check(!File.Exists(icoPath), "ico removed on restore");
            Check(!CustomIcons.HasCustomIcon(folder), "SVG removed on restore");
            Check(File.GetAttributes(folder) == orig, "folder attributes restored");
            Check(!DesktopIconApplier.CanRestore(folder), "CanRestore false after restore");
        }

        private static void TestFolderWithIni(string root)
        {
            Console.WriteLine("Folder with existing Unicode desktop.ini");
            string folder = Path.Combine(root, "folder_b");
            Directory.CreateDirectory(folder);
            string ini = Path.Combine(folder, "desktop.ini");
            string original = "[.ShellClassInfo]\r\nIconResource=C:\\Old\\old.ico,2\r\nConfirmFileOp=0\r\nLocalizedResourceName=@shell32.dll,-21799\r\n";
            File.WriteAllText(ini, original, Encoding.Unicode);
            File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
            FileAttributes origAttrs = File.GetAttributes(folder);
            string error;
            bool ok = DesktopIconApplier.Apply(folder, Svg, out error);
            Check(ok, "Apply over existing desktop.ini succeeds: " + (error ?? ""));
            string content = File.ReadAllText(ini);
            string icoPath = DesktopIconApplier.GetIcoFile(folder);
            Check(content.IndexOf("IconResource=" + icoPath + ",0", StringComparison.OrdinalIgnoreCase) >= 0, "existing IconResource replaced");
            Check(content.IndexOf("old.ico", StringComparison.OrdinalIgnoreCase) < 0, "old icon reference gone");
            Check(content.IndexOf("ConfirmFileOp=0", StringComparison.Ordinal) >= 0 && content.IndexOf("LocalizedResourceName=@shell32.dll,-21799", StringComparison.Ordinal) >= 0, "other desktop.ini entries preserved");
            Check((File.GetAttributes(folder) & FileAttributes.ReadOnly) == FileAttributes.ReadOnly, "folder marked ReadOnly");
            ok = DesktopIconApplier.Restore(folder, out error);
            Check(ok, "Restore over existing desktop.ini succeeds: " + (error ?? ""));
            Check(File.Exists(ini), "original desktop.ini restored");
            string restored = File.Exists(ini) ? File.ReadAllText(ini) : "";
            Check(restored == original, "original desktop.ini content is byte-equivalent");
            Check((File.GetAttributes(ini) & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System), "original desktop.ini attributes restored");
            Check(File.GetAttributes(folder) == origAttrs, "folder attributes restored after existing-ini case");
        }

        private static void TestFolderWithAnsiIni(string root)
        {
            Console.WriteLine("Folder with existing ANSI desktop.ini");
            string folder = Path.Combine(root, "folder_c");
            Directory.CreateDirectory(folder);
            string ini = Path.Combine(folder, "desktop.ini");
            byte[] original = Encoding.Default.GetBytes("[.ShellClassInfo]\r\nConfirmFileOp=0\r\n");
            File.WriteAllBytes(ini, original);
            string error;
            bool ok = DesktopIconApplier.Apply(folder, Svg, out error);
            Check(ok, "Apply over ANSI desktop.ini succeeds: " + (error ?? ""));
            string content = File.ReadAllText(ini);
            Check(content.IndexOf("ConfirmFileOp=0", StringComparison.Ordinal) >= 0 && content.IndexOf("IconResource=", StringComparison.OrdinalIgnoreCase) >= 0, "ANSI desktop.ini kept and icon added");
            Check((File.GetAttributes(folder) & FileAttributes.ReadOnly) == FileAttributes.ReadOnly, "folder marked ReadOnly (ANSI case)");
            ok = DesktopIconApplier.Restore(folder, out error);
            Check(ok, "Restore over ANSI desktop.ini succeeds: " + (error ?? ""));
            byte[] restored = File.Exists(ini) ? File.ReadAllBytes(ini) : new byte[0];
            bool same = restored.Length == original.Length;
            if (same) for (int i = 0; i < original.Length; i++) if (restored[i] != original[i]) { same = false; break; }
            Check(same, "ANSI desktop.ini restored byte-for-byte");
        }

        private static void TestDoubleApplyAndRestore(string root)
        {
            Console.WriteLine("Double apply then restore");
            string folder = Path.Combine(root, "folder_d");
            Directory.CreateDirectory(folder);
            FileAttributes orig = File.GetAttributes(folder);
            string error;
            Check(DesktopIconApplier.Apply(folder, Svg, out error), "first Apply succeeds");
            string original = "{\"a\":1}";
            string svg2 = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect x=\"1\" y=\"1\" width=\"8\" height=\"8\" fill=\"#f00\"/></svg>";
            Check(DesktopIconApplier.Apply(folder, svg2, out error), "second Apply succeeds");
            string icoPath = DesktopIconApplier.GetIcoFile(folder);
            string content = File.ReadAllText(Path.Combine(folder, "desktop.ini"));
            Check(content.IndexOf("IconResource=" + icoPath + ",0", StringComparison.OrdinalIgnoreCase) >= 0, "second Apply keeps single IconResource");
            int occurrences = 0;
            int idx = 0;
            while ((idx = content.IndexOf("IconResource=", idx, StringComparison.OrdinalIgnoreCase)) >= 0) { occurrences++; idx += 5; }
            Check(occurrences == 1, "IconResource appears exactly once");
            Check(CustomIcons.ReadSvg(folder) == svg2.Trim(), "SVG file updated to the latest content");
            Check(DesktopIconApplier.Restore(folder, out error), "Restore after double apply succeeds");
            Check(!File.Exists(Path.Combine(folder, "desktop.ini")), "desktop.ini removed after double apply restore");
            Check(File.GetAttributes(folder) == orig, "folder attrs restored after double apply");
        }

        private static void TestShortcut(string root)
        {
            Console.WriteLine("Shortcut (.lnk) icon apply/restore");
            string target = Path.Combine(root, "target_folder");
            Directory.CreateDirectory(target);
            string lnk = Path.Combine(root, "link.lnk");
            CreateShortcut(lnk, target);
            Check(File.Exists(lnk), "test shortcut created");
            string resolved = ShortcutResolver.ResolveFolder(lnk);
            Check(resolved != null && string.Equals(Path.GetFullPath(target), resolved, StringComparison.OrdinalIgnoreCase), "ResolveFolder resolves target folder");

            string origLoc0;
            int origIndex0;
            ShortcutResolver.TryGetIconLocation(lnk, out origLoc0, out origIndex0);
            Check(string.IsNullOrEmpty(origLoc0), "fresh shortcut has empty icon location");

            string error;
            bool ok = DesktopIconApplier.Apply(lnk, Svg, out error);
            Check(ok, "Apply to folder shortcut succeeds: " + (error ?? ""));
            string loc;
            int index;
            bool got = ShortcutResolver.TryGetIconLocation(lnk, out loc, out index);
            string icoPath = DesktopIconApplier.GetIcoFile(lnk);
            Check(got && string.Equals(loc, icoPath, StringComparison.OrdinalIgnoreCase) && index == 0, "shortcut IconLocation points at our ico, index 0");
            Check(File.Exists(icoPath), "shortcut ico written");
            Check(CustomIcons.HasCustomIcon(lnk), "custom SVG keyed by .lnk path");
            Check(Directory.Exists(target) && Directory.GetFileSystemEntries(target).Length == 0, "target folder untouched");
            Check(ShortcutResolver.ResolveFolder(lnk) == Path.GetFullPath(target), "shortcut still resolves to target folder");

            ok = DesktopIconApplier.Restore(lnk, out error);
            Check(ok, "Restore shortcut succeeds: " + (error ?? ""));
            got = ShortcutResolver.TryGetIconLocation(lnk, out loc, out index);
            Check(got && !string.Equals(loc, icoPath, StringComparison.OrdinalIgnoreCase), "shortcut icon location restored");
            Check(!CustomIcons.HasCustomIcon(lnk) && !File.Exists(icoPath), "shortcut custom svg/ico removed");
            Check(ShortcutResolver.ResolveFolder(lnk) == Path.GetFullPath(target), "shortcut target preserved after icon round-trip");

            // shortcut to a file must not resolve as a folder
            string fileTarget = Path.Combine(root, "target.txt");
            File.WriteAllText(fileTarget, "hello");
            string fileLnk = Path.Combine(root, "filelink.lnk");
            CreateShortcut(fileLnk, fileTarget);
            Check(ShortcutResolver.ResolveFolder(fileLnk) == null, "shortcut to a file does not resolve as folder");
        }

        private static void TestInvalidTargets(string root)
        {
            Console.WriteLine("Invalid targets");
            string file = Path.Combine(root, "plain.txt");
            File.WriteAllText(file, "x");
            string error;
            Check(!DesktopIconApplier.Apply(file, Svg, out error) && !string.IsNullOrEmpty(error), "Apply rejects a plain file");
            string missing = Path.Combine(root, "does_not_exist");
            Check(!DesktopIconApplier.Apply(missing, Svg, out error), "Apply rejects a missing path");
            string folder = Path.Combine(root, "never_customized");
            Directory.CreateDirectory(folder);
            Check(DesktopIconApplier.Restore(folder, out error), "Restore on never-customized folder succeeds silently");
            Check(Directory.GetFileSystemEntries(folder).Length == 0, "never-customized folder stays empty");
        }
    }
}
