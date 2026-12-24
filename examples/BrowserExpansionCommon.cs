using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using DesktopTurntable;

namespace DesktopTurntable.Examples
{
    /// <summary>Data for a tab item: selecting tab #Index in the hovered browser window.</summary>
    public sealed class BrowserTabCommand
    {
        public int Index;
    }

    /// <summary>A bookmark node. Url != null means a web page; Url == null means a folder.</summary>
    public sealed class BookmarkNode
    {
        public string Name;
        public string Url;
        public List<BookmarkNode> Children = new List<BookmarkNode>();
        public bool IsFolder { get { return Url == null; } }
    }

    /// <summary>
    /// Shared implementation of the Chrome and Edge expansions. Both plugins are compiled into
    /// their own DLL (ChromeExpansion.dll / EdgeExpansion.dll) so they can be removed separately.
    ///
    /// The second layer of a browser window shows:
    ///   * one item per open tab (releasing selects that tab);
    ///   * one "收藏夹" folder (expandable) holding every bookmark profile's root folders.
    /// Bookmark folders open into sub-folders / web pages, to any depth. More than one page of
    /// items is paged with the mouse wheel / PageUp / PageDown by the host.
    ///
    /// Bookmarks are ON by default. Create an empty file named "browser-bookmarks.off" in
    /// %LOCALAPPDATA%\DesktopTurntable to hide the 收藏夹 folder; delete it to turn them back on.
    /// </summary>
    public abstract class BrowserExpansionBase : WheelExpansion
    {
        protected abstract string ProcessName { get; }
        protected abstract string UserDataSubDir { get; }

        private const string FolderSvg =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 48 48\">" +
            "<path fill=\"#F5B83D\" stroke=\"#E09A1A\" stroke-width=\"2\" d=\"M5 11a3 3 0 0 1 3-3h11l5 5h16a3 3 0 0 1 3 3v22a3 3 0 0 1-3 3H8a3 3 0 0 1-3-3z\"/>" +
            "<path fill=\"#FFD45E\" d=\"M8 18h32v20a3 3 0 0 1-3 3H11a3 3 0 0 1-3-3z\"/></svg>";

        private const string StarSvg =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 48 48\">" +
            "<path fill=\"#F7C948\" stroke=\"#E0A01A\" stroke-width=\"2\" stroke-linejoin=\"round\" d=\"M24 5l5.6 11.7 12.9 1.8-9.4 9 2.3 12.8L24 34.2 12.6 40.3l2.3-12.8-9.4-9 12.9-1.8z\"/></svg>";

        public override bool Matches(WheelExpansionContext context)
        {
            return context != null && string.Equals(context.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase);
        }

        private static string LocalAppData
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        }

        private static bool BookmarksEnabled
        {
            get
            {
                try { return !File.Exists(Path.Combine(LocalAppData, @"DesktopTurntable\browser-bookmarks.off")); }
                catch { return true; }
            }
        }

        private string UserDataDirectory
        {
            get { return Path.Combine(LocalAppData, UserDataSubDir); }
        }

        private static string DefaultBrowserIcon(WheelExpansionContext context)
        {
            try
            {
                if (context != null && !string.IsNullOrEmpty(context.ProcessPath) && File.Exists(context.ProcessPath))
                    return context.ProcessPath;
            }
            catch { }
            return null;
        }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            List<WheelExpansionItem> items = new List<WheelExpansionItem>();
            if (context == null) return items;
            string defaultIcon = DefaultBrowserIcon(context);

