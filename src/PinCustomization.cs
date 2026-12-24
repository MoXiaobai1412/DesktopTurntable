using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>Optional display name and reusable icon override for one pinned space item.</summary>
    public sealed class SpacePinProfile
    {
        public string DisplayName = "";
        public string IconId = "";
    }

    /// <summary>
    /// Sidecar metadata for the pins in space.txt. The pin list stays a plain,
    /// version-tolerant path/URL list; names and icon references live in a small
    /// base64-encoded TSV next to it so old space.txt files keep working as-is.
    /// </summary>
    public static class SpacePinStore
    {
        public const int MaxDisplayNameLength = 32;

        public static string MetadataFile
        {
            get { return SpacePins.DataFile + ".meta"; }
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static string Decode(string value)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(value ?? "")); }
            catch { return ""; }
        }

        private static string NormalizeKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string text = path.Trim();
            string normalizedUrl;
            if (SpacePins.TryNormalizeWebUrl(text, out normalizedUrl)) return normalizedUrl;
            try
            {
                string full = Path.GetFullPath(text);
                if (full.Length > 3) full = full.TrimEnd('\\', '/');
                return full;
            }
            catch { return text; }
        }

        public static Dictionary<string, SpacePinProfile> Load()
        {
            Dictionary<string, SpacePinProfile> result = new Dictionary<string, SpacePinProfile>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string file = MetadataFile;
                if (!File.Exists(file)) return result;
                string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i] ?? "";
                    if (line.Length == 0) continue;
                    string[] parts = line.Split('\t');
                    if (parts.Length < 2) continue;
                    string key = NormalizeKey(Decode(parts[0]));
                    if (key.Length == 0) continue;
                    SpacePinProfile profile = new SpacePinProfile();
                    profile.DisplayName = CleanName(Decode(parts[1]));
                    profile.IconId = parts.Length > 2 && CustomIconLibrary.IsValidId(parts[2]) ? parts[2].ToLowerInvariant() : "";
                    if (profile.DisplayName.Length == 0 && profile.IconId.Length == 0) continue;
                    result[key] = profile;
                }
            }
            catch (Exception ex) { AppLog.Error("Load space pin metadata failed", ex); }
            return result;
        }

        private static bool Save(Dictionary<string, SpacePinProfile> profiles)
        {
            try
            {
                string file = MetadataFile;
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, SpacePinProfile> kv in profiles)
                {
                    if (kv.Value == null || (string.IsNullOrEmpty(kv.Value.DisplayName) && string.IsNullOrEmpty(kv.Value.IconId))) continue;
                    sb.Append(Encode(kv.Key)).Append('\t').Append(Encode(kv.Value.DisplayName)).Append('\t').Append(kv.Value.IconId ?? "").AppendLine();
                }
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Save space pin metadata failed", ex);
                return false;
            }
        }

        public static SpacePinProfile Get(string path)
        {
            Dictionary<string, SpacePinProfile> all = Load();
            SpacePinProfile found;
            if (!all.TryGetValue(NormalizeKey(path), out found)) return new SpacePinProfile();
            SpacePinProfile copy = new SpacePinProfile();
            copy.DisplayName = found.DisplayName;
            copy.IconId = found.IconId;
            return copy;
        }

        public static string EffectiveName(string path)
        {
            SpacePinProfile profile = Get(path);
            if (!string.IsNullOrEmpty(profile.DisplayName)) return profile.DisplayName;
            return SpacePins.DisplayNameOf(path);
        }

        private static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            StringBuilder sb = new StringBuilder();
            bool lastSpace = false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (char.IsControl(c) || char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0 && !lastSpace) { sb.Append(' '); lastSpace = true; }
                    continue;
                }
                lastSpace = false;
                sb.Append(c);
                if (sb.Length >= MaxDisplayNameLength) break;
            }
            return sb.ToString().Trim();
        }

        public static bool Set(string path, string displayName, string iconId)
        {
            string key = NormalizeKey(path);
            if (key.Length == 0) return false;
            Dictionary<string, SpacePinProfile> all = Load();
            string name = CleanName(displayName);
            string fallback = SpacePins.DisplayNameOf(key);
            if (string.Equals(name, fallback, StringComparison.OrdinalIgnoreCase)) name = "";
            string icon = CustomIconLibrary.IsValidId(iconId) ? iconId.ToLowerInvariant() : "";
            if (name.Length == 0 && icon.Length == 0) all.Remove(key);
            else
            {
                SpacePinProfile profile = new SpacePinProfile();
                profile.DisplayName = name;
                profile.IconId = icon;
                all[key] = profile;
            }
            return Save(all);
        }

        public static bool Remove(string path)
        {
            Dictionary<string, SpacePinProfile> all = Load();
            if (!all.Remove(NormalizeKey(path))) return true;
            return Save(all);
        }
    }

    /// <summary>A reusable, content-addressed SVG icon uploaded by the user.</summary>
    public sealed class CustomIconEntry
    {
        public string Id;
        public string Name;
        public string FilePath;
    }

    /// <summary>
    /// The user-facing icon library. Uploaded SVGs are stored under
    /// %LOCALAPPDATA%\DesktopTurntable\icons\library and can be reused by pins.
    /// </summary>
    public static class CustomIconLibrary
    {
        public const int MaxNameLength = 32;
        public const int MaxSvgBytes = 800000;

        public static string LibraryDirectory
        {
            get { return Path.Combine(CustomIcons.IconsDirectory, "library"); }
        }

        private static string NamesFile
        {
            get { return Path.Combine(LibraryDirectory, "names.tsv"); }
        }

        public static bool IsValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length != 40) return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        private static string Encode(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? "")); }

        private static string Decode(string value)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(value ?? "")); }
            catch { return ""; }
        }

        private static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "自定义图标";
            name = name.Trim();
            try { name = Path.GetFileName(name); } catch { }
            if (name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            name = name.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (name.Length == 0) name = "自定义图标";
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            return name;
        }

        private static Dictionary<string, string> LoadNames()
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(NamesFile)) return names;
                string[] lines = File.ReadAllLines(NamesFile, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string[] parts = (lines[i] ?? "").Split('\t');
                    if (parts.Length < 2 || !IsValidId(parts[0])) continue;
                    string name = Decode(parts[1]);
                    if (name.Length > 0) names[parts[0]] = name;
                }
            }
            catch { }
            return names;
        }

        private static void SaveNames(Dictionary<string, string> names)
        {
            Directory.CreateDirectory(LibraryDirectory);
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in names) sb.Append(kv.Key).Append('\t').Append(Encode(kv.Value)).AppendLine();
            string file = NamesFile;
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
        }

        public static string FileForId(string id)
        {
            if (!IsValidId(id)) return null;
            return Path.Combine(LibraryDirectory, id.ToLowerInvariant() + ".svg");
        }

        public static string ReadSvg(string id)
        {
            try
            {
                string file = FileForId(id);
                if (file == null || !File.Exists(file)) return null;
                return File.ReadAllText(file, Encoding.UTF8);
            }
            catch { return null; }
        }

        public static Bitmap Render(string id, int size)
        {
            try
            {
                string file = FileForId(id);
                if (file == null || !File.Exists(file)) return null;
                return SvgRenderer.RenderFile(file, size);
            }
            catch { return null; }
        }

        /// <summary>Validates and stores SVG markup; returns the content-addressed icon id or null with error.</summary>
        public static string ImportSvg(string svgText, string suggestedName, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(svgText) || svgText.Trim().Length == 0) { error = "SVG 内容为空。"; return null; }
            string text = svgText.Trim();
            if (Encoding.UTF8.GetByteCount(text) > MaxSvgBytes) { error = "SVG 文件过大（上限约 800 KB）。"; return null; }
            Bitmap test = null;
            try
            {
                string parseError;
                test = SvgRenderer.Render(text, 128, out parseError);
                if (test == null) { error = "SVG 无法解析：" + (parseError ?? "格式不受支持"); return null; }
            }
            catch (Exception ex) { error = "SVG 无法解析：" + ex.Message; return null; }
            finally { if (test != null) test.Dispose(); }
            try
            {
                string id;
                using (SHA1 sha = SHA1.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    id = sb.ToString();
                }
                Directory.CreateDirectory(LibraryDirectory);
                string file = FileForId(id);
                Dictionary<string, string> names = LoadNames();
                bool changed = false;
                if (!File.Exists(file))
                {
                    string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllText(tmp, text, new UTF8Encoding(false));
                    File.Move(tmp, file);
                }
                string existing;
                if (!names.TryGetValue(id, out existing) || existing.Length == 0)
                {
                    names[id] = CleanName(suggestedName);
                    changed = true;
                }
                if (changed) SaveNames(names);
                return id;
            }
            catch (Exception ex)
            {
                error = "保存 SVG 图标失败：" + ex.Message;
                return null;
            }
        }

        public static List<CustomIconEntry> ListEntries()
        {
            List<CustomIconEntry> result = new List<CustomIconEntry>();
            try
            {
                if (!Directory.Exists(LibraryDirectory)) return result;
                Dictionary<string, string> names = LoadNames();
                string[] files = Directory.GetFiles(LibraryDirectory, "*.svg");
                for (int i = 0; i < files.Length; i++)
                {
                    string id = Path.GetFileNameWithoutExtension(files[i]).ToLowerInvariant();
                    if (!IsValidId(id)) continue;
                    CustomIconEntry entry = new CustomIconEntry();
                    entry.Id = id;
                    entry.FilePath = files[i];
                    string name;
                    entry.Name = names.TryGetValue(id, out name) && name.Length > 0 ? name : "图标 " + id.Substring(0, 6);
                    result.Add(entry);
                }
                result.Sort(delegate(CustomIconEntry a, CustomIconEntry b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            }
            catch (Exception ex) { AppLog.Error("List custom icon library failed", ex); }
            return result;
        }

        public static bool Remove(string id, out string error)
        {
            error = null;
            try
            {
                string file = FileForId(id);
                if (file == null) { error = "无效的图标标识。"; return false; }
                if (File.Exists(file)) File.Delete(file);
                Dictionary<string, string> names = LoadNames();
                if (names.Remove(id)) SaveNames(names);
                return true;
            }
            catch (Exception ex) { error = "删除图标失败：" + ex.Message; return false; }
        }

        /// <summary>
        /// Deletes a library icon and clears it from every pin that references it.
        /// Display names and the plain space.txt pin list are left untouched.
        /// </summary>
        public static bool RemoveAndUnbind(string id, out string error, out int unboundCount)
        {
            unboundCount = 0;
            error = null;
            if (!IsValidId(id)) { error = "无效的图标标识。"; return false; }
            id = id.ToLowerInvariant();
            try
            {
                List<string> pins = SpacePins.Load();
                for (int i = 0; i < pins.Count; i++)
                {
                    SpacePinProfile profile = SpacePinStore.Get(pins[i]);
                    if (!string.Equals(profile.IconId, id, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!SpacePinStore.Set(pins[i], profile.DisplayName, ""))
                    {
                        error = "解除常用项图标绑定失败，请检查 " + SpacePinStore.MetadataFile + " 是否可写。";
                        return false;
                    }
                    unboundCount++;
                }
            }
            catch (Exception ex)
            {
                error = "解除常用项图标绑定失败：" + ex.Message;
                return false;
            }
            return Remove(id, out error);
        }
    }

    /// <summary>Read-only description of one icon displayed in the control panel's icon repository.</summary>
    public sealed class IconRepositoryItem
    {
        public string Kind;
        public string Id;
        public string Name;
        public string Subtitle;
        public string SvgPath;
        public bool Removable;
        public int UsedCount;
        // Set for a desktop customization that is still mapped to a folder or shortcut.
        public string SourcePath;
    }

    /// <summary>Aggregates uploaded library SVGs and the existing desktop-folder custom icons.</summary>
    public static partial class IconRepository
    {
        /// <summary>Official Alibaba vector icon library recommended for finding SVGs.</summary>
        public const string IconfontUrl = "https://www.iconfont.cn/";
        // Test hook: lets automated tests redirect generated desktop shortcuts away from the real desktop.
        internal static string TestDesktopOverride = null;

        /// <summary>Returns the configured pins whose icon override points at the given library id.</summary>
        public static List<string> PinsUsing(string iconId)
        {
            List<string> result = new List<string>();
            if (!CustomIconLibrary.IsValidId(iconId)) return result;
            List<string> pins = SpacePins.Load();
            for (int i = 0; i < pins.Count; i++)
            {
                SpacePinProfile profile = SpacePinStore.Get(pins[i]);
                if (string.Equals(profile.IconId, iconId, StringComparison.OrdinalIgnoreCase)) result.Add(pins[i]);
            }
            return result;
        }

        public static List<IconRepositoryItem> ListItems()
        {
            List<IconRepositoryItem> items = new List<IconRepositoryItem>();
            Dictionary<string, int> usage = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                List<string> pins = SpacePins.Load();
                Dictionary<string, SpacePinProfile> profiles = SpacePinStore.Load();
                for (int i = 0; i < pins.Count; i++)
                {
                    SpacePinProfile profile;
                    if (!profiles.TryGetValue(pins[i], out profile) && pins[i] != null && pins[i].Length > 0)
                    {
                        // The stored key may be normalized (slashes/case); retry through the public accessor.
                        profile = SpacePinStore.Get(pins[i]);
                    }
                    if (profile != null && CustomIconLibrary.IsValidId(profile.IconId))
                    {
                        int n;
                        usage.TryGetValue(profile.IconId, out n);
                        usage[profile.IconId] = n + 1;
                    }
                }
            }
            catch { }
            List<CustomIconEntry> library = CustomIconLibrary.ListEntries();
            for (int i = 0; i < library.Count; i++)
            {
                CustomIconEntry entry = library[i];
                IconRepositoryItem item = new IconRepositoryItem();
                item.Kind = "library";
                item.Id = entry.Id;
                item.Name = entry.Name;
                item.SvgPath = entry.FilePath;
                int used;
                usage.TryGetValue(entry.Id, out used);
                item.UsedCount = used;
                item.Removable = true;
                item.Subtitle = used > 0
                    ? "SVG 图标库 · 已用于 " + used + " 个常用项"
                    : "SVG 图标库 · 可绑定到任意文件";
                items.Add(item);
            }

            Dictionary<string, string> desktopNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> desktopSources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] desktopDirs = new string[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) };
            for (int d = 0; d < desktopDirs.Length; d++)
            {
                string dir = desktopDirs[d];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    string[] entries = Directory.GetFileSystemEntries(dir);
                    for (int i = 0; i < entries.Length; i++)
                    {
                        try
                        {
                            string svg = CustomIcons.GetSvgFile(entries[i]);
                            if (svg == null || !File.Exists(svg)) continue;
                            string label = Directory.Exists(entries[i]) ? Path.GetFileName(entries[i].TrimEnd('\\', '/')) : Path.GetFileNameWithoutExtension(entries[i]);
                            string fullSvg = Path.GetFullPath(svg);
                            if (!desktopNames.ContainsKey(fullSvg))
                            {
                                desktopNames[fullSvg] = label;
                                desktopSources[fullSvg] = entries[i];
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            try
            {
                string iconsDir = CustomIcons.IconsDirectory;
                if (Directory.Exists(iconsDir))
                {
                    string[] files = Directory.GetFiles(iconsDir, "*.svg");
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < files.Length; i++)
                    {
                        IconRepositoryItem item = new IconRepositoryItem();
                        string id = Path.GetFileNameWithoutExtension(files[i]);
                        string label;
                        bool mapped = desktopNames.TryGetValue(Path.GetFullPath(files[i]), out label);
                        item.Kind = "desktop";
                        item.Id = id;
                        item.Name = mapped ? label : "桌面自定义图标 " + id.Substring(0, Math.Min(6, id.Length));
                        item.Subtitle = mapped ? "桌面自定义图标 · 已应用 · 可绑定" : "桌面自定义图标 · 可绑定任意文件";
                        item.SvgPath = files[i];
                        string source;
                        if (mapped && desktopSources.TryGetValue(Path.GetFullPath(files[i]), out source)) item.SourcePath = source;
                        // Desktop SVGs are actionable too: bind imports a reusable library copy;
                        // delete restores the original desktop icon and removes the customization.
                        item.Removable = true;
                        items.Add(item);
                    }
                }
            }
            catch (Exception ex) { AppLog.Error("List desktop custom icons failed", ex); }
            return items;
        }

        /// <summary>
        /// Returns the library id that a gallery card can be bound through. Library entries
        /// already have one; a desktop customization is imported by content so it can be
        /// reused by a pin without duplicating the upload on every bind.
        /// </summary>
        public static string EnsureLibraryIcon(IconRepositoryItem item, out string error)
        {
            error = null;
            if (item == null) { error = "找不到要绑定的图标。"; return null; }
            if (string.Equals(item.Kind, "library", StringComparison.OrdinalIgnoreCase))
            {
                string libraryFile = CustomIconLibrary.FileForId(item.Id);
                if (libraryFile != null && File.Exists(libraryFile)) return item.Id.ToLowerInvariant();
                error = "这个 SVG 图标已不存在，请刷新后重试。";
                return null;
            }
            if (!string.Equals(item.Kind, "desktop", StringComparison.OrdinalIgnoreCase))
            {
                error = "无法识别这个图标的类型。";
                return null;
            }
            try
            {
                if (string.IsNullOrEmpty(item.SvgPath) || !File.Exists(item.SvgPath))
                {
                    error = "这个桌面图标对应的 SVG 文件已不存在。";
                    return null;
                }
                string text = File.ReadAllText(item.SvgPath, Encoding.UTF8);
                string libraryId = CustomIconLibrary.ImportSvg(text, item.Name, out error);
                if (string.IsNullOrEmpty(libraryId) && string.IsNullOrEmpty(error)) error = "无法保存到 SVG 图标库。";
                return libraryId;
            }
            catch (Exception ex)
            {
                error = "读取桌面图标失败：" + ex.Message;
                return null;
            }
        }

        /// <summary>
        /// True for targets whose icon can be changed in place: directories, .lnk shortcuts
        /// (regardless of what they point at), and .url Internet shortcuts.
        /// </summary>
        public static bool CanApplyInPlace(string targetPath)
        {
            try
            {
                if (string.IsNullOrEmpty(targetPath)) return false;
                string full = Path.GetFullPath(targetPath);
                if (Directory.Exists(full)) return true;
                if (!File.Exists(full)) return false;
                string ext = Path.GetExtension(full);
                return string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>
        /// Binds a repository SVG to a real file. Folders, .lnk and .url targets are changed
        /// in place. Plain files (which Windows gives no per-file icon slot) can optionally
        /// get a desktop shortcut pointing at them; that shortcut is the binding target.
        /// </summary>
        public static bool ApplyIconToTarget(IconRepositoryItem item, string targetPath, bool createDesktopShortcutForOtherFiles,
            out string appliedPath, out bool createdShortcut, out string error)
        {
            appliedPath = null;
            createdShortcut = false;
            error = null;
            if (item == null) { error = "找不到要绑定的图标。"; return false; }
            string svg = null;
            try
            {
                if (string.Equals(item.Kind, "library", StringComparison.OrdinalIgnoreCase)) svg = CustomIconLibrary.ReadSvg(item.Id);
                else if (!string.IsNullOrEmpty(item.SvgPath) && File.Exists(item.SvgPath)) svg = File.ReadAllText(item.SvgPath, Encoding.UTF8);
            }
            catch (Exception ex) { error = "无法读取图标 SVG：" + ex.Message; return false; }
            if (string.IsNullOrEmpty(svg)) { error = "这个图标对应的 SVG 文件已不存在，请刷新后重试。"; return false; }

            string full;
            try { full = Path.GetFullPath(targetPath); }
            catch { error = "目标路径无效。"; return false; }
            string applyTarget;
            if (Directory.Exists(full))
            {
                applyTarget = full.TrimEnd('\\', '/');
                if (applyTarget.Length == 2 && applyTarget[1] == ':') applyTarget += "\\";
            }
            else if (File.Exists(full))
            {
                string ext = Path.GetExtension(full);
                bool direct = string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase);
                if (direct) applyTarget = full;
                else
                {
                    if (!createDesktopShortcutForOtherFiles)
                    {
                        error = "Windows 不支持给这类普通文件直接设置独立图标，可以改为创建桌面快捷方式后绑定。";
                        return false;
                    }
                    string desktop = string.IsNullOrEmpty(TestDesktopOverride)
                        ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                        : TestDesktopOverride;
                    if (string.IsNullOrEmpty(desktop)) { error = "找不到当前用户的桌面文件夹。"; return false; }
                    Directory.CreateDirectory(desktop);
                    string label = Path.GetFileNameWithoutExtension(full);
                    foreach (char bad in Path.GetInvalidFileNameChars()) label = label.Replace(bad, '_');
                    string iconLabel = (item.Name ?? "自定义图标").Trim();
                    foreach (char bad in Path.GetInvalidFileNameChars()) iconLabel = iconLabel.Replace(bad, '_');
                    if (iconLabel.Length > 24) iconLabel = iconLabel.Substring(0, 24);
                    string stem = label + " - " + iconLabel;
                    applyTarget = Path.Combine(desktop, stem + ".lnk");
                    int seq = 2;
                    while (File.Exists(applyTarget)) { applyTarget = Path.Combine(desktop, stem + " (" + seq + ").lnk"); seq++; }
                    string createError;
                    if (!ShortcutResolver.CreateShortcut(applyTarget, full, out createError))
                    {
                        error = createError ?? "创建桌面快捷方式失败。";
                        return false;
                    }
                    createdShortcut = true;
                }
            }
            else { error = "所选文件或文件夹已不存在。"; return false; }

            if (!DesktopIconApplier.Apply(applyTarget, svg, out error))
            {
                if (createdShortcut)
                {
                    try { if (File.Exists(applyTarget)) File.Delete(applyTarget); } catch { }
                }
                return false;
            }
            appliedPath = applyTarget;
            return true;
        }

        /// <summary>
        /// Deletes one of the per-desktop-icon SVG files. A mapped desktop icon is restored
        /// (desktop.ini / shortcut icon location and attributes) before its SVG is removed;
        /// an orphaned SVG is simply removed together with its generated files.
        /// </summary>
        public static bool DeleteDesktopIcon(IconRepositoryItem item, out string error)
        {
            error = null;
            if (item == null || !string.Equals(item.Kind, "desktop", StringComparison.OrdinalIgnoreCase))
            {
                error = "找不到要删除的桌面图标。";
                return false;
            }
            if (!string.IsNullOrEmpty(item.SourcePath)) return DesktopIconApplier.Restore(item.SourcePath, out error);
            try
            {
                string svg = string.IsNullOrEmpty(item.SvgPath) ? null : Path.GetFullPath(item.SvgPath);
                string root = Path.GetFullPath(CustomIcons.IconsDirectory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                if (string.IsNullOrEmpty(svg) || !svg.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !svg.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    error = "无效的图标文件路径。";
                    return false;
                }
                string ico = Path.ChangeExtension(svg, ".ico");
                string restore = Path.ChangeExtension(svg, ".restore");
                if (File.Exists(ico)) File.Delete(ico);
                if (File.Exists(restore)) File.Delete(restore);
                if (File.Exists(svg)) File.Delete(svg);
                return true;
            }
            catch (Exception ex)
            {
                error = "删除桌面图标失败：" + ex.Message;
                return false;
            }
        }

    }
}
