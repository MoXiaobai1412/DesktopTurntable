using System;
using System.Collections.Generic;
using System.IO;
using System.Collections;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Public bridge for resident plugins to show non-blocking tray feedback.</summary>
    public static class QuickActionNotice
    {
        public static void Show(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            try { TrayContext.ShowNotice(message); }
            catch (Exception ex) { AppLog.Error("Quick action notice failed", ex); }
        }
    }

    /// <summary>Persistent quick pins, lock choices and launch history for the wheel-space outer ring.</summary>
    public static class QuickPinStore
    {
        private static readonly object Gate = new object();
        private static string _rootOverride;
        public static string RootOverride { get { return _rootOverride; } set { _rootOverride = value; } }

        public static string StoreFile
        {
            get
            {
                string root = _rootOverride;
                if (string.IsNullOrEmpty(root))
                {
                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
                    root = Path.Combine(Path.Combine(local, "DesktopTurntable"), "space");
                }
                return Path.Combine(root, "quick-actions.tsv");
            }
        }

        public sealed class Entry
        {
            public string Path;
            public long PinnedTicks;
            public long LastOpenedTicks;
            public bool Pinned = true;
            public bool Locked;
        }

        public static string NormalizePath(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return "";
                string p = path.Trim();
                if (!SpacePins.IsWebUrl(p))
                    if (File.Exists(p) || Directory.Exists(p)) p = Path.GetFullPath(p);
                string trimmed = p.TrimEnd('\\', '/');
                return (trimmed.Length == 0 ? p : trimmed).ToLowerInvariant();
            }
            catch { return ""; }
        }

        private static bool SamePath(string a, string b)
        {
            string na = NormalizePath(a);
            return na.Length > 0 && string.Equals(na, NormalizePath(b), StringComparison.Ordinal);
        }

        private static List<Entry> LoadRows()
        {
            List<Entry> list = new List<Entry>();
            try
            {
                if (!File.Exists(StoreFile)) return list;
                foreach (string raw in File.ReadAllLines(StoreFile, Encoding.UTF8))
                {
                    string[] cols = raw.Split('\t');
                    if (cols.Length < 4 || (cols[0] != "1" && cols[0] != "0")) continue;
                    long pin, opened;
                    if (!long.TryParse(cols[1], out pin) || !long.TryParse(cols[2], out opened)) continue;
                    string path;
                    try { path = Encoding.UTF8.GetString(Convert.FromBase64String(cols[3])); }
                    catch { continue; }
                    if (path.Length == 0) continue;
                    Entry e = new Entry();
                    e.Path = path; e.PinnedTicks = pin; e.LastOpenedTicks = opened;
                    e.Pinned = cols[0] == "1"; e.Locked = cols.Length > 4 && cols[4] == "1";
                    list.Add(e);
                }
            }
            catch { }
            return list;
        }

        /// <summary>All pinned rows, in file order. Rows that only keep a lock choice are omitted.</summary>
        public static List<Entry> Load()
        {
            lock (Gate)
            {
                List<Entry> rows = LoadRows();
                return rows.FindAll(delegate(Entry e) { return e.Pinned; });
            }
        }

        /// <summary>All saved rows, including lock choices whose item is not currently pinned.</summary>
        public static List<Entry> LoadAll()
        {
            lock (Gate) { return LoadRows(); }
        }

        private static void Save(List<Entry> entries)
        {
            try
            {
                string file = StoreFile;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < entries.Count; i++)
                {
                    Entry e = entries[i];
                    if (!e.Pinned && !e.Locked) continue;
                    sb.Append(e.Pinned ? "1\t" : "0\t").Append(e.PinnedTicks).Append('\t').Append(e.LastOpenedTicks).Append('\t')
                        .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(e.Path))).Append('\t').Append(e.Locked ? '1' : '0').Append("\r\n");
                }
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            }
            catch (Exception ex) { AppLog.Error("Quick pin store save failed", ex); }
        }

        public static bool IsPinned(string path)
        {
            lock (Gate) { return LoadRows().Exists(delegate(Entry e) { return e.Pinned && SamePath(e.Path, path); }); }
        }

        public static bool IsLocked(string path)
        {
            lock (Gate) { return LoadRows().Exists(delegate(Entry e) { return e.Locked && SamePath(e.Path, path); }); }
        }

        /// <summary>Pins a path without toggling. Returns true when a new pin row was added.</summary>
        public static bool Pin(string path)
        {
            string key = NormalizePath(path);
            if (key.Length == 0 || SpacePins.IsWebUrl(path)) return false;
            try { if (!File.Exists(path) && !Directory.Exists(path)) return false; } catch { return false; }
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                Entry e = entries.Find(delegate(Entry x) { return SamePath(x.Path, path); });
                if (e != null && e.Pinned) return false;
                if (e == null)
                {
                    e = new Entry(); e.Path = path; e.PinnedTicks = DateTime.UtcNow.Ticks; entries.Add(e);
                }
                else { e.Pinned = true; e.PinnedTicks = DateTime.UtcNow.Ticks; }
                Save(entries);
                return true;
            }
        }

        /// <summary>Returns true when the path is now pinned, false when it was unpinned.</summary>
        public static bool Toggle(string path)
        {
            string key = NormalizePath(path); if (key.Length == 0) return false;
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                Entry e = entries.Find(delegate(Entry item) { return SamePath(item.Path, path); });
                if (e != null && e.Pinned)
                {
                    if (e.Locked) e.Pinned = false; else entries.Remove(e);
                    Save(entries); return false;
                }
                if (e != null) { e.Pinned = true; e.PinnedTicks = DateTime.UtcNow.Ticks; }
                else
                {
                    e = new Entry(); e.Path = path; e.PinnedTicks = DateTime.UtcNow.Ticks; entries.Add(e);
                }
                if (e.LastOpenedTicks <= 0) e.LastOpenedTicks = LastOpenedTicks(path);
                Save(entries); return true;
            }
        }

        public static void Remove(string path)
        {
            string key = NormalizePath(path); if (key.Length == 0) return;
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                Entry e = entries.Find(delegate(Entry x) { return SamePath(x.Path, path); });
                if (e == null) return;
                if (e.Locked) e.Pinned = false; else entries.Remove(e);
                Save(entries);
            }
        }

        public static void RecordOpened(string path)
        {
            string key = NormalizePath(path);
            if (key.Length == 0 || SpacePins.IsWebUrl(key)) return;
            try { if (!File.Exists(key) && !Directory.Exists(key)) return; } catch { return; }
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                Entry e = entries.Find(delegate(Entry x) { return SamePath(x.Path, path); });
                if (e == null) { e = new Entry(); e.Path = path; e.Pinned = false; entries.Add(e); }
                e.LastOpenedTicks = DateTime.UtcNow.Ticks;
                Save(entries);
            }
        }

        public static void SetLocked(string path, bool locked)
        {
            string key = NormalizePath(path); if (key.Length == 0) return;
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                Entry e = entries.Find(delegate(Entry x) { return SamePath(x.Path, path); });
                if (locked)
                {
                    if (e == null) { e = new Entry(); e.Path = path; e.Pinned = false; entries.Add(e); }
                    e.Locked = true;
                }
                else if (e != null)
                {
                    e.Locked = false;
                    if (!e.Pinned) entries.Remove(e);
                }
                Save(entries);
            }
        }

        /// <summary>Applies the lock checkboxes from one dialog session in a single write.
        /// Rows pinned or unlocked elsewhere while the dialog was open are left untouched.</summary>
        public static void SaveLocks(IList<string> paths, IList<bool> lockedStates)
        {
            if (paths == null || lockedStates == null || paths.Count != lockedStates.Count) return;
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                bool changed = false;
                for (int i = 0; i < paths.Count; i++)
                {
                    string path = paths[i];
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    string key = NormalizePath(path);
                    if (key.Length == 0) continue;
                    Entry e = entries.Find(delegate(Entry x) { return string.Equals(NormalizePath(x.Path), key, StringComparison.Ordinal); });
                    bool want = lockedStates[i];
                    if (e == null)
                    {
                        if (!want) continue;
                        e = new Entry(); e.Path = path; e.Pinned = false; entries.Add(e);
                    }
                    if (e.Locked == want) continue;
                    e.Locked = want;
                    changed = true;
                    if (!e.Locked && !e.Pinned) entries.Remove(e);
                }
                if (changed) Save(entries);
            }
        }

        /// <summary>Clears every unlocked quick pin. Locked pins are permanently kept by every cleanup action.</summary>
        public static int CleanAll()
        {
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                int count = 0;
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Entry e = entries[i];
                    if (!e.Pinned || e.Locked) continue;
                    e.Pinned = false;
                    count++;
                    entries.RemoveAt(i);
                }
                if (count > 0) Save(entries);
                return count;
            }
        }

        /// <summary>Clears unlocked quick pins that have never been opened.</summary>
        public static int CleanUnopened()
        {
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                int count = 0;
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Entry e = entries[i];
                    if (!e.Pinned || e.Locked || e.LastOpenedTicks > 0) continue;
                    e.Pinned = false;
                    count++;
                    entries.RemoveAt(i);
                }
                if (count > 0) Save(entries);
                return count;
            }
        }

        /// <summary>
        /// Clears the earliest-opened <paramref name="count"/> unlocked quick pins. A pin that has
        /// never been opened sorts before opened pins; ties are broken by pin time and then path.
        /// Locked pins are not candidates and do not consume part of the requested count.
        /// </summary>
        public static int CleanOldest(int count)
        {
            if (count <= 0) return 0;
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                List<Entry> pinned = entries.FindAll(delegate(Entry e) { return e.Pinned && !e.Locked; });
                pinned.Sort(delegate(Entry a, Entry b)
                {
                    int c = a.LastOpenedTicks.CompareTo(b.LastOpenedTicks);
                    if (c != 0) return c;
                    c = a.PinnedTicks.CompareTo(b.PinnedTicks);
                    if (c != 0) return c;
                    return string.Compare(a.Path ?? "", b.Path ?? "", StringComparison.OrdinalIgnoreCase);
                });
                if (count > pinned.Count) count = pinned.Count;
                for (int i = 0; i < count; i++)
                {
                    Entry e = pinned[i];
                    e.Pinned = false;
                    entries.Remove(e);
                }
                if (count > 0) Save(entries);
                return count;
            }
        }

        /// <summary>Clears every quick pin except the ones selected as locked in the self-cleanup plugin.</summary>
        public static int CleanExceptLocked()
        {
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                int count = 0;
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Entry e = entries[i];
                    if (!e.Pinned || e.Locked) continue;
                    entries.RemoveAt(i);
                    count++;
                }
                if (count > 0) Save(entries);
                return count;
            }
        }

        /// <summary>Returns the configured keep-set, including entries that are not pinned right now.</summary>
        public static List<string> LoadLockedPaths()
        {
            lock (Gate)
            {
                List<string> result = new List<string>();
                foreach (Entry e in LoadRows()) if (e.Locked) result.Add(e.Path);
                return result;
            }
        }

        /// <summary>Number of pins that a cleanup action is allowed to remove.</summary>
        public static int CountClearable()
        {
            lock (Gate)
            {
                int count = 0;
                foreach (Entry e in LoadRows()) if (e.Pinned && !e.Locked) count++;
                return count;
            }
        }

        public static long LastOpenedTicks(string path)
        {
            lock (Gate)
            {
                Entry e = LoadRows().Find(delegate(Entry x) { return x.Pinned && SamePath(x.Path, path); });
                return e == null ? 0 : e.LastOpenedTicks;
            }
        }

        public static DateTime? LastOpenedUtc(string path)
        {
            long t = LastOpenedTicks(path);
            if (t <= 0) return null;
            try { return new DateTime(t, DateTimeKind.Utc); } catch { return null; }
        }

        /// <summary>Optional housekeeping: removes unlocked pins whose last opening (or pinning) is old enough.</summary>
        public static int AutoCleanup(int days, DateTime utcNow)
        {
            if (days < 1) days = 1;
            lock (Gate)
            {
                List<Entry> entries = LoadRows();
                int removed = 0;
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Entry e = entries[i];
                    if (!e.Pinned || e.Locked) continue;
                    long stamp = e.LastOpenedTicks > 0 ? e.LastOpenedTicks : e.PinnedTicks;
                    if (stamp <= 0) continue;
                    try
                    {
                        if ((utcNow - new DateTime(stamp, DateTimeKind.Utc)).TotalDays >= days)
                        { entries.RemoveAt(i); removed++; }
                    }
                    catch { }
                }
                if (removed > 0) Save(entries);
                return removed;
            }
        }
    }

    /// <summary>Keyboard and mouse binding helpers shared by the hook, settings page and tests.</summary>
    public static class QuickInputBinding
    {
        public static string FormatShortcut(Keys key, bool ctrl, bool alt, bool shift, bool win)
        {
            Keys code = key & Keys.KeyCode;
            if (code == Keys.None || code == Keys.ControlKey || code == Keys.LControlKey || code == Keys.RControlKey
                || code == Keys.Menu || code == Keys.LMenu || code == Keys.RMenu
                || code == Keys.ShiftKey || code == Keys.LShiftKey || code == Keys.RShiftKey
                || code == Keys.LWin || code == Keys.RWin) return "";
            List<string> parts = new List<string>();
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            if (win) parts.Add("Win");
            parts.Add(code.ToString());
            return string.Join("+", parts.ToArray());
        }

        public static string NormalizeShortcut(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string[] parts = value.Trim().Split('+');
            bool ctrl = false, alt = false, shift = false, win = false;
            Keys key = Keys.None;
            foreach (string raw in parts)
            {
                string p = raw.Trim();
                if (p.Length == 0) continue;
                if (string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase) || string.Equals(p, "Control", StringComparison.OrdinalIgnoreCase)) ctrl = true;
                else if (string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase)) alt = true;
                else if (string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase)) shift = true;
                else if (string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase) || string.Equals(p, "Windows", StringComparison.OrdinalIgnoreCase)) win = true;
                else
                {
                    key = ParseKey(p);
                    if (key == Keys.None) return "";
                }
            }
            return FormatShortcut(key, ctrl, alt, shift, win);
        }

        private static Keys ParseKey(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Keys.None;
            Keys parsed;
            if (Enum.TryParse<Keys>(text.Trim(), true, out parsed)) return parsed & Keys.KeyCode;
            try { return ((Keys)new KeysConverter().ConvertFromString(text.Trim())) & Keys.KeyCode; }
            catch { return Keys.None; }
        }

        public static bool IsShortcutDown(string shortcut)
        {
            if (string.IsNullOrWhiteSpace(shortcut)) return false;
            bool ctrl = false, alt = false, shift = false, win = false;
            Keys key = Keys.None;
            foreach (string raw in shortcut.Split('+'))
            {
                string p = raw.Trim();
                if (string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase)) ctrl = true;
                else if (string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase)) alt = true;
                else if (string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase)) shift = true;
                else if (string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase)) win = true;
                else { key = ParseKey(p); if (key == Keys.None) return false; }
            }
            if (key == Keys.None) return false;
            if (ctrl != ((Native.GetAsyncKeyState((int)Keys.ControlKey) & 0x8000) != 0)) return false;
            if (alt != ((Native.GetAsyncKeyState((int)Keys.Menu) & 0x8000) != 0)) return false;
            if (shift != ((Native.GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0)) return false;
            bool winDown = ((Native.GetAsyncKeyState(0x5B) & 0x8000) != 0) || ((Native.GetAsyncKeyState(0x5C) & 0x8000) != 0);
            if (win != winDown) return false;
            return (Native.GetAsyncKeyState((int)key) & 0x8000) != 0;
        }

        public static Keys ShortcutKey(string shortcut)
        {
            if (string.IsNullOrWhiteSpace(shortcut)) return Keys.None;
            foreach (string raw in shortcut.Split('+'))
            {
                string p = raw.Trim();
                if (p.Length == 0 || string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase) || string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase) || string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase)) continue;
                return ParseKey(p);
            }
            return Keys.None;
        }

        public static bool MatchesKeyDown(string shortcut, int virtualKey)
        {
            Keys key = ShortcutKey(shortcut);
            if (key == Keys.None || (int)key != virtualKey) return false;
            return IsShortcutDown(shortcut);
        }

        public static string GrabButtonName(int button)
        {
            if (button == 1) return "鼠标右键";
            if (button == 2) return "鼠标中键";
            if (button == 3) return "鼠标侧键 X1";
            if (button == 4) return "鼠标侧键 X2";
            return "键盘按键";
        }

        public static bool IsModifierKey(Keys key)
        {
            Keys code = key & Keys.KeyCode;
            return code == Keys.ControlKey || code == Keys.LControlKey || code == Keys.RControlKey
                || code == Keys.LShiftKey || code == Keys.RShiftKey || code == Keys.ShiftKey
                || code == Keys.LMenu || code == Keys.RMenu || code == Keys.Menu
                || code == Keys.LWin || code == Keys.RWin || code == Keys.None;
        }

        public static string GrabKeyName(int virtualKey)
        {
            if (virtualKey <= 0) return "键盘按键";
            try { return "按键 " + new KeysConverter().ConvertToString((Keys)virtualKey); }
            catch { return "键盘按键"; }
        }
    }

    /// <summary>Reads the selected items of the foreground File Explorer window without touching the clipboard.</summary>
    public static class ExplorerSelection
    {
        public static List<string> ReadForeground()
        {
            List<string> result = new List<string>();
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return result;
                object shell = Activator.CreateInstance(shellType);
                object windows = shellType.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                IntPtr foreground = Native.GetForegroundWindow();
                IEnumerable view = windows as IEnumerable;
                if (view == null) return result;
                foreach (object window in view)
                {
                    if (window == null) continue;
                    Type wt = window.GetType();
                    try
                    {
                        object hwnd = wt.InvokeMember("HWND", BindingFlags.GetProperty, null, window, null);
                        if (foreground != IntPtr.Zero && hwnd != null && new IntPtr(Convert.ToInt64(hwnd)) != foreground) continue;
                    }
                    catch { }
                    try { ReadFromWindow(window, result); } catch { }
                }
            }
            catch { }
            return result;
        }

        public static List<string> ReadFromWindow(object window, List<string> result)
        {
            if (window == null) return result;
            if (result == null) result = new List<string>();
            try
            {
                Type wt = window.GetType();
                object document = wt.InvokeMember("Document", BindingFlags.GetProperty, null, window, null);
                if (document == null) return result;
                object selected = document.GetType().InvokeMember("SelectedItems", BindingFlags.InvokeMethod, null, document, null);
                IEnumerable items = selected as IEnumerable;
                if (items == null) return result;
                foreach (object item in items)
                {
                    if (item == null) continue;
                    try
                    {
                        string value = item.GetType().InvokeMember("Path", BindingFlags.GetProperty, null, item, null) as string;
                        if (!string.IsNullOrEmpty(value) && (File.Exists(value) || Directory.Exists(value))) result.Add(value);
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }
    }

    /// <summary>Pure arithmetic behind the self-cleanup percentage ring.</summary>
    public static class QuickCleanupPolicy
    {
        public static int InitialCount(int total) { return Math.Max(0, (Math.Max(0, total) + 1) / 2); }
        public static int NextCount(int current, int steps, int total)
        {
            total = Math.Max(0, total);
            current = Math.Max(0, Math.Min(total, current));
            long next = current + (long)steps;
            if (next < 0) next = 0;
            if (next > total) next = total;
            return (int)next;
        }
    }
}
