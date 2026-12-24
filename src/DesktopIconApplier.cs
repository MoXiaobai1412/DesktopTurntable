using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>
    /// Renders a custom SVG icon to a multi-resolution .ico and applies it to the real
    /// Windows desktop: a folder gets a [.ShellClassInfo] IconResource in its desktop.ini
    /// (with the read-only folder attribute required by Explorer), a .lnk shortcut gets
    /// IShellLinkW.SetIconLocation and a .url Internet shortcut gets IconFile/IconIndex.
    /// The previous state is backed up once so Restore can
    /// put it back exactly; the original desktop.ini (if any) is preserved byte for byte.
    /// </summary>
    public static class DesktopIconApplier
    {
        private static readonly int[] IconSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

        public static string GetIcoFile(string sourcePath)
        {
            string svg = CustomIcons.GetSvgFile(sourcePath);
            if (string.IsNullOrEmpty(svg)) return null;
            return Path.ChangeExtension(svg, ".ico");
        }

        private static string GetRestoreFile(string sourcePath)
        {
            string svg = CustomIcons.GetSvgFile(sourcePath);
            if (string.IsNullOrEmpty(svg)) return null;
            return Path.ChangeExtension(svg, ".restore");
        }

        /// <summary>True when there is something (SVG, generated ico or shell backup) that Restore can undo.</summary>
        public static bool CanRestore(string sourcePath)
        {
            try
            {
                if (CustomIcons.HasCustomIcon(sourcePath)) return true;
                string ico = GetIcoFile(sourcePath);
                if (ico != null && File.Exists(ico)) return true;
                string restore = GetRestoreFile(sourcePath);
                return restore != null && File.Exists(restore);
            }
            catch { return false; }
        }

        /// <summary>Builds an ICO container holding PNG frames of the SVG at the standard icon sizes.</summary>
        public static byte[] BuildIcoBytes(string svgText, out string error)
        {
            error = null;
            List<byte[]> frames = new List<byte[]>();
            for (int i = 0; i < IconSizes.Length; i++)
            {
                int size = IconSizes[i];
                Bitmap bmp = SvgRenderer.Render(svgText, size, out error);
                if (bmp == null)
                {
                    if (string.IsNullOrEmpty(error)) error = "SVG 无法渲染。";
                    frames.Clear();
                    return null;
                }
                using (bmp)
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    frames.Add(ms.ToArray());
                }
            }
            int headerSize = 6 + 16 * frames.Count;
            int total = headerSize;
            for (int i = 0; i < frames.Count; i++) total += frames[i].Length;
            byte[] result = new byte[total];
            using (MemoryStream ms = new MemoryStream(result))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)frames.Count);
                int offset = headerSize;
                for (int i = 0; i < frames.Count; i++)
                {
                    int size = IconSizes[i];
                    bw.Write((byte)(size >= 256 ? 0 : size));
                    bw.Write((byte)(size >= 256 ? 0 : size));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)frames[i].Length);
                    bw.Write((uint)offset);
                    offset += frames[i].Length;
                }
                for (int i = 0; i < frames.Count; i++) bw.Write(frames[i]);
            }
            return result;
        }

        /// <summary>
        /// Saves the SVG (for the wheel), renders/writes the .ico and applies it to the real
        /// desktop folder (desktop.ini) or folder shortcut (.lnk icon location).
        /// </summary>
        public static bool Apply(string sourcePath, string svgText, out string error)
        {
            error = null;
            string full;
            try { full = Path.GetFullPath(sourcePath); }
            catch { error = "无效的路径。"; return false; }

            string extension = File.Exists(full) ? Path.GetExtension(full) : "";
            bool isLnk = string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase);
            bool isUrl = string.Equals(extension, ".url", StringComparison.OrdinalIgnoreCase);
            bool isDir = Directory.Exists(full);
            if (!isLnk && !isUrl && !isDir)
            {
                error = "仅支持文件夹、快捷方式（.lnk）或网页快捷方式（.url）。";
                return false;
            }

            byte[] ico = BuildIcoBytes(svgText, out error);
            if (ico == null) return false;

            string icoPath = GetIcoFile(full);
            if (string.IsNullOrEmpty(icoPath)) { error = "无法计算图标文件路径。"; return false; }
            try
            {
                string dir = Path.GetDirectoryName(icoPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string tmp = icoPath + ".tmp";
                File.WriteAllBytes(tmp, ico);
                if (File.Exists(icoPath)) File.Delete(icoPath);
                File.Move(tmp, icoPath);
            }
            catch (Exception ex)
            {
                error = "写入图标文件失败：" + ex.Message;
                return false;
            }

            if (!CustomIcons.SaveSvg(full, svgText, out error)) return false;

            bool ok = isLnk ? ApplyToShortcut(full, icoPath, out error)
                : (isUrl ? ApplyToUrlShortcut(full, icoPath, out error) : ApplyToFolder(full, icoPath, out error));
            if (!ok)
            {
                if (string.IsNullOrEmpty(error)) error = "应用到桌面图标失败。";
                return false;
            }
            Notify(full, isDir);
            return true;
        }

        private static bool ApplyToShortcut(string linkPath, string icoPath, out string error)
        {
            error = null;
            try
            {
                string restorePath = GetRestoreFile(linkPath);
                if (!File.Exists(restorePath))
                {
                    string origLoc;
                    int origIndex;
                    if (!ShortcutResolver.TryGetIconLocation(linkPath, out origLoc, out origIndex))
                    {
                        origLoc = "";
                        origIndex = 0;
                    }
                    Dictionary<string, string> values = new Dictionary<string, string>();
                    values["kind"] = "lnk";
                    values["origIconLoc"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(origLoc ?? ""));
                    values["origIconIndex"] = origIndex.ToString();
                    WriteRestore(restorePath, values);
                }
                if (!ShortcutResolver.SetIconLocation(linkPath, icoPath, 0))
                {
                    error = "更新快捷方式图标失败（无法写入 .lnk）。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "应用到快捷方式失败：" + ex.Message;
                return false;
            }
        }

        private static bool ApplyToFolder(string folder, string icoPath, out string error)
        {
            error = null;
            try
            {
                string trimmed = folder.Length > 3 ? folder.TrimEnd('\\', '/') : folder;
                string iniPath = Path.Combine(trimmed, "desktop.ini");
                string restorePath = GetRestoreFile(trimmed);
                string backupPath = Path.ChangeExtension(GetIcoFile(trimmed), ".bak") + ".desktop.ini";
                if (!File.Exists(restorePath))
                {
                    bool iniExisted = File.Exists(iniPath);
                    FileAttributes folderAttrs = File.GetAttributes(trimmed);
                    Dictionary<string, string> values = new Dictionary<string, string>();
                    values["kind"] = "folder";
                    values["iniExisted"] = iniExisted ? "1" : "0";
                    values["origAttrs"] = ((int)folderAttrs).ToString();
                    if (iniExisted)
                    {
                        FileAttributes iniAttrs = File.GetAttributes(iniPath);
                        values["origIniAttrs"] = ((int)iniAttrs).ToString();
                        values["iniBackup"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(backupPath));
                        File.Copy(iniPath, backupPath, true);
                    }
                    WriteRestore(restorePath, values);
                }

                string text = "";
                Encoding writeEncoding = new UnicodeEncoding(false, true);
                if (File.Exists(iniPath))
                {
                    byte[] bytes = File.ReadAllBytes(iniPath);
                    if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                    {
                        text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
                        writeEncoding = new UnicodeEncoding(false, true);
                    }
                    else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                    {
                        text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                        writeEncoding = new UTF8Encoding(true);
                    }
                    else
                    {
                        text = Encoding.Default.GetString(bytes);
                        writeEncoding = new UnicodeEncoding(false, true);
                    }
                }
                text = UpsertIconResource(text, icoPath, 0);
                // A hidden/system desktop.ini cannot be overwritten directly in some cases.
                if (File.Exists(iniPath))
                {
                    try { File.SetAttributes(iniPath, FileAttributes.Normal); } catch { }
                }
                File.WriteAllText(iniPath, text, writeEncoding);
                File.SetAttributes(iniPath, FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive);
                File.SetAttributes(trimmed, File.GetAttributes(trimmed) | FileAttributes.ReadOnly);
                // Explorer caches a folder's desktop icon against the folder itself. Touching the
                // folder (a real directory change, not just a time stamp) makes Explorer re-read
                // desktop.ini the next time the icon is resolved.
                TouchFolder(trimmed);
                return true;
            }
            catch (Exception ex)
            {
                error = "应用到文件夹图标失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Writes IconFile and IconIndex into a .url Internet shortcut. The original bytes
        /// are kept verbatim in the restore record, so Restore reproduces the file exactly.
        /// </summary>
        private static bool ApplyToUrlShortcut(string urlPath, string icoPath, out string error)
        {
            error = null;
            try
            {
                string restorePath = GetRestoreFile(urlPath);
                byte[] original = File.ReadAllBytes(urlPath);
                if (!File.Exists(restorePath))
                {
                    Dictionary<string, string> values = new Dictionary<string, string>();
                    values["kind"] = "url";
                    values["origContent"] = Convert.ToBase64String(original);
                    WriteRestore(restorePath, values);
                }

                Encoding encoding;
                int bom;
                if (original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF)
                {
                    encoding = new UTF8Encoding(true);
                    bom = 3;
                }
                else if (original.Length >= 2 && original[0] == 0xFF && original[1] == 0xFE)
                {
                    encoding = new UnicodeEncoding(false, true);
                    bom = 2;
                }
                else
                {
                    encoding = Encoding.Default;
                    bom = 0;
                }
                string text = encoding.GetString(original, bom, original.Length - bom);
                text = UpsertUrlIcon(text, icoPath, 0);
                File.WriteAllText(urlPath, text, encoding);
                return true;
            }
            catch (Exception ex)
            {
                error = "应用到网页快捷方式失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>Restores the real desktop icon to its pre-custom state and removes the custom SVG/ico.</summary>
        public static bool Restore(string sourcePath, out string error)
        {
            error = null;
            string full;
            try { full = Path.GetFullPath(sourcePath); }
            catch { error = "无效的路径。"; return false; }

            bool changed = false;
            try
            {
                string restorePath = GetRestoreFile(full);
                if (!string.IsNullOrEmpty(restorePath) && File.Exists(restorePath))
                {
                    Dictionary<string, string> values = ReadRestore(restorePath);
                    string kind = GetValue(values, "kind");
                    if (string.Equals(kind, "folder", StringComparison.OrdinalIgnoreCase) && Directory.Exists(full))
                    {
                        string trimmed = full.Length > 3 ? full.TrimEnd('\\', '/') : full;
                        string iniPath = Path.Combine(trimmed, "desktop.ini");
                        bool iniExisted = GetValue(values, "iniExisted") == "1";
                        if (iniExisted)
                        {
                            string backupB64 = GetValue(values, "iniBackup");
                            string backupPath = "";
                            try { backupPath = Encoding.UTF8.GetString(Convert.FromBase64String(backupB64)); } catch { }
                            if (!string.IsNullOrEmpty(backupPath) && File.Exists(backupPath))
                            {
                                if (File.Exists(iniPath))
                                {
                                    try { File.SetAttributes(iniPath, FileAttributes.Normal); } catch { }
                                }
                                File.Copy(backupPath, iniPath, true);
                                int iniAttrs = ParseInt(GetValue(values, "origIniAttrs"), (int)(FileAttributes.Hidden | FileAttributes.System));
                                try { File.SetAttributes(iniPath, (FileAttributes)iniAttrs); } catch { }
                                try { File.Delete(backupPath); } catch { }
                            }
                        }
                        else if (File.Exists(iniPath))
                        {
                            try { File.SetAttributes(iniPath, FileAttributes.Normal); } catch { }
                            File.Delete(iniPath);
                        }
                        int origAttrs = ParseInt(GetValue(values, "origAttrs"), -1);
                        if (origAttrs >= 0)
                        {
                            try { File.SetAttributes(trimmed, (FileAttributes)origAttrs); } catch { }
                        }
                        TouchFolder(trimmed);
                        File.Delete(restorePath);
                        changed = true;
                    }
                    else if (string.Equals(kind, "url", StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                    {
                        byte[] original = null;
                        try { original = Convert.FromBase64String(GetValue(values, "origContent")); } catch { }
                        if (original == null)
                        {
                            error = "恢复网页快捷方式失败：备份内容已损坏。";
                            return false;
                        }
                        File.WriteAllBytes(full, original);
                        File.Delete(restorePath);
                        changed = true;
                    }
                    else if (string.Equals(kind, "lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                    {
                        string origLoc = "";
                        string b64 = GetValue(values, "origIconLoc");
                        if (!string.IsNullOrEmpty(b64))
                        {
                            try { origLoc = Encoding.UTF8.GetString(Convert.FromBase64String(b64)); } catch { }
                        }
                        int origIndex = ParseInt(GetValue(values, "origIconIndex"), 0);
                        if (!ShortcutResolver.SetIconLocation(full, origLoc, origIndex))
                        {
                            error = "恢复快捷方式图标失败（无法写入 .lnk）。";
                            return false;
                        }
                        File.Delete(restorePath);
                        changed = true;
                    }
                    else
                    {
                        try { File.Delete(restorePath); } catch { }
                    }
                }

                string icoPath = GetIcoFile(full);
                if (!string.IsNullOrEmpty(icoPath) && File.Exists(icoPath))
                {
                    try { File.Delete(icoPath); } catch { }
                }
                CustomIcons.Remove(full);
                if (changed) Notify(full, Directory.Exists(full));
                return true;
            }
            catch (Exception ex)
            {
                error = "恢复默认图标失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>True when the target is a real folder (whose desktop icon is driven by desktop.ini).</summary>
        public static bool IsFolderTarget(string sourcePath)
        {
            try { return !string.IsNullOrEmpty(sourcePath) && Directory.Exists(Path.GetFullPath(sourcePath)); }
            catch { return false; }
        }

        /// <summary>
        /// Explorer does not refresh a folder's desktop icon when another process edits its
        /// desktop.ini; restarting explorer.exe is the only reliable way to show the change.
        /// </summary>
        public static bool RestartExplorer(out string error)
        {
            error = null;
            try
            {
                Process[] running = Process.GetProcessesByName("explorer");
                for (int i = 0; i < running.Length; i++)
                {
                    try { running[i].Kill(); } catch { }
                    try { running[i].Dispose(); } catch { }
                }
                if (running.Length > 0) System.Threading.Thread.Sleep(900);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "explorer.exe";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = "重启资源管理器失败：" + ex.Message;
                return false;
            }
        }

        private static void TouchFolder(string folder)
        {
            try
            {
                string probe = Path.Combine(folder, ".dt_" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream fs = File.Create(probe)) { }
                try { File.SetAttributes(probe, FileAttributes.Hidden | FileAttributes.System); } catch { }
                File.Delete(probe);
                try { Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow); } catch { }
            }
            catch { }
        }

        private static string UpsertIconResource(string text, string icoPath, int index)
        {
            string normalized = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            List<string> lines = new List<string>(normalized.Split('\n'));
            // Drop the trailing empty element produced by a final newline; it is re-added on write.
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            string entry = "IconResource=" + icoPath + "," + index;
            int sectionStart = -1;
            int sectionEnd = lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                {
                    if (sectionStart >= 0) { sectionEnd = i; break; }
                    if (string.Equals(trimmed, "[.ShellClassInfo]", StringComparison.OrdinalIgnoreCase)) sectionStart = i;
                }
            }
            if (sectionStart < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length != 0) lines.Add("");
                lines.Add("[.ShellClassInfo]");
                lines.Add(entry);
            }
            else
            {
                bool replaced = false;
                for (int i = sectionStart + 1; i < sectionEnd; i++)
                {
                    string trimmed = lines[i].Trim();
                    int eq = trimmed.IndexOf('=');
                    if (eq > 0 && string.Equals(trimmed.Substring(0, eq).Trim(), "IconResource", StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = entry;
                        replaced = true;
                        break;
                    }
                }
                if (!replaced) lines.Insert(sectionStart + 1, entry);
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append("\r\n");
                sb.Append(lines[i]);
            }
            sb.Append("\r\n");
            return sb.ToString();
        }

        private static string UpsertUrlIcon(string text, string icoPath, int index)
        {
            string normalized = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            string newline = (text ?? "").Contains("\r\n") ? "\r\n" : "\n";
            List<string> lines = new List<string>(normalized.Split('\n'));
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            int sectionStart = -1;
            int sectionEnd = lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                {
                    if (sectionStart >= 0) { sectionEnd = i; break; }
                    if (string.Equals(trimmed, "[InternetShortcut]", StringComparison.OrdinalIgnoreCase)) sectionStart = i;
                }
            }
            if (sectionStart < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length != 0) lines.Add("");
                lines.Add("[InternetShortcut]");
                sectionStart = lines.Count - 1;
                sectionEnd = lines.Count;
            }
            bool sawFile = false;
            bool sawIndex = false;
            for (int i = sectionStart + 1; i < sectionEnd; i++)
            {
                string trimmed = lines[i].Trim();
                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                string key = trimmed.Substring(0, eq).Trim();
                if (string.Equals(key, "IconFile", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "IconFile=" + icoPath;
                    sawFile = true;
                }
                else if (string.Equals(key, "IconIndex", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "IconIndex=" + index.ToString();
                    sawIndex = true;
                }
            }
            if (!sawFile) { lines.Insert(sectionStart + 1, "IconFile=" + icoPath); sectionEnd++; }
            if (!sawIndex) { lines.Insert(sectionStart + 2, "IconIndex=" + index.ToString()); sectionEnd++; }
            return string.Join(newline, lines.ToArray()) + newline;
        }

        private static void WriteRestore(string path, Dictionary<string, string> values)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in values)
            {
                sb.Append(kv.Key).Append('=').Append(kv.Value ?? "").Append('\n');
            }
            string dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static Dictionary<string, string> ReadRestore(string path)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) continue;
                values[lines[i].Substring(0, eq)] = lines[i].Substring(eq + 1);
            }
            return values;
        }

        private static string GetValue(Dictionary<string, string> values, string key)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : "";
        }

        private static int ParseInt(string text, int fallback)
        {
            int v;
            return int.TryParse(text, out v) ? v : fallback;
        }

        private static void Notify(string sourcePath, bool isFolder)
        {
            try
            {
                string trimmed = sourcePath.Length > 3 ? sourcePath.TrimEnd('\\', '/') : sourcePath;
                string parent = "";
                try { parent = Path.GetDirectoryName(trimmed); } catch { }
                if (isFolder)
                {
                    Native.SHChangeNotify(Native.SHCNE_UPDATEDIR, Native.SHCNF_PATHW, trimmed, null);
                    Native.SHChangeNotify(Native.SHCNE_UPDATEITEM, Native.SHCNF_PATHW, trimmed, null);
                }
                else
                {
                    Native.SHChangeNotify(Native.SHCNE_UPDATEITEM, Native.SHCNF_PATHW, trimmed, null);
                }
                if (!string.IsNullOrEmpty(parent))
                {
                    Native.SHChangeNotify(Native.SHCNE_UPDATEDIR, Native.SHCNF_PATHW, parent, null);
                }
                Native.SHChangeNotifyIdList(Native.SHCNE_ASSOCCHANGED, Native.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }
    }

}