            // ---- 1. Open tabs of this browser window (UI Automation, same helper as before the
            //         built-in expansion became plugins). BrowserTabs.GetTabs briefly restores a
            //         minimized window without activation just for the UIA query.
            List<BrowserTabInfo> tabs = null;
            try { tabs = BrowserTabs.GetTabs(context.WindowHandle); }
            catch { tabs = null; }
            if (tabs != null)
            {
                for (int i = 0; i < tabs.Count && items.Count < 60; i++)
                {
                    BrowserTabInfo tab = tabs[i];
                    if (tab == null) continue;
                    WheelExpansionItem item = new WheelExpansionItem();
                    item.Title = string.IsNullOrEmpty(tab.Title) ? ("标签页 " + (tab.Index + 1)) : tab.Title;
                    BrowserTabCommand command = new BrowserTabCommand();
                    command.Index = tab.Index;
                    item.Data = command;
                    byte[] icon = null;
                    try { icon = BrowserFaviconCache.FaviconForTabTitle(UserDataDirectory, tab.Title); }
                    catch { icon = null; }
                    if (icon != null && icon.Length > 0) item.IconPng = icon;
                    else item.IconPath = defaultIcon;
                    items.Add(item);
                }
            }

            // ---- 2. Bookmarks folder (default on; turn off with browser-bookmarks.off)
            if (BookmarksEnabled && items.Count < 59)
            {
                try
                {
                    BookmarkNode root = BrowserBookmarks.LoadTree(UserDataDirectory);
                    if (root != null && root.Children.Count > 0)
                    {
                        WheelExpansionItem bm = new WheelExpansionItem();
                        bm.Title = "收藏夹";
                        bm.IconSvg = StarSvg;
                        bm.Expandable = true;
                        bm.Data = root;
                        items.Add(bm);
                    }
                }
                catch { }
            }
            return items;
        }

        public override IList<WheelExpansionItem> ExpandItem(WheelExpansionContext context, WheelExpansionItem item)
        {
            BookmarkNode folder = item == null ? null : item.Data as BookmarkNode;
            if (folder == null || !folder.IsFolder) return null;
            List<WheelExpansionItem> items = new List<WheelExpansionItem>();
            string defaultIcon = DefaultBrowserIcon(context);
            for (int i = 0; i < folder.Children.Count && items.Count < 60; i++)
            {
                BookmarkNode node = folder.Children[i];
                if (node == null) continue;
                WheelExpansionItem child = new WheelExpansionItem();
                child.Title = string.IsNullOrEmpty(node.Name) ? (node.IsFolder ? "未命名文件夹" : "未命名网页") : node.Name;
                child.Data = node;
                if (node.IsFolder)
                {
                    child.Expandable = true;
                    child.IconSvg = FolderSvg;
                }
                else
                {
                    byte[] icon = null;
                    try { icon = BrowserFaviconCache.FaviconForUrl(UserDataDirectory, node.Url); }
                    catch { icon = null; }
                    if (icon != null && icon.Length > 0) child.IconPng = icon;
                    else child.IconPath = defaultIcon;
                }
                items.Add(child);
            }
            return items;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            if (context == null || item == null) return;
            BrowserTabCommand tab = item.Data as BrowserTabCommand;
            if (tab != null)
            {
                try { BrowserTabs.SelectTab(context.WindowHandle, tab.Index); }
                catch { }
                return;
            }
            BookmarkNode node = item.Data as BookmarkNode;
            if (node != null && !node.IsFolder && !string.IsNullOrEmpty(node.Url))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(node.Url);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch { }
            }
            // Releasing on a folder does nothing: folders open by hovering (0.5 s).
        }
    }

    /// <summary>Reads Chrome/Edge "Bookmarks" JSON files (all profiles) into a virtual folder tree.</summary>
    internal static class BrowserBookmarks
    {
        private static readonly string[] RootKeys = new string[] { "bookmark_bar", "other", "synced" };

        public static BookmarkNode LoadTree(string userDataDir)
        {
            if (string.IsNullOrEmpty(userDataDir) || !Directory.Exists(userDataDir)) return null;
            List<KeyValuePair<string, List<BookmarkNode>>> profiles = new List<KeyValuePair<string, List<BookmarkNode>>>();
            string[] dirs;
            try { dirs = Directory.GetDirectories(userDataDir); }
            catch { return null; }
            for (int i = 0; i < dirs.Length; i++)
            {
                string bookmarks = Path.Combine(dirs[i], "Bookmarks");
                if (!File.Exists(bookmarks)) continue;
                List<BookmarkNode> roots = null;
                try { roots = ReadProfile(bookmarks); }
                catch { roots = null; }
                if (roots != null && roots.Count > 0)
                    profiles.Add(new KeyValuePair<string, List<BookmarkNode>>(Path.GetFileName(dirs[i]), roots));
            }
            if (profiles.Count == 0) return null;
            BookmarkNode all = new BookmarkNode();
            all.Name = "收藏夹";
            for (int p = 0; p < profiles.Count; p++)
            {
                List<BookmarkNode> roots = profiles[p].Value;
                for (int r = 0; r < roots.Count; r++)
                {
                    BookmarkNode root = roots[r];
                    if (profiles.Count > 1)
                        root.Name = root.Name + " · " + profiles[p].Key;
                    all.Children.Add(root);
                }
            }
            return all.Children.Count > 0 ? all : null;
        }

        private static List<BookmarkNode> ReadProfile(string bookmarksPath)
        {
            string text = File.ReadAllText(bookmarksPath, Encoding.UTF8);
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> doc = js.Deserialize<Dictionary<string, object>>(text);
            List<BookmarkNode> roots = new List<BookmarkNode>();
            if (doc == null) return roots;
            object rootsObj;
            if (!doc.TryGetValue("roots", out rootsObj)) return roots;
            IDictionary rootsDict = rootsObj as IDictionary;
            if (rootsDict == null) return roots;
            for (int k = 0; k < RootKeys.Length; k++)
            {
                object raw;
                if (!rootsDict.Contains(RootKeys[k])) continue;
                raw = rootsDict[RootKeys[k]];
                BookmarkNode node = ParseNode(raw);
                if (node == null || !node.IsFolder) continue;
                if (node.Children.Count == 0 && RootKeys[k] == "synced") continue;
                if (node.Children.Count == 0) continue;
                if (string.IsNullOrEmpty(node.Name)) node.Name = RootKeys[k];
                roots.Add(node);
            }
            return roots;
        }

        private static BookmarkNode ParseNode(object raw)
        {
            IDictionary dict = raw as IDictionary;
            if (dict == null) return null;
            BookmarkNode node = new BookmarkNode();
            object v;
            if (dict.Contains("name") && (v = dict["name"]) != null) node.Name = Convert.ToString(v);
            string type = "";
            if (dict.Contains("type") && (v = dict["type"]) != null) type = Convert.ToString(v);
            if (type == "url")
            {
                if (dict.Contains("url") && (v = dict["url"]) != null) node.Url = Convert.ToString(v);
                else return null;
            }
            else
            {
                object childrenObj;
                if (dict.Contains("children") && (childrenObj = dict["children"]) != null)
                {
                    IList arr = childrenObj as IList;
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Count; i++)
                        {
                            BookmarkNode c = ParseNode(arr[i]);
                            if (c != null) node.Children.Add(c);
                        }
                    }
                }
            }
            return node;
        }
    }

    /// <summary>
    /// Reads the browser's Favicons SQLite database (winsqlite3.dll, fixed copy) and its History
    /// (title -> URL) to give tab / bookmark items their real page favicon. Results are cached
    /// for a short while, keyed by the user-data directory. Anything missing simply returns null
    /// and the caller falls back to the browser executable's icon.
    /// </summary>
    internal static class BrowserFaviconCache
    {
        private sealed class CacheEntry
        {
            public DateTime LoadedAt;
            public Dictionary<string, int> Mapping;
            public Dictionary<string, int> Hosts;
            public Dictionary<int, byte[]> Bitmaps;
            public Dictionary<string, string> TitleToUrl;
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, CacheEntry> Entries = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(90);

        public static byte[] FaviconForTabTitle(string userDataDir, string title)
        {
            if (string.IsNullOrEmpty(userDataDir) || string.IsNullOrEmpty(title)) return null;
            CacheEntry entry = GetEntry(userDataDir);
            if (entry == null || entry.TitleToUrl == null) return null;
            string url = null;
            if (!entry.TitleToUrl.TryGetValue(title, out url))
            {
                // Tabs sometimes carry trailing/leading whitespace or a memory-saving suffix.
                string clean = title.Trim();
                if (!entry.TitleToUrl.TryGetValue(clean, out url)) return null;
            }
            if (string.IsNullOrEmpty(url)) return null;
            return FaviconForUrlCore(entry, url);
        }

        public static byte[] FaviconForUrl(string userDataDir, string url)
        {
            if (string.IsNullOrEmpty(userDataDir) || string.IsNullOrEmpty(url)) return null;
            CacheEntry entry = GetEntry(userDataDir);
            if (entry == null) return null;
            return FaviconForUrlCore(entry, url);
        }

        private static byte[] FaviconForUrlCore(CacheEntry entry, string url)
        {
            if (entry.Mapping == null || entry.Bitmaps == null) return null;
            string u = url.Trim().ToLowerInvariant();
            int id;
            if (entry.Mapping.TryGetValue(u, out id)) return GetIcon(entry, id);
            string alt = u.EndsWith("/") ? u.TrimEnd('/') : u + "/";
            if (entry.Mapping.TryGetValue(alt, out id)) return GetIcon(entry, id);
            if (entry.Hosts != null)
            {
                string host = null;
                try { host = new Uri(u).Host.ToLowerInvariant(); } catch { }
                if (!string.IsNullOrEmpty(host))
                {
                    if (entry.Hosts.TryGetValue(host, out id)) return GetIcon(entry, id);
                    if (host.StartsWith("www.") && entry.Hosts.TryGetValue(host.Substring(4), out id)) return GetIcon(entry, id);
                    if (entry.Hosts.TryGetValue("www." + host, out id)) return GetIcon(entry, id);
                }
            }
            return null;
        }

        private static byte[] GetIcon(CacheEntry entry, int id)
        {
            byte[] data;
            if (entry.Bitmaps.TryGetValue(id, out data)) return data;
            return null;
        }

        private static CacheEntry GetEntry(string userDataDir)
        {
            string favicons = Path.Combine(userDataDir, "Default", "Favicons");
            string history = Path.Combine(userDataDir, "Default", "History");
            DateTime favStamp = File.Exists(favicons) ? File.GetLastWriteTimeUtc(favicons) : DateTime.MinValue;
            DateTime histStamp = File.Exists(history) ? File.GetLastWriteTimeUtc(history) : DateTime.MinValue;
            lock (Gate)
            {
                CacheEntry e;
                if (Entries.TryGetValue(userDataDir, out e) && e.LoadedAt > DateTime.UtcNow - Ttl)
                    return e;
                e = new CacheEntry();
                e.LoadedAt = DateTime.UtcNow;
                try { if (File.Exists(favicons)) LoadFavicons(favicons, e); }
                catch { }
                try { if (File.Exists(history)) LoadHistory(history, e); }
                catch { }
                Entries[userDataDir] = e;
                return e;
            }
        }

        private static void LoadFavicons(string path, CacheEntry e)
        {
            e.Mapping = new Dictionary<string, int>(StringComparer.Ordinal);
            e.Hosts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            e.Bitmaps = new Dictionary<int, byte[]>();
            using (SqliteDb db = SqliteDb.OpenCopy(path))
            {
                if (db == null) return;
                db.Query("SELECT page_url, icon_id FROM icon_mapping", delegate(IntPtr stmt)
                {
                    string url = SqliteDb.ColumnText(stmt, 0);
                    int id = SqliteDb.ColumnInt(stmt, 1);
                    if (string.IsNullOrEmpty(url)) return;
                    string key = url.Trim().ToLowerInvariant();
                    if (!e.Mapping.ContainsKey(key)) e.Mapping[key] = id;
                    try
                    {
                        string host = new Uri(key).Host.ToLowerInvariant();
                        if (!string.IsNullOrEmpty(host) && !e.Hosts.ContainsKey(host)) e.Hosts[host] = id;
                    }
                    catch { }
                });
                Dictionary<int, int> widths = new Dictionary<int, int>();
                db.Query("SELECT icon_id, width, image_data FROM favicon_bitmaps WHERE image_data IS NOT NULL", delegate(IntPtr stmt)
                {
                    int id = SqliteDb.ColumnInt(stmt, 0);
                    int width = SqliteDb.ColumnInt(stmt, 1);
                    byte[] data = SqliteDb.ColumnBlob(stmt, 2);
                    if (data == null || data.Length == 0) return;
                    int old;
                    if (e.Bitmaps.ContainsKey(id) && widths.TryGetValue(id, out old) && old >= width) return;
                    e.Bitmaps[id] = data;
                    widths[id] = width;
                });
            }
        }

        private static void LoadHistory(string path, CacheEntry e)
        {
            e.TitleToUrl = new Dictionary<string, string>(StringComparer.Ordinal);
            using (SqliteDb db = SqliteDb.OpenCopy(path))
            {
                if (db == null) return;
                db.Query("SELECT title, url FROM urls WHERE title IS NOT NULL AND title <> '' ORDER BY last_visit_time DESC", delegate(IntPtr stmt)
                {
                    string title = SqliteDb.ColumnText(stmt, 0);
                    string url = SqliteDb.ColumnText(stmt, 1);
                    if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(url)) return;
                    if (!e.TitleToUrl.ContainsKey(title)) e.TitleToUrl[title] = url;
                });
            }
        }
    }

    /// <summary>Tiny read-only wrapper around the Windows-bundled winsqlite3.dll.</summary>
    internal sealed class SqliteDb : IDisposable
    {
        private const string Dll = "winsqlite3.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int nByte, out IntPtr stmt, IntPtr tail);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr stmt, int col);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_blob(IntPtr stmt, int col);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_column_int64(IntPtr stmt, int col);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        private IntPtr _db;
        private string _tempFile;

        public static SqliteDb OpenCopy(string source)
        {
            SqliteDb result = new SqliteDb();
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "dt_browser_" + Guid.NewGuid().ToString("N") + ".db");
                File.Copy(source, tmp, true);
                result._tempFile = tmp;
                byte[] name = Encoding.UTF8.GetBytes(tmp);
                byte[] namez = new byte[name.Length + 1];
                Buffer.BlockCopy(name, 0, namez, 0, name.Length);
                IntPtr db;
                int rc = sqlite3_open_v2(namez, out db, 1, IntPtr.Zero); // SQLITE_OPEN_READONLY
                if (rc != 0) { if (db != IntPtr.Zero) sqlite3_close_v2(db); result.Dispose(); return null; }
                result._db = db;
                return result;
            }
            catch
            {
                result.Dispose();
                return null;
            }
        }

        public delegate void RowHandler(IntPtr stmt);

        public void Query(string sql, RowHandler handler)
        {
            if (_db == IntPtr.Zero || handler == null) return;
            byte[] q = Encoding.UTF8.GetBytes(sql);
            IntPtr stmt;
            if (sqlite3_prepare_v2(_db, q, q.Length, out stmt, IntPtr.Zero) != 0 || stmt == IntPtr.Zero) return;
            try
            {
                while (sqlite3_step(stmt) == 100) handler(stmt);
            }
            finally { sqlite3_finalize(stmt); }
        }

        public static string ColumnText(IntPtr stmt, int col)
        {
            IntPtr p = sqlite3_column_text(stmt, col);
            int len = sqlite3_column_bytes(stmt, col);
            if (p == IntPtr.Zero || len <= 0) return null;
            byte[] buf = new byte[len];
            Marshal.Copy(p, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        public static byte[] ColumnBlob(IntPtr stmt, int col)
        {
            IntPtr p = sqlite3_column_blob(stmt, col);
            int len = sqlite3_column_bytes(stmt, col);
            if (p == IntPtr.Zero || len <= 0) return null;
            byte[] buf = new byte[len];
            Marshal.Copy(p, buf, 0, len);
            return buf;
        }

        public static int ColumnInt(IntPtr stmt, int col)
        {
            return (int)sqlite3_column_int64(stmt, col);
        }

        public void Dispose()
        {
            if (_db != IntPtr.Zero) { try { sqlite3_close_v2(_db); } catch { } _db = IntPtr.Zero; }
            if (_tempFile != null) { try { File.Delete(_tempFile); } catch { } _tempFile = null; }
        }
    }
}
