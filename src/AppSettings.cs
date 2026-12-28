using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>Per-user settings stored in HKCU; nothing is written outside HKCU.</summary>
    public static class AppSettings
    {
        private const string SettingsKey = @"Software\DesktopTurntable";
        private const string EnabledValue = "Enabled";
        private const string EffectValue = "BackdropEffect";
        private const string PreferredBrowserValue = "PreferredBrowser";
        private const string SpaceEnabledValue = "WheelSpaceEnabled";
        private const string ShortcutArrowsValue = "HideShortcutArrows";
        private const string CheckUpdatesValue = "CheckUpdatesOnStartup";
        private const string AutoUpdateValue = "AutoUpdate";
        private const string PressDelayValue = "PressDelayMs";
        private const string AdvancedSpaceValue = "AdvancedSpaceMode";
        private const string GameModeValue = "GameMode";
        private const string BackdropOpacityValue = "BackdropOpacity";
        private const string BackdropBrightnessValue = "BackdropBrightness";
        private const string BackdropFadeInValue = "BackdropFadeInMs";
        private const string BackdropFadeOutValue = "BackdropFadeOutMs";
        private const string BackdropBlurValue = "BackdropBlur";
        private const string BackdropBlurEnabledValue = "BackdropBlurEnabled";
        private const string WheelIconShapeValue = "WheelIconShape";
        private const string WheelShowLabelsValue = "WheelShowLabels";
        private const string WheelLabelModeValue = "WheelLabelMode";
        private const string WheelSizeValue = "WheelSizePercent";
        private const string WheelRingSpacingValue = "WheelRingSpacingPercent";
        private const string WheelInnerSpacingValue = "WheelInnerSpacingPercent";
        public const int DefaultPressDelayMs = 500;
        public const int MinPressDelayMs = 150;
        public const int MaxPressDelayMs = 2000;
        public const int DefaultBackdropFadeInMs = 260;
        public const int DefaultBackdropFadeOutMs = 260;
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

        public static int GetPanelAppearance()
        {
            int value = ReadInt("PanelAppearance", 0);
            return value >= 0 && value <= 3 ? value : 0;
        }

        public static void SetPanelAppearance(int value)
        {
            if (value >= 0 && value <= 3) WriteValue("PanelAppearance", value, RegistryValueKind.DWord);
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

        /// <summary>Quick grab: while a file is hovered in the open wheel, hold this mouse button and drag it out.</summary>
        public static bool IsQuickGrabEnabled() { return ReadBool("QuickGrabEnabled", true); }
        public static void SetQuickGrabEnabled(bool enabled) { WriteValue("QuickGrabEnabled", enabled ? 1 : 0, RegistryValueKind.DWord); }

        /// <summary>1 = right button, 2 = middle button, 3 = X1 (back), 4 = X2 (forward), 0 = configured keyboard key.</summary>
        public static int GetQuickGrabButton()
        {
            if (GetQuickGrabKey() != 0) return 0;
            return Math.Max(1, Math.Min(4, ReadInt("QuickGrabButton", 1)));
        }
        public static void SetQuickGrabButton(int button)
        {
            WriteValue("QuickGrabButton", Math.Max(1, Math.Min(4, button)), RegistryValueKind.DWord);
            WriteValue("QuickGrabKey", 0, RegistryValueKind.DWord);
            DeleteValue("QuickGrabBinding");
        }
        public static int GetQuickGrabKey() { return Math.Max(0, Math.Min(255, ReadInt("QuickGrabKey", 0))); }
        public static void SetQuickGrabKeyboard(int virtualKey)
        {
            WriteValue("QuickGrabKey", Math.Max(1, Math.Min(255, virtualKey)), RegistryValueKind.DWord);
            DeleteValue("QuickGrabBinding");
        }

        public static bool IsQuickPinEnabled() { return ReadBool("QuickPinEnabled", true); }
        public static void SetQuickPinEnabled(bool enabled) { WriteValue("QuickPinEnabled", enabled ? 1 : 0, RegistryValueKind.DWord); }
        public static string GetQuickPinShortcut()
        {
            string value = "";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                    if (key != null) value = key.GetValue("QuickPinShortcut") as string;
            }
            catch { }
            value = QuickInputBinding.NormalizeShortcut(value);
            return value.Length == 0 ? "Ctrl+B" : value;
        }
        public static void SetQuickPinShortcut(string shortcut)
        {
            string value = QuickInputBinding.NormalizeShortcut(shortcut);
            if (value.Length == 0) return;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                    if (key != null) key.SetValue("QuickPinShortcut", value, RegistryValueKind.String);
            }
            catch { }
            DeleteValue("QuickPinBinding");
        }

        /// <summary>Complete game-style grab binding, including modifier keys.</summary>
        public static QuickBinding GetQuickGrabBinding()
        {
            QuickBinding binding;
            if (QuickBinding.TryParse(ReadString("QuickGrabBinding"), out binding)) return binding;
            int vk = GetQuickGrabKey();
            if (vk > 0 && QuickBinding.TryParse(((Keys)vk).ToString(), out binding)) return binding;
            return QuickBinding.Mouse(GetQuickGrabButton());
        }

        public static void SetQuickGrabBinding(QuickBinding binding)
        {
            if (!binding.IsValid) return;
            WriteValue("QuickGrabBinding", binding.ToStorageString(), RegistryValueKind.String);
            // Keep the legacy values meaningful for older builds downgraded by the user.
            if (binding.IsMouse)
            {
                WriteValue("QuickGrabButton", binding.Code, RegistryValueKind.DWord);
                WriteValue("QuickGrabKey", 0, RegistryValueKind.DWord);
            }
            else if (!binding.HasModifiers)
            {
                WriteValue("QuickGrabButton", 1, RegistryValueKind.DWord);
                WriteValue("QuickGrabKey", binding.Code, RegistryValueKind.DWord);
            }
            else
            {
                WriteValue("QuickGrabKey", 0, RegistryValueKind.DWord);
                WriteValue("QuickGrabButton", 1, RegistryValueKind.DWord);
            }
        }

        /// <summary>Complete game-style pin binding (mouse buttons or arbitrary keys).</summary>
        public static QuickBinding GetQuickPinBinding()
        {
            QuickBinding binding;
            if (QuickBinding.TryParse(ReadString("QuickPinBinding"), out binding)) return binding;
            if (QuickBinding.TryParse(GetQuickPinShortcut(), out binding)) return binding;
            return QuickBinding.DefaultPin;
        }

        public static void SetQuickPinBinding(QuickBinding binding)
        {
            if (!binding.IsValid) return;
            WriteValue("QuickPinBinding", binding.ToStorageString(), RegistryValueKind.String);
            // Mirror plain keyboard chords to the old string for backward compatibility.
            if (!binding.IsMouse)
            {
                string legacy = QuickInputBinding.FormatShortcut((Keys)binding.Code, binding.Ctrl, binding.Alt, binding.Shift, binding.Win);
                if (legacy.Length > 0)
                {
                    try
                    {
                        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                            if (key != null) key.SetValue("QuickPinShortcut", legacy, RegistryValueKind.String);
                    }
                    catch { }
                }
            }
        }

        private static string ReadString(string name)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                    if (key != null) return (key.GetValue(name) as string) ?? "";
            }
            catch { }
            return "";
        }

        private static void DeleteValue(string name)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey, true))
                    if (key != null) key.DeleteValue(name, false);
            }
            catch { }
        }
        public static bool IsQuickCleanupEnabled() { return ReadBool("QuickCleanupEnabled", false); }
        public static void SetQuickCleanupEnabled(bool enabled) { WriteValue("QuickCleanupEnabled", enabled ? 1 : 0, RegistryValueKind.DWord); }
        public static int GetQuickCleanupDays() { return Math.Max(1, Math.Min(365, ReadInt("QuickCleanupDays", 30))); }
        public static void SetQuickCleanupDays(int days) { WriteValue("QuickCleanupDays", Math.Max(1, Math.Min(365, days)), RegistryValueKind.DWord); }

        private static int ReadInt(string name, int fallback)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(name);
                        if (value is int) return (int)value;
                    }
                }
            }
            catch { }
            return fallback;
        }

        private static bool ReadBool(string name, bool fallback)
        {
            return ReadInt(name, fallback ? 1 : 0) != 0;
        }

        private static void WriteValue(string name, object value, RegistryValueKind kind)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(name, value, kind);
                }
            }
            catch (Exception ex) { AppLog.Error("Save setting " + name + " failed", ex); }
        }

        /// <summary>Long-press delay before the wheel opens, in milliseconds.</summary>
        public static int GetPressDelayMs()
        {
            return Math.Max(MinPressDelayMs, Math.Min(MaxPressDelayMs, ReadInt(PressDelayValue, DefaultPressDelayMs)));
        }

        public static void SetPressDelayMs(int ms)
        {
            WriteValue(PressDelayValue, Math.Max(MinPressDelayMs, Math.Min(MaxPressDelayMs, ms)), RegistryValueKind.DWord);
        }

        /// <summary>Advanced space mode: hold both mouse buttons on a non-desktop page to open wheel space.</summary>
        public static bool IsAdvancedSpaceEnabled() { return ReadBool(AdvancedSpaceValue, false); }

        public static void SetAdvancedSpaceEnabled(bool enabled) { WriteValue(AdvancedSpaceValue, enabled ? 1 : 0, RegistryValueKind.DWord); }

        /// <summary>Game mode temporarily disables advanced space mode.</summary>
        public static bool IsGameModeOn() { return ReadBool(GameModeValue, false); }

        public static void SetGameModeOn(bool enabled) { WriteValue(GameModeValue, enabled ? 1 : 0, RegistryValueKind.DWord); }

        /// <summary>Opacity of the wheel veil backdrop, 0.15..1.0 (default 0.88).</summary>
        public static float GetBackdropOpacity()
        {
            int value = ReadInt(BackdropOpacityValue, 88);
            return Math.Max(15, Math.Min(100, value)) / 100f;
        }

        public static void SetBackdropOpacity(float opacity)
        {
            WriteValue(BackdropOpacityValue, (int)Math.Round(Math.Max(15f, Math.Min(100f, opacity * 100f))), RegistryValueKind.DWord);
        }

        /// <summary>Brightness multiplier applied to the backdrop effect, 0.2..1.5 (default 1.0).</summary>
        public static float GetBackdropBrightness()
        {
            int value = ReadInt(BackdropBrightnessValue, 100);
            return Math.Max(20, Math.Min(150, value)) / 100f;
        }

        public static void SetBackdropBrightness(float brightness)
        {
            WriteValue(BackdropBrightnessValue, (int)Math.Round(Math.Max(20f, Math.Min(150f, brightness * 100f))), RegistryValueKind.DWord);
        }

        public static int GetBackdropFadeInMs() { return Math.Max(0, Math.Min(2000, ReadInt(BackdropFadeInValue, DefaultBackdropFadeInMs))); }

        public static void SetBackdropFadeInMs(int ms) { WriteValue(BackdropFadeInValue, Math.Max(0, Math.Min(2000, ms)), RegistryValueKind.DWord); }

        public static int GetBackdropFadeOutMs() { return Math.Max(0, Math.Min(2000, ReadInt(BackdropFadeOutValue, DefaultBackdropFadeOutMs))); }

        public static void SetBackdropFadeOutMs(int ms) { WriteValue(BackdropFadeOutValue, Math.Max(0, Math.Min(2000, ms)), RegistryValueKind.DWord); }

        // Blur radius in device-independent pixels. The separate switch controls whether it is applied.
        public static int GetBackdropBlur() { return Math.Max(1, Math.Min(24, ReadInt(BackdropBlurValue, 12))); }

        public static void SetBackdropBlur(int blur) { WriteValue(BackdropBlurValue, Math.Max(1, Math.Min(24, blur)), RegistryValueKind.DWord); }

        /// <summary>Whether the desktop behind the gray veil is blurred (default off).</summary>
        public static bool IsBackdropBlurEnabled() { return ReadBool(BackdropBlurEnabledValue, false); }

        public static void SetBackdropBlurEnabled(bool enabled) { WriteValue(BackdropBlurEnabledValue, enabled ? 1 : 0, RegistryValueKind.DWord); }

        /// <summary>0 = circle (default), 1 = rounded square, 2 = square, 3 = diamond.</summary>
        public static int GetWheelIconShape()
        {
            int shape = ReadInt(WheelIconShapeValue, 0);
            return shape >= 0 && shape <= 3 ? shape : 0;
        }

        public static void SetWheelIconShape(int shape)
        {
            if (shape < 0 || shape > 3) shape = 0;
            WriteValue(WheelIconShapeValue, shape, RegistryValueKind.DWord);
        }

        /// <summary>0 = always show names (default), 1 = only while hovering, 2 = icons only.</summary>
        public static int GetWheelLabelMode()
        {
            int mode = ReadInt(WheelLabelModeValue, -1);
            if (mode < 0 || mode > 2)
            {
                // Migrate the former on/off value for users upgrading from the earlier preview.
                mode = ReadBool(WheelShowLabelsValue, true) ? 0 : 2;
            }
            return mode;
        }

        public static void SetWheelLabelMode(int mode)
        {
            if (mode < 0 || mode > 2) mode = 0;
            WriteValue(WheelLabelModeValue, mode, RegistryValueKind.DWord);
            WriteValue(WheelShowLabelsValue, mode == 2 ? 0 : 1, RegistryValueKind.DWord);
        }

        public static bool IsWheelLabelVisible() { return GetWheelLabelMode() != 2; }

        public static void SetWheelLabelVisible(bool visible)
        {
            int mode = GetWheelLabelMode();
            if (visible) { if (mode == 2) mode = 0; }
            else mode = 2;
            SetWheelLabelMode(mode);
        }

        public static int GetWheelSizePercent() { return Math.Max(70, Math.Min(130, ReadInt(WheelSizeValue, 100))); }

        public static void SetWheelSizePercent(int percent) { WriteValue(WheelSizeValue, Math.Max(70, Math.Min(130, percent)), RegistryValueKind.DWord); }

        public static int GetWheelRingSpacingPercent() { return Math.Max(70, Math.Min(130, ReadInt(WheelRingSpacingValue, 100))); }

        public static void SetWheelRingSpacingPercent(int percent) { WriteValue(WheelRingSpacingValue, Math.Max(70, Math.Min(130, percent)), RegistryValueKind.DWord); }

        public static int GetWheelInnerSpacingPercent() { return Math.Max(60, Math.Min(180, ReadInt(WheelInnerSpacingValue, 100))); }

        public static void SetWheelInnerSpacingPercent(int percent) { WriteValue(WheelInnerSpacingValue, Math.Max(60, Math.Min(180, percent)), RegistryValueKind.DWord); }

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
