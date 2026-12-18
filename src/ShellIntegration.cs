using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>
    /// Registers the "更改图标" verb on desktop folders and .lnk shortcuts under HKCU, so
    /// right-clicking a folder (or folder shortcut) offers a way to set a custom SVG icon.
    /// No elevation is needed and nothing outside the current user is modified.
    /// </summary>
    internal static class ShellIntegration
    {
        private const string VerbKey = "DesktopTurntableChangeIcon";

        public static void Register()
        {
            try
            {
                string exe = Application.ExecutablePath;
                RegisterVerb(@"Software\Classes\Directory\shell\" + VerbKey, exe);
                RegisterVerb(@"Software\Classes\lnkfile\shell\" + VerbKey, exe);
            }
            catch (Exception ex)
            {
                AppLog.Error("Register shell integration failed", ex);
            }
        }

        private static void RegisterVerb(string subKey, string exe)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKey))
            {
                if (key == null) return;
                key.SetValue("", "更改图标", RegistryValueKind.String);
                key.SetValue("Icon", "\"" + exe + "\",0", RegistryValueKind.String);
                using (RegistryKey command = key.CreateSubKey("command"))
                {
                    if (command != null)
                        command.SetValue("", "\"" + exe + "\" --change-icon \"%1\"", RegistryValueKind.String);
                }
            }
        }
    }
}
