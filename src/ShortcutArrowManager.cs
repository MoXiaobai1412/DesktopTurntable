using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>Outcome of writing/unwriting the shell shortcut-arrow overlay setting.</summary>
    internal sealed class ShortcutArrowApplyResult
    {
        public bool Success;
        public bool RestartAttempted;
        public bool RestartSucceeded;
        public string Message;
    }

    /// <summary>
    /// Hides (or restores) the small arrow that Explorer paints on every shortcut icon.
    /// It works per user by pointing Explorer's Shell Icons "29" overlay at a fully
    /// transparent multi-size .ico. The value that existed before is backed up in HKCU
    /// so turning the feature off restores the user's previous state. No admin rights needed.
    /// </summary>
    internal static class ShortcutArrowManager
    {
        internal const string ShellIconsKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons";
        internal const string ShellIconValueName = "29";
        private const string SettingsKey = @"Software\DesktopTurntable";
        private const string BackupSubKeyName = "ShortcutArrowBackup";
        private const string BackupExistedValue = "Existed";
        private const string BackupOriginalValue = "Original";
        private const int SHCNE_ASSOCCHANGED = 0x08000000;

        private static readonly object SyncRoot = new object();

#if TESTHOOKS
        internal static string ShellIconsKeyOverride;
        internal static string BackupKeyOverride;
        internal static string IconFileOverride;
        internal static Func<bool> RestartOverride;
#endif

        private static string ShellKeyPath
        {
            get
            {
#if TESTHOOKS
                if (!string.IsNullOrEmpty(ShellIconsKeyOverride)) return ShellIconsKeyOverride;
#endif
                return ShellIconsKey;
            }
        }

        private static string BackupKeyPath
        {
            get
            {
#if TESTHOOKS
                if (!string.IsNullOrEmpty(BackupKeyOverride)) return BackupKeyOverride;
#endif
                return SettingsKey + "\\" + BackupSubKeyName;
            }
        }

        /// <summary>Absolute path of the transparent icon we point Explorer at.</summary>
        public static string TransparentIconPath
        {
            get
            {
#if TESTHOOKS
                if (!string.IsNullOrEmpty(IconFileOverride)) return IconFileOverride;
#endif
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTurntable", "no-shortcut-arrow.ico");
            }
        }

        /// <summary>Whether Shell Icons "29" currently points at our transparent icon.</summary>
        public static bool IsActive()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ShellKeyPath))
                {
                    if (key == null) return false;
                    string value = key.GetValue(ShellIconValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    return value != null && PathsEqual(value, TransparentIconPath);
                }
            }
            catch { return false; }
        }

        /// <summary>
        /// Applies (hide=true) or removes (hide=false) the transparent overlay setting.
        /// When restartExplorer is true it restarts explorer.exe so desktop icons refresh immediately.
        /// </summary>
        public static ShortcutArrowApplyResult Apply(bool hide, bool restartExplorer)
        {
            lock (SyncRoot)
            {
                ShortcutArrowApplyResult result = new ShortcutArrowApplyResult();
                try
                {
                    if (hide) ApplyHide();
                    else ApplyShow();
                }
                catch (Exception ex)
                {
                    AppLog.Error("Apply shortcut arrow setting failed", ex);
                    result.Success = false;
                    result.Message = "应用快捷方式小箭头设置失败：" + ex.Message;
                    return result;
                }

                NotifyShell();
                result.Success = true;
                if (restartExplorer)
                {
                    result.RestartAttempted = true;
                    result.RestartSucceeded = RestartExplorer();
                }
                if (result.RestartAttempted && !result.RestartSucceeded)
                {
                    result.Message = hide
                        ? "隐藏设置已写入，但自动重启资源管理器失败；请手动重启资源管理器或注销后生效。"
                        : "已恢复原来的系统设置，但自动重启资源管理器失败；请手动重启资源管理器或注销后生效。";
                }
                else
                {
                    result.Message = hide
                        ? "已隐藏快捷方式小箭头，桌面与转盘同步生效。"
                        : "已恢复快捷方式小箭头。";
                }
                return result;
            }
        }

        private static void ApplyHide()
        {
            string iconPath = EnsureTransparentIcon();
            if (string.IsNullOrEmpty(iconPath)) throw new IOException("无法生成透明图标文件。");

            using (RegistryKey shell = Registry.CurrentUser.CreateSubKey(ShellKeyPath))
            {
                if (shell == null) throw new IOException("无法打开系统的 Shell Icons 设置。");
                object currentValue;
                RegistryValueKind currentKind;
                bool existed = TryReadRaw(shell, ShellIconValueName, out currentValue, out currentKind);
                bool alreadyOurs = existed && currentValue is string && PathsEqual((string)currentValue, iconPath);

                using (RegistryKey backup = Registry.CurrentUser.CreateSubKey(BackupKeyPath))
                {
                    if (backup == null) throw new IOException("无法保存原有图标设置。");
                    if (backup.GetValue(BackupExistedValue) == null)
                    {
                        // Remember exactly what was there before the first time we hide the arrows.
                        // If the value already pointed at our icon (e.g. the backup was deleted),
                        // record "did not exist" so turning the feature off removes our value.
                        if (existed && !alreadyOurs)
                        {
                            backup.SetValue(BackupExistedValue, 1, RegistryValueKind.DWord);
                            backup.SetValue(BackupOriginalValue, currentValue, currentKind);
                        }
                        else
                        {
                            backup.SetValue(BackupExistedValue, 0, RegistryValueKind.DWord);
                        }
                    }
                }

                shell.SetValue(ShellIconValueName, iconPath, RegistryValueKind.String);
                string written = shell.GetValue(ShellIconValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                if (written == null || !PathsEqual(written, iconPath))
                    throw new IOException("写入系统图标设置后校验失败。");
            }
        }

        private static void ApplyShow()
        {
            bool hadBackup;
            using (RegistryKey backup = Registry.CurrentUser.OpenSubKey(BackupKeyPath, false))
            {
                hadBackup = backup != null && backup.GetValue(BackupExistedValue) != null;
            }

            if (hadBackup)
            {
                using (RegistryKey backup = Registry.CurrentUser.OpenSubKey(BackupKeyPath, false))
                using (RegistryKey shell = Registry.CurrentUser.OpenSubKey(ShellKeyPath, true))
                {
                    if (shell != null && backup != null)
                    {
                        int existed = 0;
                        object rawExisted = backup.GetValue(BackupExistedValue);
                        if (rawExisted is int) existed = (int)rawExisted;
                        bool restored = false;
                        if (existed != 0)
                        {
                            object original;
                            RegistryValueKind kind;
                            if (TryReadRaw(backup, BackupOriginalValue, out original, out kind))
                            {
                                shell.SetValue(ShellIconValueName, original, kind);
                                restored = true;
                            }
                        }
                        if (!restored)
                        {
                            try { shell.DeleteValue(ShellIconValueName, false); } catch { }
                        }
                    }
                }
                try { Registry.CurrentUser.DeleteSubKeyTree(BackupKeyPath, false); } catch { }
                return;
            }

            // No backup: only remove the value if it is the transparent icon we wrote.
            // Never touch an unrelated tweak the user made with another tool.
            using (RegistryKey shell = Registry.CurrentUser.OpenSubKey(ShellKeyPath, true))
            {
                if (shell == null) return;
                string current = shell.GetValue(ShellIconValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                if (current != null && PathsEqual(current, TransparentIconPath))
                    shell.DeleteValue(ShellIconValueName, false);
            }
        }

        private static bool TryReadRaw(RegistryKey key, string name, out object value, out RegistryValueKind kind)
        {
            value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value == null)
            {
                kind = RegistryValueKind.Unknown;
                return false;
            }
            kind = key.GetValueKind(name);
            return true;
        }

        private static bool PathsEqual(string a, string b)
        {
            if (a == null || b == null) return false;
            try
            {
                string left = ExpandIconPath(a);
                string right = ExpandIconPath(b);
                return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static string ExpandIconPath(string value)
        {
            string expanded = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
            try { return Path.GetFullPath(expanded); }
            catch { return expanded; }
        }

        /// <summary>Creates the fully transparent multi-resolution icon if it is missing.</summary>
        public static string EnsureTransparentIcon()
        {
            lock (SyncRoot)
            {
                string path = TransparentIconPath;
                try
                {
                    if (File.Exists(path) && new FileInfo(path).Length > 0) return path;
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllBytes(tmp, BuildTransparentIconBytes());
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    return path;
                }
                catch (Exception ex)
                {
                    AppLog.Error("Create transparent shortcut overlay icon failed", ex);
                    return null;
                }
            }
        }

        /// <summary>
        /// Builds an ICO containing fully transparent images at the common shell sizes.
        /// 16..128 px are 32-bit DIBs with a solid AND mask; 256 px is PNG compressed.
        /// </summary>
        internal static byte[] BuildTransparentIconBytes()
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            byte[][] images = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                images[i] = sizes[i] >= 256 ? BuildTransparentPng(sizes[i]) : BuildTransparentDib(sizes[i]);
            }

            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write((ushort)0);
                w.Write((ushort)1);
                w.Write((ushort)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((ushort)1);
                    w.Write((ushort)32);
                    w.Write((uint)images[i].Length);
                    w.Write((uint)offset);
                    offset += images[i].Length;
                }
                for (int i = 0; i < images.Length; i++) w.Write(images[i]);
                w.Flush();
                return ms.ToArray();
            }
        }

        private static byte[] BuildTransparentDib(int size)
        {
            int xorSize = size * size * 4;
            int maskStride = ((size + 31) / 32) * 4;
            int maskSize = maskStride * size;
            byte[] mask = new byte[maskSize];
            for (int i = 0; i < mask.Length; i++) mask[i] = 0xFF;

            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write((uint)40);
                w.Write(size);
                w.Write(size * 2);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write((uint)0);
                w.Write((uint)(xorSize + maskSize));
                w.Write((uint)0);
                w.Write((uint)0);
                w.Write((uint)0);
                w.Write((uint)0);
                w.Write(new byte[xorSize]);
                w.Write(mask);
                w.Flush();
                return ms.ToArray();
            }
        }

        private static byte[] BuildTransparentPng(int size)
        {
            using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        private static void NotifyShell()
        {
            try { SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero); }
            catch { }
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        /// <summary>
        /// Restarts explorer.exe so desktop icons reload their overlay immediately. Explorer is
        /// usually auto-restarted by Windows; if it is not, we start it ourselves.
        /// </summary>
        public static bool RestartExplorer()
        {
#if TESTHOOKS
            if (RestartOverride != null) return RestartOverride();
#endif
            try
            {
                IntPtr before = FindWindow("Shell_TrayWnd", null);
                Process[] processes = Process.GetProcessesByName("explorer");
                int killed = 0;
                for (int i = 0; i < processes.Length; i++)
                {
                    try
                    {
                        if (!processes[i].HasExited)
                        {
                            processes[i].Kill();
                            killed++;
                        }
                    }
                    catch (Exception ex) { AppLog.Error("Stop explorer failed", ex); }
                    finally { processes[i].Dispose(); }
                }
                if (killed == 0) return false;

                bool appeared = WaitForNewShell(before, 5000);
                if (!appeared)
                {
                    string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                    try { Process.Start(new ProcessStartInfo { FileName = explorer, UseShellExecute = true }); }
                    catch (Exception ex) { AppLog.Error("Start explorer failed", ex); return false; }
                    appeared = WaitForNewShell(before, 6000);
                }
                return appeared;
            }
            catch (Exception ex)
            {
                AppLog.Error("Restart explorer failed", ex);
                return false;
            }
        }

        private static bool WaitForNewShell(IntPtr oldTray, int timeoutMs)
        {
            int deadline = Environment.TickCount + timeoutMs;
            while (Environment.TickCount < deadline)
            {
                Thread.Sleep(150);
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero && tray != oldTray) return true;
            }
            return false;
        }
    }
}
