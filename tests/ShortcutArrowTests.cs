using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>
    /// Tests for the shortcut-arrow switch. Registry writes only go to a throwaway HKCU test key,
    /// and Explorer restarts are replaced by a stub, so running this file never changes the real desktop.
    /// </summary>
    internal static class ShortcutArrowTests
    {
        private static int _passed;
        private static int _failed;

        private static void Check(bool condition, string name)
        {
            if (condition) { _passed++; Console.WriteLine("  PASS " + name); }
            else { _failed++; Console.WriteLine("  FAIL " + name); }
        }

        private static string ReadString(RegistryKey key, string name)
        {
            object value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return value as string;
        }

        private static bool KeyExists(string path)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path))
                return key != null;
        }

        private static bool IsAlphaZero(Icon icon)
        {
            using (Bitmap bmp = icon.ToBitmap())
            {
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                        if (bmp.GetPixel(x, y).A != 0) return false;
                return true;
            }
        }

        private static void ValidateIcon(string path)
        {
            Check(File.Exists(path) && new FileInfo(path).Length > 100, "transparent icon file was created");
            byte[] bytes = File.ReadAllBytes(path);
            int count = BitConverter.ToUInt16(bytes, 4);
            Check(BitConverter.ToUInt16(bytes, 2) == 1 && count == 7, "ICO header lists all seven sizes");
            bool entriesOk = true;
            int pngOffset = -1;
            int pngLength = 0;
            for (int i = 0; i < count; i++)
            {
                int p = 6 + i * 16;
                int length = BitConverter.ToInt32(bytes, p + 8);
                int offset = BitConverter.ToInt32(bytes, p + 12);
                if (length <= 0 || offset < 6 + 16 * count || offset + length > bytes.Length) entriesOk = false;
                // In an ICO directory a width/height byte of 0 stands for 256 pixels.
                if (bytes[p] == 0 && bytes[p + 1] == 0) { pngOffset = offset; pngLength = length; }
            }
            Check(entriesOk, "every ICO directory entry stays within the file");
            byte[] png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            bool pngOk = pngOffset >= 0 && pngLength >= png.Length && pngOffset + png.Length <= bytes.Length;
            for (int i = 0; pngOk && i < png.Length; i++) pngOk = bytes[pngOffset + i] == png[i];
            Check(pngOk, "256px entry is a PNG image");
            int[] sizes = new int[] { 16, 32, 48 };
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Icon icon = new Icon(path, sizes[i], sizes[i]))
                    Check(icon.Width == sizes[i] && IsAlphaZero(icon), sizes[i] + "px transparent icon is fully transparent");
            }
        }

        private static void TestRegistryApplyRestore(string keyBase, string iconPath)
        {
            Console.WriteLine("[registry] hide -> restore an existing user value");
            string shell = keyBase + "\\Shell Icons";
            string backup = keyBase + "\\Backup";
            string original = "C:\\Windows\\System32\\shell32.dll,3";
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(shell))
            {
                key.SetValue("29", original, RegistryValueKind.String);
                key.SetValue("30", "keep-me", RegistryValueKind.String);
            }
            ShortcutArrowApplyResult r = ShortcutArrowManager.Apply(true, false);
            Check(r.Success && r.Message.IndexOf("已隐藏") >= 0, "Apply(hide) reports success");
            Check(ShortcutArrowManager.IsActive(), "Shell Icons 29 points at our transparent icon");
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell))
            {
                Check(string.Equals(ReadString(key, "29"), iconPath, StringComparison.OrdinalIgnoreCase), "29 value equals the icon path");
                Check(ReadString(key, "30") == "keep-me", "unrelated Shell Icons value 30 is untouched");
            }
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(backup))
            {
                Check(key != null && Convert.ToInt32(key.GetValue("Existed")) == 1, "backup records that value 29 existed");
                Check(key != null && (key.GetValue("Original") as string) == original, "backup stores the exact original value");
            }
            // Hiding twice must not overwrite the saved original with our own transparent icon.
            r = ShortcutArrowManager.Apply(true, false);
            Check(r.Success && ShortcutArrowManager.IsActive(), "applying hide twice is idempotent");
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(backup))
                Check((key.GetValue("Original") as string) == original, "second hide keeps the original backup");
            r = ShortcutArrowManager.Apply(false, false);
            Check(r.Success && !ShortcutArrowManager.IsActive(), "Apply(show) turns the setting back off");
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell))
            {
                Check(string.Equals(ReadString(key, "29"), original, StringComparison.OrdinalIgnoreCase), "original value 29 restored exactly");
                Check(ReadString(key, "30") == "keep-me", "unrelated value 30 survives restore");
            }
            Check(!KeyExists(backup), "backup key was removed after restore");
        }

        private static void TestAbsentValue(string keyBase)
        {
            Console.WriteLine("[registry] hide when value 29 did not exist");
            string shell = keyBase + "\\Shell Icons";
            string backup = keyBase + "\\Backup";
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell, true))
                if (key != null) key.DeleteValue("29", false);
            ShortcutArrowApplyResult r = ShortcutArrowManager.Apply(true, false);
            Check(r.Success && ShortcutArrowManager.IsActive(), "hide creates value 29");
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(backup))
                Check(key != null && Convert.ToInt32(key.GetValue("Existed")) == 0, "backup records that value 29 was absent");
            r = ShortcutArrowManager.Apply(false, false);
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell))
                Check(r.Success && key.GetValue("29", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null, "restore removes the value that was absent before");
            Check(!KeyExists(backup), "backup cleared after restoring absence");
        }

        private static void TestNoBackupAndForeignValue(string keyBase, string iconPath)
        {
            Console.WriteLine("[registry] no backup / foreign tweak safety");
            string shell = keyBase + "\\Shell Icons";
            string backup = keyBase + "\\Backup";
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell, true))
                key.DeleteValue("29", false);
            ShortcutArrowManager.Apply(true, false);
            Registry.CurrentUser.DeleteSubKeyTree(backup, false);
            ShortcutArrowManager.Apply(false, false);
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell))
                Check(key.GetValue("29", null) == null, "restore without backup removes our own transparent icon");
            const string foreign = "D:\\SomeOtherTweak\\arrow.ico";
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell, true))
                key.SetValue("29", foreign, RegistryValueKind.String);
            ShortcutArrowApplyResult r = ShortcutArrowManager.Apply(false, false);
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell))
                Check(r.Success && ReadString(key, "29") == foreign, "show never removes a foreign value 29");
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(shell, true))
                key.DeleteValue("29", false);
        }

        private static void TestRestartHook(string keyBase, string iconPath)
        {
            Console.WriteLine("[registry] explorer restart outcome reporting");
            int restarts = 0;
            ShortcutArrowManager.RestartOverride = delegate { restarts++; return true; };
            ShortcutArrowApplyResult r = ShortcutArrowManager.Apply(true, true);
            Check(r.Success && r.RestartAttempted && r.RestartSucceeded && restarts == 1, "successful restart is reported and called once");
            ShortcutArrowManager.RestartOverride = delegate { restarts++; return false; };
            r = ShortcutArrowManager.Apply(true, true);
            Check(r.Success && r.RestartAttempted && !r.RestartSucceeded && r.Message.IndexOf("手动重启") >= 0, "failed restart keeps the applied setting and asks for a manual restart");
            ShortcutArrowManager.RestartOverride = null;
            ShortcutArrowManager.Apply(false, false);
        }

        private static void TestHiddenWheelIcon(string iconPath)
        {
            Console.WriteLine("[wheel] shortcut icon without overlay when arrows are hidden");
            string dir = Path.Combine(Path.GetTempPath(), "dt_arrow_link_" + Guid.NewGuid().ToString("N"));
            string link = Path.Combine(dir, "测试快捷方式.lnk");
            Directory.CreateDirectory(dir);
            try
            {
                string target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "notepad.exe");
                object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                object shortcut = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
                shortcut.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
                shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);

                ShortcutArrowState.Hidden = false;
                Bitmap arrowed = IconExtractor.ExtractIconForPath(link, 64);
                ShortcutArrowState.Hidden = true;
                Bitmap clean = null;
                try { clean = IconExtractor.ExtractIconForPath(link, 64); }
                finally { ShortcutArrowState.Hidden = false; }
                Check(arrowed != null && clean != null, "both regular and clean icons load for the .lnk");
                if (arrowed != null && clean != null)
                {
                    Check(arrowed.Width == clean.Width && arrowed.Height == clean.Height, "clean icon has the same requested size");
                    int diff = 0;
                    int cleanTransparent = 0;
                    int cornerTotal = 0;
                    int corner = Math.Max(8, clean.Width / 3);
                    for (int y = 0; y < clean.Height; y++)
                        for (int x = 0; x < clean.Width; x++)
                        {
                            Color a = arrowed.GetPixel(x, y);
                            Color b = clean.GetPixel(x, y);
                            if (a.A != b.A || a.R != b.R || a.G != b.G || a.B != b.B) diff++;
                            if (x < corner && y >= clean.Height - corner) { cornerTotal++; if (b.A < 32) cleanTransparent++; }
                        }
                    Console.WriteLine("    differing pixels=" + diff + ", transparent clean pixels in bottom-left corner=" + cleanTransparent + "/" + cornerTotal);
                    Check(diff > 200, "hidden mode returns a different (un-overlaid) icon for shortcuts");
                }
                if (arrowed != null) arrowed.Dispose();
                if (clean != null) clean.Dispose();
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        public static int Main(string[] args)
        {
            string keyBase = "Software\\DesktopTurntable_ArrowTests_" + Guid.NewGuid().ToString("N");
            string tempDir = Path.Combine(Path.GetTempPath(), "dt_arrow_icon_" + Guid.NewGuid().ToString("N"));
            string iconPath = Path.Combine(tempDir, "no-shortcut-arrow.ico");
            ShortcutArrowManager.ShellIconsKeyOverride = keyBase + "\\Shell Icons";
            ShortcutArrowManager.BackupKeyOverride = keyBase + "\\Backup";
            ShortcutArrowManager.IconFileOverride = iconPath;
            try
            {
                string created = ShortcutArrowManager.EnsureTransparentIcon();
                Check(created == iconPath, "EnsureTransparentIcon uses the target path");
                ValidateIcon(iconPath);

                TestRegistryApplyRestore(keyBase, iconPath);
                TestAbsentValue(keyBase);
                TestNoBackupAndForeignValue(keyBase, iconPath);
                TestRestartHook(keyBase, iconPath);
                TestHiddenWheelIcon(iconPath);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("  FAIL unhandled exception: " + ex);
            }
            finally
            {
                ShortcutArrowManager.ShellIconsKeyOverride = null;
                ShortcutArrowManager.BackupKeyOverride = null;
                ShortcutArrowManager.IconFileOverride = null;
                ShortcutArrowManager.RestartOverride = null;
                try { Registry.CurrentUser.DeleteSubKeyTree(keyBase, false); } catch { }
                try { Directory.Delete(tempDir, true); } catch { }
            }
            Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }
}
