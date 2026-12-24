using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>Per-user settings stored in HKCU; nothing is written outside HKCU.</summary>
    internal static class AppSettings
    {
        private const string SettingsKey = @"Software\DesktopTurntable";
        private const string EnabledValue = "Enabled";
        private const string EffectValue = "BackdropEffect";
        private const string PreferredBrowserValue = "PreferredBrowser";
        private const string SpaceEnabledValue = "WheelSpaceEnabled";
        private const string ShortcutArrowsValue = "HideShortcutArrows";
        private const string CheckUpdatesValue = "CheckUpdatesOnStartup";
        private const string AutoUpdateValue = "AutoUpdate";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "DesktopTurntable";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key == null) return true;
                    object value = key.GetValue(EnabledValue);
                    if (value is int) return (int)value != 0;
                }
            }
            catch { }
            return true;
        }

        public static void SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(EnabledValue, enabled ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { AppLog.Error("Save enabled setting failed", ex); }
        }

        public static string GetBackdropEffect()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key != null)
                    {
                        string value = key.GetValue(EffectValue) as string;
                        if (!string.IsNullOrEmpty(value)) return value;
                    }
                }
            }
            catch { }
            return BackdropEffectRegistry.DefaultId;
        }

        public static void SetBackdropEffect(string effectId)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(EffectValue, effectId ?? "", RegistryValueKind.String);
                }
            }
            catch (Exception ex) { AppLog.Error("Save backdrop effect failed", ex); }
        }

        /// <summary>Full path of the browser chosen for web-address pins; empty means the Windows default browser.</summary>
        public static string GetPreferredBrowser()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key != null)
                    {
                        string value = key.GetValue(PreferredBrowserValue) as string;
                        if (!string.IsNullOrEmpty(value)) return value.Trim();
                    }
                }
            }
            catch { }
            return "";
        }

        public static void SetPreferredBrowser(string browserPath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null)
                    {
                        string value = (browserPath ?? "").Trim();
                        if (value.Length == 0)
                        {
                            if (key.GetValue(PreferredBrowserValue) != null) key.DeleteValue(PreferredBrowserValue, false);
                        }
                        else key.SetValue(PreferredBrowserValue, value, RegistryValueKind.String);
                    }
                }
            }
            catch (Exception ex) { AppLog.Error("Save preferred browser setting failed", ex); }
        }

        /// <summary>Whether long-pressing blank desktop enters the wheel space (default on).</summary>
        public static bool IsSpaceEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key == null) return true;
                    object value = key.GetValue(SpaceEnabledValue);
                    if (value is int) return (int)value != 0;
                }
            }
            catch { }
            return true;
        }

        public static void SetSpaceEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(SpaceEnabledValue, enabled ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { AppLog.Error("Save wheel space setting failed", ex); }
        }

        /// <summary>Whether shortcut overlay arrows should be hidden (default off).</summary>
        public static bool IsShortcutArrowsHidden()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key == null) return false;
                    object value = key.GetValue(ShortcutArrowsValue);
                    if (value is int) return (int)value != 0;
                }
            }
            catch { }
            return false;
        }

        public static void SetShortcutArrowsHidden(bool hidden)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(ShortcutArrowsValue, hidden ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { AppLog.Error("Save shortcut arrow setting failed", ex); }
        }

        /// <summary>Check GitHub releases when the app starts and remind the user (default on).</summary>
        public static bool IsCheckUpdatesOnStartup()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key == null) return true;
                    object value = key.GetValue(CheckUpdatesValue);
                    if (value is int) return (int)value != 0;
                }
            }
            catch { }
            return true;
        }

        public static void SetCheckUpdatesOnStartup(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(CheckUpdatesValue, enabled ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { AppLog.Error("Save update-check setting failed", ex); }
        }

        /// <summary>When a new app version is found at startup, download and install automatically. Plugin updates are never automatic.</summary>
        public static bool IsAutoUpdate()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key == null) return false;
                    object value = key.GetValue(AutoUpdateValue);
                    if (value is int) return (int)value != 0;
                }
            }
            catch { }
            return false;
        }

        public static void SetAutoUpdate(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(AutoUpdateValue, enabled ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { AppLog.Error("Save auto-update setting failed", ex); }
        }

        public static bool IsAutoStart()
        {
            try
            {
                string expected = "\"" + Application.ExecutablePath + "\"";
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (key == null) return false;
                    object value = key.GetValue(RunValue);
                    string existing = value as string;
                    return existing != null && string.Equals(existing.Trim(), expected, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }
            return false;
        }

        public static void SetAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return;
                    if (enabled)
                        key.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                    else if (key.GetValue(RunValue) != null)
                        key.DeleteValue(RunValue, false);
                }
            }
            catch (Exception ex) { AppLog.Error("Save auto-start setting failed", ex); }
        }
    }
}
