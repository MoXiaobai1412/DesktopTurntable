using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>
    /// Read-only description of the window whose slot is hovered on the outer ring of the
    /// wheel space. Passed to a <see cref="WheelExpansion"/> so it can decide whether it
    /// applies and what the expanded level should contain.
    /// </summary>
    public sealed class WheelExpansionContext
    {
        /// <summary>Top-level window handle of the hovered slot.</summary>
        public IntPtr WindowHandle { get; internal set; }
        /// <summary>Process id owning the window (0 when unknown, e.g. in tests).</summary>
        public int ProcessId { get; internal set; }
        /// <summary>Full path of the executable, e.g. "C:\...\chrome.exe". May be empty.</summary>
        public string ProcessPath { get; internal set; }
        /// <summary>Executable file name only, e.g. "chrome.exe". May be empty.</summary>
        public string ProcessName { get; internal set; }
        /// <summary>Window title as shown in the wheel (single line).</summary>
        public string WindowTitle { get; internal set; }
        /// <summary>DPI scale of the monitor the wheel is opening on (1.0 = 96 dpi).</summary>
        public float DpiScale { get; internal set; }
        /// <summary>Icon edge length in pixels used by the wheel on that monitor.</summary>
        public int IconPx { get; internal set; }
    }

    /// <summary>One entry an expansion adds to the expanded level of the wheel.</summary>
    public sealed class WheelExpansionItem
    {
        /// <summary>Text shown under the icon. Empty titles are skipped.</summary>
        public string Title { get; set; }
        // For entries where the label (such as a timestamp) is essential to identification.
        public bool AlwaysShowTitle { get; set; }
        /// <summary>
        /// Optional path of the icon (any path the shell can extract an icon from:
        /// an .exe/.dll/.ico/.lnk/...). Leave null to reuse the window's own icon.
        /// </summary>
        public string IconPath { get; set; }
        /// <summary>
        /// Optional real files represented by this item. The wheel may hand these to OLE
        /// drag-and-drop (for example a clipboard-history entry copied from Explorer).
        /// Kept separate from IconPath because a thumbnail can come from any path.
        /// </summary>
        public string[] FilePaths { get; set; }
        /// <summary>
        /// Optional SVG markup for a custom vector icon. When set, the host renders it with
        /// its built-in SVG renderer at the size the wheel needs and ignores IconPath.
        /// </summary>
        public string IconSvg { get; set; }
        /// <summary>
        /// Optional raw PNG/JPEG/BMP image bytes to use as the icon (for example a page
        /// favicon). When set the host decodes it itself, which is more reliable than a
        /// temporary image file on disk. Ignored when IconSvg is set.
        /// </summary>
        public byte[] IconPng { get; set; }
        /// <summary>Plugin-defined payload handed back to <see cref="WheelExpansion.Activate"/>.</summary>
        public object Data { get; set; }
        /// <summary>
        /// When true, resting the pointer on this item for 0.5 seconds activates it and closes
        /// the wheel, exactly as if it had been released. Used for "open this conversation".
        /// </summary>
        public bool HoverActivate { get; set; }
        /// <summary>
        /// When true, resting the pointer on this item for 0.5 seconds opens a child level:
        /// the host calls <see cref="WheelExpansion.ExpandItem"/> and shows the entries it
        /// returns around the item, exactly like another expanded level with paging.
        /// Items inside a child level can again set Expandable, so levels can nest.
        /// </summary>
        public bool Expandable { get; set; }
        /// <summary>
        /// 0..1 draws a thick progress arc around the hovered tile (brightness / volume).
        /// A negative value means this item is not a percentage control.
        /// </summary>
        public float ArcProgress { get; set; }
        /// <summary>
        /// Optional caption shown next to the item while it is hovered, in place of the
        /// default percentage. Plugins that adjust a count or another non-percent value use
        /// this while still driving the ring with <see cref="ArcProgress"/>.
        /// </summary>
        public string ArcText { get; set; }
        /// <summary>When true the mouse wheel adjusts this item while it is hovered.</summary>
        public bool WheelAdjustable { get; set; }
    }

    /// <summary>
    /// Base class for wheel-space window expansions (the "second layer" that opens when
    /// hovering a window slot for 0.5 seconds). Each expansion targets particular software
    /// through <see cref="Matches"/> and returns the items to show from <see cref="Expand"/>.
    /// </summary>
    public abstract class WheelExpansion
    {
        /// <summary>Unique id, e.g. "browser-tabs" or "my-app-recent".</summary>
        public abstract string Id { get; }
        /// <summary>Human readable name, used in logs and documentation.</summary>
        public abstract string DisplayName { get; }
        /// <summary>
        /// When several expansions match the same window the one with the highest priority
        /// wins. Ties go to the expansion registered first (built-ins come before plugins).
        /// </summary>
        public virtual int Priority { get { return 0; } }
        /// <summary>Returns true when this expansion knows how to expand the window. Keep it fast.</summary>
        public abstract bool Matches(WheelExpansionContext context);
        /// <summary>
        /// Builds the entries of the expanded level. Runs on a background thread. Returning
        /// null or an empty list cancels the expansion and returns to the wheel space.
        /// </summary>
        public abstract IList<WheelExpansionItem> Expand(WheelExpansionContext context);
        /// <summary>
        /// Builds the child entries of an item whose <see cref="WheelExpansionItem.Expandable"/>
        /// is true. Runs on a background thread; return null or an empty list to cancel (the
        /// wheel pops back to the current level). item.Data is the payload set on that item.
        /// </summary>
        public virtual IList<WheelExpansionItem> ExpandItem(WheelExpansionContext context, WheelExpansionItem item) { return null; }
        /// <summary>
        /// Called (on a background thread) when the user releases on one of the items
        /// returned by <see cref="Expand"/>. item.Data is the payload set on that item.
        /// </summary>
        public virtual void Activate(WheelExpansionContext context, WheelExpansionItem item) { }
        /// <summary>
        /// Adjusts a live value such as volume or brightness. Runs on the wheel UI thread while the
        /// pointer rests on an item whose <see cref="WheelExpansionItem.WheelAdjustable"/> is true.
        /// Return true when the item changed so the host can repaint the progress arc.
        /// </summary>
        public virtual bool Adjust(WheelExpansionContext context, WheelExpansionItem item, int steps) { return false; }

        /// <summary>
        /// Declares the user-editable settings for this expansion. The control panel lists an
        /// installed plugin's parameters when this returns one or more entries. The default
        /// implementation declares no settings, so existing plugins remain source compatible.
        /// See <see cref="WheelPluginParameter"/> and <see cref="WheelPluginSettings"/>.
        /// </summary>
        public virtual IList<WheelPluginParameter> GetParameters() { return null; }

        /// <summary>
        /// Reads a value saved for this expansion's <see cref="Id"/> through the control panel.
        /// When the user has not saved a value, the default from the matching declaration in
        /// <see cref="GetParameters"/> is returned; otherwise the empty string is returned.
        /// </summary>
        public virtual string GetParameterValue(string key)
        {
            string fallback = "";
            IList<WheelPluginParameter> declared = GetParameters();
            if (declared != null)
            {
                string wanted = (key ?? "").Trim();
                for (int i = 0; i < declared.Count; i++)
                {
                    WheelPluginParameter parameter = declared[i];
                    if (parameter == null || parameter.Key == null) continue;
                    if (!string.Equals(parameter.Key.Trim(), wanted, StringComparison.OrdinalIgnoreCase)) continue;
                    fallback = parameter.DefaultValue ?? "";
                    break;
                }
            }
            return WheelPluginSettings.GetValue(Id, key, fallback);
        }
    }

    /// <summary>
    /// Base class for resident plugins: plugins that stay in the outer ring of the wheel
    /// space even when no matching window is open. The host places every enabled resident
    /// plugin next to the pinned items; hovering its entry calls <see cref="Expand"/>,
    /// scrolling calls <see cref="Adjust"/> and releasing calls <see cref="Activate"/>.
    /// Residents do not compete with window expansions in <see cref="WheelExpansionRegistry.Resolve"/>.
    /// </summary>
    public abstract class WheelResidentPlugin : WheelExpansion
    {
        /// <summary>SVG markup (viewBox 0 0 64 64) for the plugin's entry in the second ring.</summary>
        public abstract string IconSvg { get; }
        // Called on the tray STA, only for enabled residents.
        public virtual bool RetainOnReload { get { return false; } }
        public virtual void StartResident() { }
        public virtual void StopResident() { }
        public virtual void ParametersChanged() { }

        /// <summary>Resident plugins never attach to an application window.</summary>
        public sealed override bool Matches(WheelExpansionContext context) { return false; }
    }

    /// <summary>An expansion resolved for a concrete window.</summary>
    public sealed class WheelExpansionTarget
    {
        public WheelExpansion Expansion { get; internal set; }
        public WheelExpansionContext Context { get; internal set; }
    }

    public sealed class WheelExpansionEntry
    {
        public string Id;
        public string DisplayName;
        public int Priority;
        public bool BuiltIn;
        public bool Enabled;
        /// <summary>True for a <see cref="WheelResidentPlugin"/> that is always available in the wheel space.</summary>
        public bool Resident;
        public string Source;
        public WheelExpansion Expansion;
    }

    /// <summary>
    /// Discovers the built-in expansions and plugin expansions (DLLs in the expansions
    /// directory) and picks the best match for a window.
    /// </summary>
    public static class WheelExpansionRegistry
    {
        /// <summary>Maximum number of entries kept from a single expansion.</summary>
        public const int MaxExpansionItems = 60;
        private static readonly Dictionary<Type, WheelResidentPlugin> Retained = new Dictionary<Type, WheelResidentPlugin>();
        internal static event Action ResidentsChanged;
        private static void NotifyResidents()
        {
            Action changed = ResidentsChanged;
            if (changed != null) changed();
        }

        private static readonly object SyncRoot = new object();
        private static List<WheelExpansionEntry> _entries;
        private static readonly List<WheelExpansion> _plugins = new List<WheelExpansion>();
        private static readonly Dictionary<WheelExpansion, string> _pluginSources = new Dictionary<WheelExpansion, string>();
        private static HashSet<string> _disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _pendingDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private const string DisabledFileName = ".disabled";
        private const string PendingDeleteFileName = ".uninstall";
        public static string DirectoryOverride;
#if TESTHOOKS
        internal static readonly List<WheelExpansion> TestExpansions = new List<WheelExpansion>();
#endif

        public static string ExpansionsDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(DirectoryOverride)) return DirectoryOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTurntable", "expansions");
            }
        }

        public static List<WheelExpansionEntry> All()
        {
            lock (SyncRoot)
            {
                EnsureLoaded();
                return new List<WheelExpansionEntry>(_entries);
            }
        }

        public static WheelExpansionEntry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (SyncRoot)
            {
                EnsureLoaded();
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].Enabled && string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _entries[i];
                return null;
            }
        }

        public static int PluginCount
        {
            get
            {
                lock (SyncRoot)
                {
                    EnsureLoaded();
                    int n = 0;
                    for (int i = 0; i < _entries.Count; i++) if (!_entries[i].BuiltIn) n++;
                    return n;
                }
            }
        }

        /// <summary>
        /// Rescans the expansions directory and rebuilds plugin instances from the current files.
        /// Plugin assemblies are loaded from memory rather than mapped from disk, so an update can
        /// truly replace the old code and a deletion can release the file immediately.
        /// </summary>
        public static void Reload()
        {
            lock (SyncRoot)
            {
                foreach (WheelExpansion plugin in _plugins)
                {
                    WheelResidentPlugin resident = plugin as WheelResidentPlugin;
                    if (resident != null && resident.RetainOnReload) Retained[resident.GetType()] = resident;
                }
                _entries = null;
                _plugins.Clear();
                _pluginSources.Clear();
                NotifyResidents();
            }
        }

        /// <summary>Number of enabled expansions (built-in and plugin entries included).</summary>
        public static int EnabledCount
        {
            get
            {
                lock (SyncRoot)
                {
                    EnsureLoaded();
                    int n = 0;
                    for (int i = 0; i < _entries.Count; i++) if (_entries[i].Enabled) n++;
                    return n;
                }
            }
        }

        /// <summary>Enabled resident plugins, in discovery order. A disabled or deleted plugin is not returned.</summary>
        public static List<WheelExpansionEntry> EnabledResidents()
        {
            lock (SyncRoot)
            {
                EnsureLoaded();
                List<WheelExpansionEntry> result = new List<WheelExpansionEntry>();
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].Enabled && _entries[i].Resident) result.Add(_entries[i]);
                return result;
            }
        }

        /// <summary>
        /// Enables or disables every expansion provided by one plugin DLL. The state is
        /// stored next to the plugin files, so it survives restarts without touching the
        /// system settings hive.
        /// </summary>
        public static bool SetEnabled(string id, bool enabled)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (SyncRoot)
            {
                EnsureLoaded();
                WheelExpansionEntry entry = FindAnyLocked(id);
                if (entry == null || entry.BuiltIn || string.IsNullOrEmpty(entry.Source) || entry.Source == "<test>") return false;
                string source = entry.Source;
                for (int i = 0; i < _entries.Count; i++)
                {
                    WheelExpansionEntry item = _entries[i];
                    if (item.BuiltIn || !SamePath(item.Source, source)) continue;
                    string key = item.Id.ToLowerInvariant();
                    if (enabled) _disabled.Remove(key); else _disabled.Add(key);
                    item.Enabled = enabled;
                }
                SaveStateLocked();
                NotifyResidents();
                return true;
            }
        }

        /// <summary>
        /// Removes a plugin (all expansions from its DLL). The plugin is disabled for this
        /// session immediately. If Windows still has the DLL mapped, its file name is queued
        /// and deleted the next time the app starts.
        /// </summary>
        public static bool Uninstall(string id, out bool deferred)
        {
            deferred = false;
            if (string.IsNullOrEmpty(id)) return false;
            lock (SyncRoot)
            {
                EnsureLoaded();
                WheelExpansionEntry entry = FindAnyLocked(id);
                if (entry == null || entry.BuiltIn || string.IsNullOrEmpty(entry.Source) || entry.Source == "<test>") return false;
                string source = entry.Source;
                string familyStem = PluginFamilyStem(source);
                List<string> familyFiles = FindPluginFamilyFiles(source);
                if (!familyFiles.Contains(source)) familyFiles.Add(source);
                List<string> removedIds = new List<string>();
                for (int i = _entries.Count - 1; i >= 0; i--)
                {
                    WheelExpansionEntry item = _entries[i];
                    if (item.BuiltIn || !SamePath(item.Source, source)) continue;
                    removedIds.Add(item.Id.ToLowerInvariant());
                    _entries.RemoveAt(i);
                }
                for (int i = _plugins.Count - 1; i >= 0; i--)
                {
                    string pluginSource;
                    if (!_pluginSources.TryGetValue(_plugins[i], out pluginSource) || !SamePath(pluginSource, source)) continue;
                    _pluginSources.Remove(_plugins[i]);
                    _plugins.RemoveAt(i);
                }
                for (int i = 0; i < removedIds.Count; i++) _disabled.Remove(removedIds[i]);
                for (int i = 0; i < familyFiles.Count; i++)
                {
                    string file = familyFiles[i];
                    try
                    {
                        if (File.Exists(file)) File.Delete(file);
                        if (!File.Exists(file)) _pendingDelete.Remove(Path.GetFileName(file).ToLowerInvariant());
                    }
                    catch (Exception ex) { AppLog.Debug("Deferred expansion plugin delete: " + file + " :: " + ex.Message); }
                    if (File.Exists(file))
                    {
                        _pendingDelete.Add(Path.GetFileName(file).ToLowerInvariant());
                        deferred = true;
                    }
                }
                SaveStateLocked();
                NotifyResidents();
                return true;
            }
        }

        /// <summary>
        /// Returns the best matching expansion for the window, or null when no expansion
        /// applies. Exceptions thrown by a plugin's Matches are logged and treated as "no match".
        /// </summary>
        public static WheelExpansionTarget Resolve(WheelExpansionContext context)
        {
            if (context == null) return null;
            WheelExpansion best = null;
            WheelExpansionEntry bestEntry = null;
            lock (SyncRoot)
            {
                EnsureLoaded();
                for (int i = 0; i < _entries.Count; i++)
                {
                    WheelExpansionEntry entry = _entries[i];
                    if (!entry.Enabled || entry.Resident) continue;
                    bool match = false;
                    try { match = entry.Expansion.Matches(context); }
                    catch (Exception ex) { AppLog.Error("Wheel expansion match failed: " + entry.Id, ex); }
                    if (!match) continue;
                    if (best == null || entry.Priority > bestEntry.Priority)
                    {
                        best = entry.Expansion;
                        bestEntry = entry;
                    }
                }
            }
            if (best == null) return null;
            WheelExpansionTarget target = new WheelExpansionTarget();
            target.Expansion = best;
            target.Context = context;
            return target;
        }

        private static void EnsureLoaded()
        {
            if (_entries != null) return;
            string dir = ExpansionsDirectory;
            LoadStateLocked(dir);
            EnsureBundledResidentPluginLocked(dir, "SettingsResidentPlugin.dll", ".bundled-settings-v1");
            EnsureBundledResidentPluginLocked(dir, "ClipboardResidentPlugin.dll", ".bundled-clipboard-v1");
            EnsureBundledResidentPluginLocked(dir, "QuickCleanupResidentPlugin.dll", ".bundled-quick-cleanup-v1");
            CleanupPendingDeletesLocked(dir);
            List<WheelExpansionEntry> entries = new List<WheelExpansionEntry>();
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
#if TESTHOOKS
            for (int i = 0; i < TestExpansions.Count; i++) Add(entries, ids, TestExpansions[i], false, "<test>");
#endif
            LoadPlugins(entries, ids);
            Retained.Clear();
            _entries = entries;
        }

        private static void Add(List<WheelExpansionEntry> entries, HashSet<string> ids, WheelExpansion expansion, bool builtIn, string source)
        {
            if (expansion == null) return;
            string id = null;
            string name = null;
            int priority = 0;
            try
            {
                id = expansion.Id;
                name = expansion.DisplayName;
                priority = expansion.Priority;
            }
            catch (Exception ex)
            {
                AppLog.Error("Wheel expansion failed to describe itself", ex);
                return;
            }
            if (string.IsNullOrEmpty(id)) return;
            id = id.Trim();
            if (id.Length == 0 || ids.Contains(id)) return;
            if (string.IsNullOrEmpty(name)) name = id;
            ids.Add(id);
            WheelExpansionEntry e = new WheelExpansionEntry();
            e.Id = id;
            e.DisplayName = name;
            e.Priority = priority;
            e.BuiltIn = builtIn;
            e.Enabled = builtIn || _disabled == null || !_disabled.Contains(id.ToLowerInvariant());
            e.Resident = expansion is WheelResidentPlugin;
            e.Source = source;
            e.Expansion = expansion;
            entries.Add(e);
        }

        private static void LoadPlugins(List<WheelExpansionEntry> entries, HashSet<string> ids)
        {
            string dir = ExpansionsDirectory;
            try { if (!Directory.Exists(dir)) return; }
            catch { return; }
            string[] files;
            try { files = Directory.GetFiles(dir, "*.dll"); }
            catch { return; }
            // Newest file first: a freshly downloaded replacement wins over an older copy.
            Array.Sort(files, delegate(string a, string b)
            {
                int byTime = File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                return byTime != 0 ? byTime : StringComparer.OrdinalIgnoreCase.Compare(a, b);
            });
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string fileName = Path.GetFileName(file);
                if (_pendingDelete.Contains(fileName.ToLowerInvariant())) continue;
                try
                {
                    Assembly asm = PluginAssemblyCache.Load(file);
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException ex) { types = ex.Types ?? new Type[0]; }
                    catch { types = new Type[0]; }
                    for (int t = 0; t < types.Length; t++)
                    {
                        Type type = types[t];
                        if (type == null || type.IsAbstract || type.IsInterface || !typeof(WheelExpansion).IsAssignableFrom(type)) continue;
                        if (type.GetConstructor(Type.EmptyTypes) == null) continue;
                        try
                        {
                            WheelResidentPlugin retained;
                            WheelExpansion expansion = Retained.TryGetValue(type, out retained)
                                ? retained : (WheelExpansion)Activator.CreateInstance(type);
                            _plugins.Add(expansion);
                            _pluginSources[expansion] = file;
                        }
                        catch (Exception ex) { AppLog.Error("Create wheel expansion plugin failed: " + type.FullName + " (" + file + ")", ex); }
                    }
                }
                catch (Exception ex) { AppLog.Error("Load wheel expansion plugin failed: " + file, ex); }
            }
            for (int i = 0; i < _plugins.Count; i++)
            {
                string source;
                _pluginSources.TryGetValue(_plugins[i], out source);
                Add(entries, ids, _plugins[i], false, source);
            }
        }

        /// <summary>
        /// First-run migration: the Settings resident plugin used to be hard-coded in the host.
        /// Release builds embed its DLL and drop it into the user's expansions folder once, so
        /// it immediately appears in plugin management and can afterwards be disabled, deleted,
        /// updated or reinstalled from the store like any other plugin. The marker deliberately
        /// survives deletion; a user who removes it must not get it silently recreated.
        /// Tests and callers using DirectoryOverride are never seeded.
        /// </summary>
        private static void EnsureBundledResidentPluginLocked(string dir, string file, string markerName)
        {
            if (!string.IsNullOrEmpty(DirectoryOverride)) return;
            try
            {
                string marker = Path.Combine(dir, markerName);
                string target = Path.Combine(dir, file);
                // Upgrade only binaries we published. A deletion, a locally rebuilt copy or
                // another custom replacement stays untouched.
                string installedHash = File.Exists(target) ? UpdateService.ComputeSha256(target) : "";
                // csc emits a fresh MVID, so the same published source can have more than
                // one binary hash (store, installer, earlier release). Upgrade every build
                // we shipped; locally built or replaced binaries are deliberately not listed.
                bool upgrade = false;
                if (file == "ClipboardResidentPlugin.dll")
                    upgrade = IsPublishedPluginHash(installedHash,
                        "c215f2d0f6e8c7d54d10acff0f826a53a9d5af6f1ba6af6304ccdfe8e891d590", // first bundled build
                        "7c06359472c62c7854d6c3713aa4625beee1769b2c4fce2e3d6295746a89b78a", // v1.13.0 installed
                        "f2ff106b6bf1c53eca142ec011ce298f101060a9cae8e9f3fe3ba88bf5a44e6d", // store package
                        BundledPluginHashes.ClipboardResidentPlugin);
                if (file == "QuickCleanupResidentPlugin.dll")
                    upgrade = IsPublishedPluginHash(installedHash,
                        "2d79b49e139362b948952912b162d8cc75b277b0aac4388506885b9b187edf2a", // v1.13.0
                        BundledPluginHashes.QuickCleanupResidentPlugin);
                if (!upgrade && File.Exists(marker)) return;
                Assembly self = Assembly.GetExecutingAssembly();
                using (Stream resource = self.GetManifestResourceStream("DesktopTurntable.Bundled." + file))
                {
                    if (resource == null) return;
                    Directory.CreateDirectory(dir);
                    if (upgrade || !File.Exists(target))
                    {
                        string temp = target + ".seed";
                        using (FileStream fs = new FileStream(temp, FileMode.Create, FileAccess.Write))
                            resource.CopyTo(fs);
                        if (upgrade) File.Replace(temp, target, null);
                        else File.Move(temp, target);
                        AppLog.Debug("Installed bundled resident plugin: " + target);
                    }
                    File.WriteAllText(marker, "桌面转盘内置常驻插件设迁移标记；删除插件后保留此文件可防止自动重装。", new UTF8Encoding(false));
                }
            }
            catch (Exception ex) { AppLog.Debug("Seed bundled resident plugin failed: " + ex.Message); }
        }

        private static bool IsPublishedPluginHash(string installedHash, params string[] published)
        {
            for (int i = 0; i < published.Length; i++)
                if (string.Equals(installedHash, published[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static WheelExpansionEntry FindAnyLocked(string id)
        {
            for (int i = 0; i < _entries.Count; i++)
                if (string.Equals(_entries[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _entries[i];
            return null;
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        }

        private static string PluginFamilyStem(string path)
        {
            string stem;
            try { stem = Path.GetFileNameWithoutExtension(path ?? ""); }
            catch { return ""; }
            int dash = stem.LastIndexOf('-');
            if (dash > 0 && stem.Length - dash - 1 == 8)
            {
                bool hex = true;
                for (int i = dash + 1; i < stem.Length; i++)
                {
                    char c = stem[i];
                    if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) { hex = false; break; }
                }
                if (hex) stem = stem.Substring(0, dash);
            }
            return stem;
        }

        private static bool SameFamily(string path, string familyStem)
        {
            return !string.IsNullOrEmpty(familyStem) && string.Equals(PluginFamilyStem(path), familyStem, StringComparison.OrdinalIgnoreCase);
        }

        private static List<string> FindPluginFamilyFiles(string source)
        {
            List<string> list = new List<string>();
            string familyStem = PluginFamilyStem(source);
            try
            {
                string dir = ExpansionsDirectory;
                if (!Directory.Exists(dir) || familyStem.Length == 0) return list;
                string[] files = Directory.GetFiles(dir, "*.dll");
                for (int i = 0; i < files.Length; i++)
                    if (SameFamily(files[i], familyStem)) list.Add(files[i]);
            }
            catch { }
            return list;
        }

        private static void LoadStateLocked(string dir)
        {
            _disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _pendingDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!Directory.Exists(dir)) return;
                string disabledPath = Path.Combine(dir, DisabledFileName);
                if (File.Exists(disabledPath))
                {
                    string[] lines = File.ReadAllLines(disabledPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length > 0) _disabled.Add(line.ToLowerInvariant());
                    }
                }
                string pendingPath = Path.Combine(dir, PendingDeleteFileName);
                if (File.Exists(pendingPath))
                {
                    string[] lines = File.ReadAllLines(pendingPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string name = Path.GetFileName(lines[i].Trim());
                        if (name.Length > 0 && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) _pendingDelete.Add(name.ToLowerInvariant());
                    }
                }
            }
            catch (Exception ex) { AppLog.Debug("Read expansion plugin state failed: " + ex.Message); }
        }

        private static void CleanupPendingDeletesLocked(string dir)
        {
            if (_pendingDelete.Count == 0) return;
            bool changed = false;
            List<string> pending = new List<string>(_pendingDelete);
            for (int i = 0; i < pending.Count; i++)
            {
                string file = Path.Combine(dir, pending[i]);
                try
                {
                    if (File.Exists(file)) File.Delete(file);
                    if (!File.Exists(file))
                    {
                        _pendingDelete.Remove(pending[i]);
                        changed = true;
                    }
                }
                catch (Exception ex) { AppLog.Debug("Pending expansion plugin delete failed: " + file + " :: " + ex.Message); }
            }
            if (changed) SaveStateLocked();
        }

        private static void SaveStateLocked()
        {
            try
            {
                string dir = ExpansionsDirectory;
                if (_disabled.Count > 0 || _pendingDelete.Count > 0) Directory.CreateDirectory(dir);
                string disabledPath = Path.Combine(dir, DisabledFileName);
                if (_disabled.Count > 0)
                {
                    List<string> ids = new List<string>(_disabled);
                    ids.Sort(StringComparer.Ordinal);
                    File.WriteAllLines(disabledPath, ids.ToArray(), new UTF8Encoding(false));
                }
                else if (File.Exists(disabledPath)) File.Delete(disabledPath);
                string pendingPath = Path.Combine(dir, PendingDeleteFileName);
                if (_pendingDelete.Count > 0)
                {
                    List<string> names = new List<string>(_pendingDelete);
                    names.Sort(StringComparer.Ordinal);
                    File.WriteAllLines(pendingPath, names.ToArray(), new UTF8Encoding(false));
                }
                else if (File.Exists(pendingPath)) File.Delete(pendingPath);
            }
            catch (Exception ex) { AppLog.Debug("Save expansion plugin state failed: " + ex.Message); }
        }
    }

}
