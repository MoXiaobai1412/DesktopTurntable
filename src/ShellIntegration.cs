using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>
    /// Registers the "更改图标" and "固定到转盘" verbs on folders and .lnk shortcuts under HKCU.
    /// Only the two well-established classes (Directory and lnkfile) are touched; the verbs carry
    /// no Icon value so Explorer never has to load an icon from our executable while building a
    /// context menu. Older versions also registered a wildcard "*" verb and an InternetShortcut
    /// verb; those are removed here to avoid Explorer's file context menu hanging.
    /// </summary>
    internal static class ShellIntegration
    {
        private const string VerbKey = "DesktopTurntableChangeIcon";
        private const string PinVerbKey = "DesktopTurntablePinSpace";

        public static void Register()
        {
            try
            {
                string exe = Application.ExecutablePath;
                string changeIcon = "\"" + exe + "\" --change-icon \"%1\"";
                string pinSpace = "\"" + exe + "\" --pin-space \"%1\"";
                CleanupLegacyVerbs();
                RegisterVerb(@"Software\Classes\Directory\shell\" + VerbKey, "更改图标", changeIcon);
                RegisterVerb(@"Software\Classes\lnkfile\shell\" + VerbKey, "更改图标", changeIcon);
                RegisterVerb(@"Software\Classes\Directory\shell\" + PinVerbKey, "固定到转盘", pinSpace);
                RegisterVerb(@"Software\Classes\lnkfile\shell\" + PinVerbKey, "固定到转盘", pinSpace);
                RemoveIconValue(@"Software\Classes\Directory\shell\" + VerbKey);
                RemoveIconValue(@"Software\Classes\lnkfile\shell\" + VerbKey);
                RemoveIconValue(@"Software\Classes\Directory\shell\" + PinVerbKey);
                RemoveIconValue(@"Software\Classes\lnkfile\shell\" + PinVerbKey);
            }
            catch (Exception ex)
            {
                AppLog.Error("Register shell integration failed", ex);
            }
        }

        private static void RegisterVerb(string subKey, string label, string commandLine)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKey))
            {
                if (key == null) return;
                key.SetValue("", label, RegistryValueKind.String);
                using (RegistryKey command = key.CreateSubKey("command"))
                {
                    if (command != null)
                        command.SetValue("", commandLine, RegistryValueKind.String);
                }
            }
        }

        private static void RemoveIconValue(string subKey)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKey, true))
            {
                if (key != null) key.DeleteValue("Icon", false);
            }
        }

        /// <summary>Removes the broad file-class verbs added by earlier versions.</summary>
        private static void CleanupLegacyVerbs()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\*\shell\" + PinVerbKey, false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\InternetShortcut\shell\" + PinVerbKey, false); } catch { }
            try
            {
                using (RegistryKey shell = Registry.CurrentUser.OpenSubKey(@"Software\Classes\InternetShortcut\shell", false))
                {
                    if (shell != null && shell.SubKeyCount == 0 && shell.ValueCount == 0)
                        Registry.CurrentUser.DeleteSubKey(@"Software\Classes\InternetShortcut\shell", false);
                }
                using (RegistryKey cls = Registry.CurrentUser.OpenSubKey(@"Software\Classes\InternetShortcut", false))
                {
                    if (cls != null && cls.SubKeyCount == 0 && cls.ValueCount == 0)
                        Registry.CurrentUser.DeleteSubKey(@"Software\Classes\InternetShortcut", false);
                }
            }
            catch { }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\*\shell\" + VerbKey, false))
                {
                    if (key != null) Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\*\shell\" + VerbKey, false);
                }
            }
            catch { }
        }
    }
}
