using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DesktopTurntable;

namespace DesktopTurntable.Examples
{
    /// <summary>
    /// A small, fully working example of a wheel expansion plugin.
    /// It targets Windows Explorer (the file manager) windows: hovering such a window in the
    /// outer ring of the wheel space for 0.5 seconds opens a second layer that lists this
    /// computer's drives. Releasing on a drive opens it in Explorer.
    ///
    /// Build (from the repository root, next to the shipped executable):
    ///   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:library ^
    ///       /out:MyExpansion.dll /reference:dist\DesktopTurntable.exe examples\MyExpansion.cs
    ///
    /// Install: copy MyExpansion.dll to %LOCALAPPDATA%\DesktopTurntable\expansions, then
    ///          right-click the tray icon -> 转盘拓展 -> 重新加载拓展插件.
    /// </summary>
    public sealed class ExplorerDrivesExpansion : WheelExpansion
    {
        public override string Id { get { return "example-explorer-drives"; } }

        public override string DisplayName { get { return "资源管理器 · 磁盘（示例）"; } }

        // Priority defaults to 0. Raise it when this expansion should win over another one
        // that also matches the same window.
        public override int Priority { get { return 0; } }

        /// <summary>
        /// Called for every window slot of the wheel space. Keep it fast and never block:
        /// it runs on a background thread while the wheel waits for the answer.
        /// </summary>
        public override bool Matches(WheelExpansionContext context)
        {
            return context != null
                && string.Equals(context.ProcessName, "explorer.exe", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Called on a background thread 0.5 seconds after the pointer starts hovering a window
        /// that Matches. Return the items of the expanded level; null or an empty list simply
        /// closes the expansion again (the wheel space stays open).
        /// </summary>
        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            List<WheelExpansionItem> items = new List<WheelExpansionItem>();
            if (context == null) return items;

            string[] drives = Environment.GetLogicalDrives();
            for (int i = 0; i < drives.Length; i++)
            {
                string drive = drives[i];
                if (string.IsNullOrEmpty(drive)) continue;

                WheelExpansionItem item = new WheelExpansionItem();
                item.Title = drive.TrimEnd('\\');    // shown under the icon: "C:", "D:", ...
                item.IconPath = drive;               // the shell supplies the drive icon
                item.Data = drive;                   // handed back to Activate
                items.Add(item);
            }
            return items;
        }

        /// <summary>
        /// Called on a background thread when the user releases on one of the items.
        /// item.Data is exactly the object Expand put there.
        /// </summary>
        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            string drive = item == null ? null : item.Data as string;
            if (string.IsNullOrEmpty(drive)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + drive + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }
    }
}
