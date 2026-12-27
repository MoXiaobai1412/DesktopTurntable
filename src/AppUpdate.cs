using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>Version of the desktop application itself (plugins and effects have their own versions).</summary>
    internal static class AppVersion
    {
        public const string Current = "1.10.2";
        public static readonly string GitHubOwner = "MoXiaobai1412";
        public static readonly string GitHubRepo = "DesktopTurntable";
        public static string ReleasesPage { get { return "https://github.com/" + GitHubOwner + "/" + GitHubRepo + "/releases"; } }
    }

    internal static class VersionMath
    {
        /// <summary>Parses "v1.5.0" / "1.5.0" into a comparable numeric version. Non-numeric suffixes are ignored.</summary>
        public static bool TryParse(string text, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(text)) return false;
            Match m = Regex.Match(text.Trim(), @"^[vV]?(\d+(?:\.\d+){0,3})");
            if (!m.Success) return false;
            try { version = Version.Parse(m.Groups[1].Value); return true; }
            catch { return false; }
        }

        public static bool IsNewer(string available, string current)
        {
            Version a, c;
            if (!TryParse(available, out a) || !TryParse(current, out c)) return false;
            return Normalize(a) > Normalize(c);
        }

        private static Version Normalize(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }
    }

    internal sealed class UpdateInfo
    {
        public string Version;
        public string Tag;
        public string Title;
        public string Notes;
        public string PageUrl;
        public string DownloadUrl;
        public string ChecksumUrl;
        public string Sha256;
        public DateTime PublishedAt;
        public bool IsNewer { get { return VersionMath.IsNewer(Version, AppVersion.Current); } }
    }

    internal sealed class MarketItem
    {
        public string Id;
        public string Kind;
        public string Name;
        public string Version;
        public string Description;
        public string FileName;
        public string Url;
        public string Sha256;
        public long Size;
        /// <summary>Catalog residency:"resident" marks an always-available wheel-space plugin.</summary>
        public bool Resident;
        public bool IsEffect { get { return string.Equals(Kind, "effect", StringComparison.OrdinalIgnoreCase); } }
        public string InstallPath
        {
            get { return Path.Combine(IsEffect ? BackdropEffectRegistry.EffectsDirectory : WheelExpansionRegistry.ExpansionsDirectory, FileName); }
        }
    }

    internal enum MarketItemState
    {
        NotInstalled = 0,
        Installed = 1,
        UpdateAvailable = 2,
        NameConflict = 3
    }

    /// <summary>A plugin that is currently discovered on this machine (used for duplicate-name detection).</summary>
    internal sealed class InstalledPluginRef
    {
        public string Id = "";
        public string DisplayName = "";
        public string Source = "";
    }

    /// <summary>Evaluation of one marketplace item against the locally installed plugins.</summary>
    internal sealed class MarketEvaluation
    {
        public MarketItem Item;
        public MarketItemState State = MarketItemState.NotInstalled;
        public string ExistingSource = "";
        public string Reason = "";

        public bool Installed { get { return State == MarketItemState.Installed || State == MarketItemState.UpdateAvailable; } }
        public bool UpdateAvailable { get { return State == MarketItemState.UpdateAvailable; } }
        public bool Conflict { get { return State == MarketItemState.NameConflict; } }
        public bool CanSelect { get { return State != MarketItemState.NameConflict; } }
    }

    internal static class UpdateService
    {
        public static string ReleaseApiUrl = "https://api.github.com/repos/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/releases/latest";
        public static string GitHubReleasesBase = "https://github.com/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/releases/download/";
        public static string CatalogUrl = "https://raw.githubusercontent.com/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/main/marketplace/catalog.json";
        public static string ReleasesLatestUrl = "https://github.com/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/releases/latest";
        public static string ReleasesAtomUrl = "https://github.com/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/releases.atom";

        public static string UpdatesDirectory
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(root, "DesktopTurntable"), "updates");
            }
        }

        static UpdateService()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }
            catch { }
        }

        /// <summary>WebClient with bounded timeouts so a blocked network can never freeze the update check.</summary>
        private sealed class TimeoutWebClient : WebClient
        {
            private readonly int _timeoutMs;
            public TimeoutWebClient(int timeoutMs) { _timeoutMs = timeoutMs; }

            protected override WebRequest GetWebRequest(Uri address)
            {
                WebRequest request = base.GetWebRequest(address);
                HttpWebRequest http = request as HttpWebRequest;
                if (http != null && _timeoutMs > 0)
                {
                    http.Timeout = _timeoutMs;
                    http.ReadWriteTimeout = _timeoutMs;
                }
                return request;
            }
        }

        public static string DownloadString(string url)
        {
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(url)) candidates.Add(url);
            string mirror = JsDelivrMirror(url);
            if (mirror.Length > 0) candidates.Add(mirror);
            Exception last = null;
            for (int round = 0; round < 2 && candidates.Count > 0; round++)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    try
                    {
                        using (TimeoutWebClient wc = new TimeoutWebClient(15000))
                        {
                            wc.Encoding = Encoding.UTF8;
                            wc.Headers[HttpRequestHeader.UserAgent] = "DesktopTurntable/" + AppVersion.Current;
                            wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json, application/json, */*";
                            return wc.DownloadString(candidates[i]);
                        }
                    }
                    catch (Exception ex) { last = ex; }
                }
            }
            if (last != null) throw new WebException("请求失败：" + last.Message, last);
            return "";
        }

        public static void DownloadToFile(string url, string path)
        {
            DownloadToFile(url, path, null);
        }

        /// <summary>Downloads a single URL to disk, reporting received/total bytes as chunks arrive.</summary>
        private static void DownloadOnce(string url, string path, Action<long, long> progress)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = 15000;
            request.ReadWriteTimeout = 30000;
            request.AllowAutoRedirect = true;
            request.UserAgent = "DesktopTurntable/" + AppVersion.Current;
            using (WebResponse response = request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (input == null) throw new WebException("服务器没有返回文件内容。");
                long total = response.ContentLength;
                if (total <= 0)
                {
                    HttpWebResponse httpResponse = response as HttpWebResponse;
                    string length = httpResponse == null ? null : httpResponse.Headers["Content-Length"];
                    long parsed;
                    if (long.TryParse(length, out parsed) && parsed > 0) total = parsed;
                }
                byte[] buffer = new byte[65536];
                long received = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    received += read;
                    if (progress != null) progress(received, total);
                }
                output.Flush();
            }
        }

        public static void DownloadToFile(string url, string path, Action<long, long> progress)
        {
            // raw.githubusercontent.com occasionally answers binary requests with a
            // cached 503 while the small JSON catalogue still loads. Retry the
            // canonical URL, and for repository files fall back to the jsDelivr
            // CDN mirror (same bytes, verified by SHA-256 before installation).
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(url)) candidates.Add(url);
            string mirror = JsDelivrMirror(url);
            if (mirror.Length > 0) candidates.Add(mirror);

            Exception last = null;
            for (int round = 0; round < 2 && candidates.Count > 0; round++)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    try
                    {
                        DownloadOnce(candidates[i], path, progress);
                        return;
                    }
                    catch (Exception ex)
                    {
                        last = ex;
                        try { if (File.Exists(path)) File.Delete(path); } catch { }
                        if (round == 0 && i + 1 < candidates.Count) continue;
                    }
                }
            }
            if (last != null) throw new WebException("下载失败：" + last.Message, last);
        }

        /// <summary>
        /// Live, API-backed URL for a file in this repository. The raw host and
        /// jsDelivr's mutable @main alias can disagree for hours after a push (and
        /// raw is unreliable from .NET Framework on some networks), so the store
        /// reads the current contents through the GitHub API instead.
        /// </summary>
        public static string GitHubContentsUrl(string repositoryPath)
        {
            return "https://api.github.com/repos/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo +
                "/contents/" + (repositoryPath ?? "").TrimStart('/');
        }

        public static bool IsGitHubContentsUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            try
            {
                Uri uri = new Uri(url);
                if (!string.Equals(uri.Host, "api.github.com", StringComparison.OrdinalIgnoreCase)) return false;
                string prefix = "/repos/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/contents/";
                return uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>Adds the branch and a per-request cache-buster; exposed for offline tests.</summary>
        public static string GitHubContentsRequestUrl(string url)
        {
            string request = (url ?? "").Trim();
            bool hasQuery = request.IndexOf('?') >= 0;
            string separator = hasQuery ? "&" : "?";
            if (request.IndexOf("ref=", StringComparison.OrdinalIgnoreCase) < 0)
            {
                request += separator + "ref=main";
                separator = "&";
            }
            return request + separator + "t=" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        }

        private static void PrepareGitHubContentsClient(TimeoutWebClient wc)
        {
            wc.Encoding = Encoding.UTF8;
            wc.Headers[HttpRequestHeader.UserAgent] = "DesktopTurntable/" + AppVersion.Current;
            wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github.raw+json";
            wc.Headers["X-GitHub-Api-Version"] = "2022-11-28";
        }

        /// <summary>Reads a UTF-8 file through the GitHub contents API (never the stale CDN alias).</summary>
        public static string DownloadGitHubContentsString(string url)
        {
            try
            {
                using (TimeoutWebClient wc = new TimeoutWebClient(15000))
                {
                    PrepareGitHubContentsClient(wc);
                    return wc.DownloadString(GitHubContentsRequestUrl(url));
                }
            }
            catch (Exception ex)
            {
                throw new WebException("读取 GitHub 仓库内容失败：" + ex.Message, ex);
            }
        }

        /// <summary>Downloads a repository file through the GitHub contents API.</summary>
        public static void DownloadGitHubContentsToFile(string url, string path)
        {
            try
            {
                using (TimeoutWebClient wc = new TimeoutWebClient(30000))
                {
                    PrepareGitHubContentsClient(wc);
                    wc.DownloadFile(GitHubContentsRequestUrl(url), path);
                }
            }
            catch (Exception ex)
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
                throw new WebException("读取 GitHub 仓库文件失败：" + ex.Message, ex);
            }
        }

        /// <summary>Maps a GitHub raw file URL to its jsDelivr CDN equivalent, or returns "".</summary>
        internal static string JsDelivrMirror(string url)
        {
            const string prefix = "https://raw.githubusercontent.com/";
            if (string.IsNullOrEmpty(url) || !url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return "";
            string rest = url.Substring(prefix.Length);
            string[] parts = rest.Split(new char[] { '/' }, 4);
            if (parts.Length < 4 || parts[0].Length == 0 || parts[1].Length == 0 || parts[2].Length == 0 || parts[3].Length == 0) return "";
            return "https://cdn.jsdelivr.net/gh/" + parts[0] + "/" + parts[1] + "@" + parts[2] + "/" + parts[3];
        }

        /// <summary>Parses the subset of GitHub release JSON the updater needs. Exposed for offline tests.</summary>
        public static UpdateInfo ParseRelease(string json, string expectedDownloadUrlPrefix)
        {
            if (string.IsNullOrEmpty(json)) throw new InvalidDataException("GitHub 返回了空内容。");
            string tag = JsonString(json, "tag_name");
            if (string.IsNullOrEmpty(tag)) throw new InvalidDataException("GitHub Release 缺少 tag_name。");
            UpdateInfo info = new UpdateInfo();
            info.Tag = tag.Trim();
            Version parsed;
            if (!VersionMath.TryParse(info.Tag, out parsed)) throw new InvalidDataException("发行版本号无法识别：" + info.Tag);
            info.Version = parsed.ToString();
            info.Title = JsonString(json, "name");
            info.Notes = JsonString(json, "body");
            info.PageUrl = JsonString(json, "html_url");
            string date = JsonString(json, "published_at");
            DateTime dt;
            if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt)) info.PublishedAt = dt;
            foreach (Match m in Regex.Matches(json, @"\{[^{}]*""name""\s*:\s*""[^""]+""[^{}]*""browser_download_url""\s*:\s*""[^""]+""[^{}]*\}"))
            {
                string name = JsonString(m.Value, "name");
                string url = JsonString(m.Value, "browser_download_url");
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url)) continue;
                if (string.Equals(name, "DesktopTurntable.exe", StringComparison.OrdinalIgnoreCase)) info.DownloadUrl = url;
                if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) info.ChecksumUrl = url;
            }
            if (string.IsNullOrEmpty(info.DownloadUrl) && !string.IsNullOrEmpty(expectedDownloadUrlPrefix))
                info.DownloadUrl = expectedDownloadUrlPrefix.TrimEnd('/') + "/" + info.Tag + "/DesktopTurntable.exe";
            if (string.IsNullOrEmpty(info.ChecksumUrl) && !string.IsNullOrEmpty(info.DownloadUrl))
                info.ChecksumUrl = info.DownloadUrl.Substring(0, info.DownloadUrl.LastIndexOf('/') + 1) + "SHA256SUMS.txt";
            if (string.IsNullOrEmpty(info.PageUrl)) info.PageUrl = AppVersion.ReleasesPage;
            return info;
        }

        public static string JsonString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
            Match m = Regex.Match(json, @"""" + Regex.Escape(key) + @"""\s*:\s*""((?:\\.|[^""\\])*)""");
            if (!m.Success) return "";
            try { return Regex.Unescape(m.Groups[1].Value); } catch { return m.Groups[1].Value; }
        }

        public static string ParseChecksum(string text, string fileName)
        {
            if (string.IsNullOrEmpty(text)) return "";
            foreach (string raw in text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.StartsWith("#")) continue;
                Match m = Regex.Match(line, @"^([0-9a-fA-F]{64})\s+\*?(.+)$");
                if (!m.Success) continue;
                string name = m.Groups[2].Value.Trim();
                try { name = Path.GetFileName(name); } catch { }
                if (string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase)) return m.Groups[1].Value.ToLowerInvariant();
            }
            return "";
        }

        /// <summary>
        /// Asks github.com/releases/latest where the newest published release lives. This is a plain web
        /// redirect and is not subject to the 60 requests/hour unauthenticated GitHub API rate limit.
        /// Returns "" when the repository has no published release yet.
        /// </summary>
        public static string ResolveLatestReleaseTag()
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(ReleasesLatestUrl);
            request.UserAgent = "DesktopTurntable/" + AppVersion.Current;
            request.Accept = "text/html,application/xhtml+xml";
            request.AllowAutoRedirect = true;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            {
                Uri finalUri = response.ResponseUri;
                string path = finalUri == null ? "" : finalUri.AbsolutePath;
                const string marker = "/releases/tag/";
                int idx = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return "";
                return Uri.UnescapeDataString(path.Substring(idx + marker.Length).Trim('/'));
            }
        }

        private static string AtomEntryTag(string entry, string link)
        {
            string tag = "";
            if (!string.IsNullOrEmpty(link))
            {
                int idx = link.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) tag = Uri.UnescapeDataString(link.Substring(idx + "/releases/tag/".Length).Trim('/'));
            }
            if (tag.Length == 0)
            {
                Match idMatch = Regex.Match(entry, @"<id>\s*([^<]+?)\s*</id>", RegexOptions.IgnoreCase);
                if (idMatch.Success)
                {
                    string id = idMatch.Groups[1].Value;
                    int idx = id.LastIndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0) tag = Uri.UnescapeDataString(id.Substring(idx + "/releases/tag/".Length).Trim('/'));
                }
            }
            return tag;
        }

        /// <summary>
        /// Parses the public releases.atom feed (not rate limited like the REST API) into an UpdateInfo.
        /// When preferredTag is given, only the entry for that tag is used; otherwise the newest entry is used.
        /// Returns null when no usable entry exists. Exposed for offline tests.
        /// </summary>
        public static UpdateInfo ParseAtomRelease(string atom, string preferredTag, string expectedDownloadUrlPrefix)
        {
            if (string.IsNullOrEmpty(atom)) return null;
            MatchCollection entries = Regex.Matches(atom, @"<entry\b[\s\S]*?</entry>", RegexOptions.IgnoreCase);
            if (entries.Count == 0) return null;
            string wanted = (preferredTag ?? "").Trim().Trim('/');
            string entry = null;
            string tag = "";
            for (int i = 0; i < entries.Count; i++)
            {
                string candidate = entries[i].Value;
                string link = Regex.Match(candidate, @"<link\b[^>]*href=""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
                link = WebUtility.HtmlDecode(link);
                string candidateTag = AtomEntryTag(candidate, link);
                if (wanted.Length > 0)
                {
                    if (string.Equals(candidateTag, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = candidate;
                        tag = candidateTag;
                        break;
                    }
                }
                else if (i == 0)
                {
                    entry = candidate;
                    tag = candidateTag;
                    break;
                }
            }
            if (entry == null) return null;
            Version parsed;
            if (!VersionMath.TryParse(tag, out parsed)) return null;

            string title = Regex.Match(entry, @"<title\b[^>]*>([\s\S]*?)</title>", RegexOptions.IgnoreCase).Groups[1].Value;
            title = WebUtility.HtmlDecode(title).Trim();
            string content = Regex.Match(entry, @"<content\b[^>]*>([\s\S]*?)</content>", RegexOptions.IgnoreCase).Groups[1].Value;
            string notes = WebUtility.HtmlDecode(content);
            notes = Regex.Replace(notes, @"<[^>]+>", " ");
            notes = WebUtility.HtmlDecode(notes);
            notes = Regex.Replace(notes, @"\s+", " ").Trim();
            string updated = Regex.Match(entry, @"<updated>\s*([^<]+?)\s*</updated>", RegexOptions.IgnoreCase).Groups[1].Value;
            string linkHref = WebUtility.HtmlDecode(Regex.Match(entry, @"<link\b[^>]*href=""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value);

            UpdateInfo info = new UpdateInfo();
            info.Tag = tag;
            info.Version = parsed.ToString();
            info.Title = title.Length > 0 ? title : "v" + parsed;
            info.Notes = notes.Length > 4000 ? notes.Substring(0, 4000) : notes;
            info.PageUrl = linkHref.Length > 0 ? linkHref : AppVersion.ReleasesPage + "/tag/" + Uri.EscapeDataString(tag);
            DateTime dt;
            if (!string.IsNullOrEmpty(updated) && DateTime.TryParse(updated, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt)) info.PublishedAt = dt;
            string prefix = (expectedDownloadUrlPrefix ?? "").TrimEnd('/');
            info.DownloadUrl = prefix + "/" + Uri.EscapeDataString(tag) + "/DesktopTurntable.exe";
            info.ChecksumUrl = prefix + "/" + Uri.EscapeDataString(tag) + "/SHA256SUMS.txt";
            return info;
        }

        /// <summary>Minimal UpdateInfo derived from a tag alone (used when only the latest-release redirect is reachable).</summary>
        public static UpdateInfo BuildReleaseFromTag(string tag, string expectedDownloadUrlPrefix)
        {
            UpdateInfo info = new UpdateInfo();
            info.Tag = (tag ?? "").Trim();
            Version parsed;
            if (!VersionMath.TryParse(info.Tag, out parsed)) throw new InvalidDataException("发行版本号无法识别：" + info.Tag);
            info.Version = parsed.ToString();
            info.Title = "v" + parsed;
            info.Notes = "";
            info.PageUrl = AppVersion.ReleasesPage + "/tag/" + Uri.EscapeDataString(info.Tag);
            string prefix = (expectedDownloadUrlPrefix ?? "").TrimEnd('/');
            info.DownloadUrl = prefix + "/" + Uri.EscapeDataString(info.Tag) + "/DesktopTurntable.exe";
            info.ChecksumUrl = prefix + "/" + Uri.EscapeDataString(info.Tag) + "/SHA256SUMS.txt";
            return info;
        }

        /// <summary>Turns GitHub HTTP failures into short Chinese explanations for the update page.</summary>
        public static string DescribeNetworkError(Exception ex)
        {
            if (ex == null) return "未知错误";
            WebException we = ex as WebException;
            if (we != null && we.Response != null)
            {
                HttpWebResponse response = we.Response as HttpWebResponse;
                if (response != null)
                {
                    if (response.StatusCode == HttpStatusCode.Forbidden) return "GitHub 返回 403（访问受限或触发限流）";
                    if (response.StatusCode == HttpStatusCode.NotFound) return "GitHub 返回 404（尚未发布正式版本或资源不存在）";
                    return "GitHub 返回 HTTP " + (int)response.StatusCode + "（" + response.StatusDescription + "）";
                }
            }
            return ex.Message;
        }

        private static void DisposeResponse(Exception ex)
        {
            WebException we = ex as WebException;
            if (we != null && we.Response != null)
            {
                try { we.Response.Close(); } catch { }
            }
        }

        /// <summary>
        /// Reads the newest release without the GitHub REST API: releases/latest (redirect) and releases.atom.
        /// Returns null when both channels work but the repository has not published any release yet.
        /// </summary>
        public static UpdateInfo CheckForUpdateFallback()
        {
            string tag = "";
            Exception tagError = null;
            try { tag = ResolveLatestReleaseTag(); }
            catch (Exception ex) { tagError = ex; AppLog.Debug("Resolve latest release tag failed: " + ex.Message); DisposeResponse(ex); }

            string atom = null;
            Exception atomError = null;
            try { atom = DownloadString(ReleasesAtomUrl); }
            catch (Exception ex) { atomError = ex; AppLog.Debug("Read releases.atom failed: " + ex.Message); DisposeResponse(ex); }

            if (!string.IsNullOrEmpty(atom))
            {
                UpdateInfo parsed = ParseAtomRelease(atom, tag, GitHubReleasesBase);
                if (parsed != null) return parsed;
            }
            if (!string.IsNullOrEmpty(tag)) return BuildReleaseFromTag(tag, GitHubReleasesBase);
            if (atomError != null && tagError != null)
                throw new InvalidOperationException(DescribeNetworkError(atomError), atomError);
            return null;
        }

        public static UpdateInfo CheckForUpdate()
        {
            UpdateInfo info = null;
            Exception apiError = null;
            try { info = ParseRelease(DownloadString(ReleaseApiUrl), GitHubReleasesBase); }
            catch (Exception ex)
            {
                apiError = ex;
                AppLog.Debug("GitHub API update check failed, trying fallback channels: " + ex.Message);
                DisposeResponse(ex);
            }
            if (info == null)
            {
                Exception fallbackError = null;
                try { info = CheckForUpdateFallback(); }
                catch (Exception ex)
                {
                    fallbackError = ex;
                    AppLog.Debug("GitHub fallback update check failed: " + ex.Message);
                    DisposeResponse(ex);
                }
                if (info == null && fallbackError != null)
                {
                    throw new InvalidOperationException(DescribeNetworkError(apiError) + "；备用通道也失败：" + DescribeNetworkError(fallbackError), fallbackError);
                }
            }
            if (info != null && info.IsNewer && !string.IsNullOrEmpty(info.ChecksumUrl))
            {
                try
                {
                    string sums = DownloadString(info.ChecksumUrl);
                    info.Sha256 = ParseChecksum(sums, "DesktopTurntable.exe");
                }
                catch (Exception ex) { AppLog.Debug("Read update checksum failed: " + ex.Message); }
            }
            return info;
        }

        public static string ComputeSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string DownloadUpdate(UpdateInfo info, out string stagedPath)
        {
            return DownloadUpdate(info, out stagedPath, null);
        }

        public static string DownloadUpdate(UpdateInfo info, out string stagedPath, Action<long, long> progress)
        {
            stagedPath = null;
            if (info == null || string.IsNullOrEmpty(info.DownloadUrl)) return "当前版本没有可下载的更新文件。";
            UpdateProgress.Begin(info.Version);
            try
            {
                Directory.CreateDirectory(UpdatesDirectory);
                string target = Path.Combine(UpdatesDirectory, "DesktopTurntable-" + info.Version + ".exe");
                string temp = target + ".download";
                if (File.Exists(temp)) File.Delete(temp);
                DownloadToFile(info.DownloadUrl, temp, delegate(long received, long total)
                {
                    UpdateProgress.ReportDownload(info.Version, received, total);
                    if (progress != null) progress(received, total);
                });
                UpdateProgress.SetPhase("正在校验更新文件（SHA-256）…", 0.88d);
                string actual = ComputeSha256(temp);
                if (!string.IsNullOrEmpty(info.Sha256) && !string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(temp); } catch { }
                    UpdateProgress.Fail("更新文件校验失败，已取消安装。");
                    return "更新文件校验失败（SHA-256 不一致），已取消安装。";
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
                stagedPath = target;
                UpdateProgress.Complete();
                return null;
            }
            catch (Exception ex)
            {
                AppLog.Error("Download update failed", ex);
                UpdateProgress.Fail("下载更新失败。");
                return "下载更新失败：" + ex.Message;
            }
        }
    }

    internal static class UpdateInstaller
    {
        public static string BuildApplyScript(string sourceExe, string targetExe, int waitingProcessId)
        {
            string ps = "$ErrorActionPreference='Stop'\r\n" +
                "$source='" + (sourceExe ?? "").Replace("'", "''") + "'\r\n" +
                "$target='" + (targetExe ?? "").Replace("'", "''") + "'\r\n" +
                "$oldPid=" + waitingProcessId.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                "$log=Join-Path $PSScriptRoot 'apply-update.log'\r\n" +
                "function Note($m) { try { Add-Content -LiteralPath $log -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $m) -Encoding UTF8 } catch { } }\r\n" +
                "Note ('helper started: pid=' + $oldPid + ' source=' + $source + ' target=' + $target)\r\n" +
                "for ($i=0; $i -lt 240; $i++) {\r\n" +
                "  if (-not (Get-Process -Id $oldPid -ErrorAction SilentlyContinue)) { break }\r\n" +
                "  Start-Sleep -Milliseconds 250\r\n" +
                "}\r\n" +
                "if (Get-Process -Id $oldPid -ErrorAction SilentlyContinue) { Note 'old process is still running; replacing anyway' }\r\n" +
                "$sourceHash=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash\r\n" +
                "$done=$false\r\n" +
                "for ($i=0; $i -lt 240; $i++) {\r\n" +
                "  try {\r\n" +
                "    Copy-Item -LiteralPath $source -Destination $target -Force -ErrorAction Stop\r\n" +
                "    $targetHash=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash\r\n" +
                "    if ($targetHash -ne $sourceHash) { throw 'copied file hash mismatch' }\r\n" +
                "    $done=$true; break\r\n" +
                "  } catch { Start-Sleep -Milliseconds 250 }\r\n" +
                "}\r\n" +
                "if ($done) {\r\n" +
                "  Note ('replaced ' + $target)\r\n" +
                "  $dir=Split-Path -Parent $target\r\n" +
                "  for ($i=0; $i -lt 6; $i++) {\r\n" +
                "    try { Start-Process -FilePath $target -WorkingDirectory $dir; Note 'restarted'; break } catch { Note ('restart failed: ' + $_.Exception.Message); Start-Sleep -Milliseconds 700 }\r\n" +
                "  }\r\n" +
                "} else { Note 'failed: could not replace the executable' }\r\n";
            return ps;
        }

        /// <summary>Writes a small hidden PowerShell helper that waits for this process to exit, swaps the exe and restarts it.</summary>
        public static string WriteApplyScript(string sourceExe, string targetExe, int waitingProcessId)
        {
            return WriteApplyScript(sourceExe, targetExe, waitingProcessId, UpdateService.UpdatesDirectory);
        }

        internal static string WriteApplyScript(string sourceExe, string targetExe, int waitingProcessId, string directory)
        {
            Directory.CreateDirectory(directory);
            string script = Path.Combine(directory, "apply-update.ps1");
            // Windows PowerShell 5.1 reads BOM-less scripts as the system ANSI code page.
            // Without the UTF-8 BOM, installation paths such as D:\...\桌面插件\dist are
            // corrupted when the helper reads the script, so every retry targets a path
            // that does not exist and the update can never be installed.
            File.WriteAllText(script, BuildApplyScript(sourceExe, targetExe, waitingProcessId), new UTF8Encoding(true));
            return script;
        }

        public static bool LaunchAndExit(string stagedExe, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(stagedExe) || !File.Exists(stagedExe)) { error = "更新文件不存在。"; return false; }
                string target = Application.ExecutablePath;
                string script = WriteApplyScript(stagedExe, target, Process.GetCurrentProcess().Id);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell\\v1.0\\powershell.exe");
                if (!File.Exists(psi.FileName)) psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"" + script + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.WorkingDirectory = Path.GetDirectoryName(script);
                Process.Start(psi);
                AppLog.Debug("Update staged, restarting via helper: " + stagedExe);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Launch update helper failed", ex);
                error = "启动更新助手失败：" + ex.Message;
                return false;
            }
        }
    }

    internal static class MarketService
    {
        public static string ContentsBaseUrl
        {
            get { return UpdateService.GitHubContentsUrl("marketplace/"); }
        }

        public static string CatalogContentsUrl
        {
            get { return UpdateService.GitHubContentsUrl("marketplace/catalog.json"); }
        }

        /// <summary>
        /// Fetches the live catalogue from the GitHub API. Keep the old CDN path only
        /// as a last-resort availability fallback: jsDelivr may serve an older @main
        /// snapshot for many hours, which is exactly what hid newly released items.
        /// </summary>
        public static List<MarketItem> Fetch()
        {
            Exception apiError = null;
            try
            {
                string freshJson = UpdateService.DownloadGitHubContentsString(CatalogContentsUrl);
                List<MarketItem> fresh = ParseCatalog(freshJson, ContentsBaseUrl);
                if (fresh.Count > 0) return fresh;
                apiError = new InvalidDataException("GitHub API 返回了空目录");
            }
            catch (Exception ex) { apiError = ex; }

            try
            {
                string legacyJson = UpdateService.DownloadString(UpdateService.CatalogUrl);
                string legacyBase = UpdateService.CatalogUrl.Substring(0, UpdateService.CatalogUrl.LastIndexOf('/') + 1);
                return ParseCatalog(legacyJson, legacyBase);
            }
            catch (Exception legacyError)
            {
                string message = apiError == null ? legacyError.Message : apiError.Message + "；备用线路：" + legacyError.Message;
                throw new WebException("商店目录拉取失败：" + message, legacyError);
            }
        }

        /// <summary>Minimal deterministic parser for marketplace/catalog.json (no external JSON dependency).</summary>
        public static List<MarketItem> ParseCatalog(string json, string baseUrl)
        {
            List<MarketItem> list = new List<MarketItem>();
            if (string.IsNullOrEmpty(json)) return list;
            foreach (Match m in Regex.Matches(json, @"\{[^{}]*""id""[^{}]*\}"))
            {
                string block = m.Value;
                MarketItem item = new MarketItem();
                item.Id = UpdateService.JsonString(block, "id");
                item.Kind = UpdateService.JsonString(block, "kind");
                item.Name = UpdateService.JsonString(block, "name");
                item.Version = UpdateService.JsonString(block, "version");
                item.Description = UpdateService.JsonString(block, "description");
                item.FileName = UpdateService.JsonString(block, "file");
                item.Sha256 = UpdateService.JsonString(block, "sha256").ToLowerInvariant();
                item.Resident = string.Equals(UpdateService.JsonString(block, "residency"), "resident", StringComparison.OrdinalIgnoreCase);
                string rel = UpdateService.JsonString(block, "path");
                long size;
                string sz = UpdateService.JsonString(block, "size");
                if (string.IsNullOrEmpty(sz))
                {
                    // Catalog sizes are plain JSON numbers, not quoted strings.
                    Match number = Regex.Match(block, @"""size""\s*:\s*(\d+)");
                    if (number.Success) sz = number.Groups[1].Value;
                }
                long.TryParse(sz, NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
                item.Size = size;
                if (string.IsNullOrEmpty(item.Id) || string.IsNullOrEmpty(item.FileName) || string.IsNullOrEmpty(item.Kind)) continue;
                if (item.FileName.IndexOfAny(new char[] { '/', '\\', ':' }) >= 0 || item.FileName.Contains("..") || !item.FileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                if (item.Id.IndexOfAny(new char[] { '/', '\\' }) >= 0) continue;
                if (!string.Equals(item.Kind, "effect", StringComparison.OrdinalIgnoreCase) && !string.Equals(item.Kind, "expansion", StringComparison.OrdinalIgnoreCase)) continue;
                if (rel.IndexOf("..", StringComparison.Ordinal) >= 0) continue;
                if (string.IsNullOrEmpty(item.Name)) item.Name = item.Id;
                if (string.IsNullOrEmpty(item.Version)) item.Version = "1.0.0";
                if (string.IsNullOrEmpty(item.Sha256)) continue;
                item.Url = string.IsNullOrEmpty(rel) ? baseUrl + item.FileName : (baseUrl + rel.TrimStart('/'));
                list.Add(item);
            }
            return list;
        }

        public static bool IsInstalled(MarketItem item, out bool updateAvailable)
        {
            updateAvailable = false;
            try
            {
                if (!File.Exists(item.InstallPath)) return false;
                updateAvailable = !string.Equals(UpdateService.ComputeSha256(item.InstallPath), item.Sha256, StringComparison.OrdinalIgnoreCase);
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Lists the non-built-in plugins currently discovered on this machine. Used to detect
        /// duplicate names/identifiers before downloading anything from the store.
        /// </summary>
        public static List<InstalledPluginRef> InstalledPlugins()
        {
            List<InstalledPluginRef> list = new List<InstalledPluginRef>();
            try
            {
                List<WheelExpansionEntry> expansions = WheelExpansionRegistry.All();
                for (int i = 0; i < expansions.Count; i++)
                {
                    WheelExpansionEntry e = expansions[i];
                    if (e == null || e.BuiltIn) continue;
                    InstalledPluginRef r = new InstalledPluginRef();
                    r.Id = e.Id ?? "";
                    r.DisplayName = string.IsNullOrEmpty(e.DisplayName) ? r.Id : e.DisplayName;
                    r.Source = e.Source ?? "";
                    list.Add(r);
                }
            }
            catch (Exception ex) { AppLog.Debug("Read expansion registry for marketplace failed: " + ex.Message); }
            try
            {
                List<BackdropEffectEntry> effects = BackdropEffectRegistry.All();
                for (int i = 0; i < effects.Count; i++)
                {
                    BackdropEffectEntry e = effects[i];
                    if (e == null || e.BuiltIn) continue;
                    InstalledPluginRef r = new InstalledPluginRef();
                    r.Id = e.Id ?? "";
                    r.DisplayName = string.IsNullOrEmpty(e.DisplayName) ? r.Id : e.DisplayName;
                    r.Source = e.Source ?? "";
                    list.Add(r);
                }
            }
            catch (Exception ex) { AppLog.Debug("Read effect registry for marketplace failed: " + ex.Message); }
            return list;
        }

        private static string NormalizeName(string name)
        {
            return (name ?? "").Trim();
        }

        /// <summary>True when source is the item's own installed file (or a side-by-side copy created when the DLL was locked).</summary>
        private static bool IsSameStoreFile(string source, MarketItem item)
        {
            if (string.IsNullOrEmpty(source)) return false;
            try
            {
                string fullSource = Path.GetFullPath(source);
                string fullInstall = Path.GetFullPath(item.InstallPath);
                if (string.Equals(fullSource, fullInstall, StringComparison.OrdinalIgnoreCase)) return true;
                string dir = Path.GetDirectoryName(fullInstall);
                if (!string.Equals(Path.GetDirectoryName(fullSource), dir, StringComparison.OrdinalIgnoreCase)) return false;
                string stem = Path.GetFileNameWithoutExtension(item.FileName);
                string sourceStem = Path.GetFileNameWithoutExtension(fullSource);
                return sourceStem.StartsWith(stem + "-", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>
        /// Evaluates marketplace items against the installed plugins and against each other.
        /// An item is a NameConflict (and must never be downloaded) when another plugin with the same
        /// display name or identifier is already installed from a different file, or when an earlier
        /// catalog entry already uses the same name/identifier.
        /// </summary>
        public static List<MarketEvaluation> Evaluate(List<MarketItem> items, List<InstalledPluginRef> installed)
        {
            List<MarketEvaluation> result = new List<MarketEvaluation>();
            if (items == null) return result;
            if (installed == null) installed = new List<InstalledPluginRef>();
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                MarketItem item = items[i];
                MarketEvaluation ev = new MarketEvaluation();
                ev.Item = item;
                string name = NormalizeName(item.Name);
                string id = (item.Id ?? "").Trim();
                string nameKey = name.Length > 0 ? name : id;
                string idKey = id.Length > 0 ? id : name;

                if (seenNames.Contains(nameKey) || seenIds.Contains(idKey))
                {
                    ev.State = MarketItemState.NameConflict;
                    ev.Reason = "商店目录中存在重名插件，已跳过下载";
                    result.Add(ev);
                    continue;
                }
                seenNames.Add(nameKey);
                seenIds.Add(idKey);

                bool conflict = false;
                string otherSource = "";
                for (int k = 0; k < installed.Count; k++)
                {
                    InstalledPluginRef r = installed[k];
                    if (r == null) continue;
                    string rName = NormalizeName(r.DisplayName);
                    bool sameName = rName.Length > 0 && string.Equals(rName, nameKey, StringComparison.OrdinalIgnoreCase);
                    bool sameId = !string.IsNullOrEmpty(r.Id) && string.Equals(r.Id.Trim(), idKey, StringComparison.OrdinalIgnoreCase);
                    if (!sameName && !sameId) continue;
                    if (IsSameStoreFile(r.Source, item)) continue;
                    conflict = true;
                    otherSource = r.Source ?? "";
                    break;
                }
                if (conflict)
                {
                    ev.State = MarketItemState.NameConflict;
                    ev.ExistingSource = otherSource;
                    ev.Reason = "本机已有同名插件，已跳过下载";
                    result.Add(ev);
                    continue;
                }

                bool fileInstalled = false;
                bool differs = false;
                try
                {
                    if (File.Exists(item.InstallPath))
                    {
                        fileInstalled = true;
                        differs = !string.Equals(UpdateService.ComputeSha256(item.InstallPath), item.Sha256, StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch { }
                if (fileInstalled)
                {
                    ev.State = differs ? MarketItemState.UpdateAvailable : MarketItemState.Installed;
                    ev.ExistingSource = item.InstallPath;
                }
                else ev.State = MarketItemState.NotInstalled;
                result.Add(ev);
            }
            return result;
        }

        /// <summary>True when the item's name or identifier already exists locally from a different file.</summary>
        public static bool HasConflict(MarketItem item)
        {
            if (item == null) return false;
            List<MarketItem> single = new List<MarketItem>();
            single.Add(item);
            List<MarketEvaluation> list = Evaluate(single, InstalledPlugins());
            return list.Count > 0 && list[0].Conflict;
        }

        /// <summary>Downloads into the matching plugin directory after checking size and SHA-256. Never executes the DLL.</summary>
        public static string Install(MarketItem item)
        {
            string temp = item.InstallPath + ".download";
            try
            {
                if (HasConflict(item))
                    return "本机已有同名插件，已跳过下载";
                Directory.CreateDirectory(Path.GetDirectoryName(item.InstallPath));
                if (File.Exists(temp)) File.Delete(temp);
                if (UpdateService.IsGitHubContentsUrl(item.Url)) UpdateService.DownloadGitHubContentsToFile(item.Url, temp);
                else UpdateService.DownloadToFile(item.Url, temp);
                FileInfo fi = new FileInfo(temp);
                if (item.Size > 0 && fi.Length != item.Size) { try { File.Delete(temp); } catch { } return "大小校验失败"; }
                string actual = UpdateService.ComputeSha256(temp);
                if (!string.Equals(actual, item.Sha256, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(temp); } catch { } return "SHA-256 校验失败"; }
                try
                {
                    if (File.Exists(item.InstallPath)) File.Delete(item.InstallPath);
                    File.Move(temp, item.InstallPath);
                    return null;
                }
                catch (IOException)
                {
                    // A loaded plugin DLL can be locked by the CLR. Never overwrite a running image:
                    // store a side-by-side copy with a distinct file name; the registry will load it.
                    string alt = Path.Combine(Path.GetDirectoryName(item.InstallPath), Path.GetFileNameWithoutExtension(item.FileName) + "-" + item.Sha256.Substring(0, 8) + ".dll");
                    if (!File.Exists(alt)) File.Move(temp, alt); else File.Delete(temp);
                    return null;
                }
            }
            catch (Exception ex)
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return ex.Message;
            }
        }
    }
}
