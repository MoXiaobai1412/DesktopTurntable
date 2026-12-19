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
        private const string PinVerbKey = "DesktopTurntablePinSpace";

        public static void Register()
        {
            try
            {
                string exe = Application.ExecutablePath;
                string changeIcon = "\"" + exe + "\" --change-icon \"%1\"";
                string pinSpace = "\"" + exe + "\" --pin-space \"%1\"";
                RegisterVerb(@"Software\Classes\Directory\shell\" + VerbKey, exe, "更改图标", changeIcon);
                RegisterVerb(@"Software\Classes\lnkfile\shell\" + VerbKey, exe, "更改图标", changeIcon);
                // "固定到转盘": folders, shortcuts, every file type and internet shortcuts.
                RegisterVerb(@"Software\Classes\Directory\shell\" + PinVerbKey, exe, "固定到转盘", pinSpace);
                RegisterVerb(@"Software\Classes\lnkfile\shell\" + PinVerbKey, exe, "固定到转盘", pinSpace);
                RegisterVerb(@"Software\Classes\*\shell\" + PinVerbKey, exe, "固定到转盘", pinSpace);
                RegisterVerb(@"Software\Classes\InternetShortcut\shell\" + PinVerbKey, exe, "固定到转盘", pinSpace);
            }
            catch (Exception ex)
            {
                AppLog.Error("Register shell integration failed", ex);
            }
        }

        private static void RegisterVerb(string subKey, string exe, string label, string commandLine)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKey))
            {
                if (key == null) return;
                key.SetValue("", label, RegistryValueKind.String);
                key.SetValue("Icon", "\"" + exe + "\",0", RegistryValueKind.String);
                using (RegistryKey command = key.CreateSubKey("command"))
                {
                    if (command != null)
                        command.SetValue("", commandLine, RegistryValueKind.String);
                }
            }
        }
    }
}
