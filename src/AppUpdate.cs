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
        public const string Current = "1.5.0";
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
        public bool IsEffect { get { return string.Equals(Kind, "effect", StringComparison.OrdinalIgnoreCase); } }
        public string InstallPath
        {
            get { return Path.Combine(IsEffect ? BackdropEffectRegistry.EffectsDirectory : WheelExpansionRegistry.ExpansionsDirectory, FileName); }
        }
    }

    internal static class UpdateService
    {
        public static string ReleaseApiUrl = "https://api.github.com/repos/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/releases/latest";
        public static string GitHubReleasesBase = "https://github.com/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/releases/download/";
        public static string CatalogUrl = "https://raw.githubusercontent.com/" + AppVersion.GitHubOwner + "/" + AppVersion.GitHubRepo + "/main/marketplace/catalog.json";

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

        public static string DownloadString(string url)
        {
            using (WebClient wc = new WebClient())
            {
                wc.Encoding = Encoding.UTF8;
                wc.Headers[HttpRequestHeader.UserAgent] = "DesktopTurntable/" + AppVersion.Current;
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json, application/json, */*";
                return wc.DownloadString(url);
            }
        }

        public static void DownloadToFile(string url, string path)
        {
            using (WebClient wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "DesktopTurntable/" + AppVersion.Current;
                wc.DownloadFile(url, path);
            }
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

        public static UpdateInfo CheckForUpdate()
        {
            UpdateInfo info = ParseRelease(DownloadString(ReleaseApiUrl), GitHubReleasesBase);
            if (info.IsNewer && !string.IsNullOrEmpty(info.ChecksumUrl))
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
            stagedPath = null;
            if (info == null || string.IsNullOrEmpty(info.DownloadUrl)) return "当前版本没有可下载的更新文件。";
            try
            {
                Directory.CreateDirectory(UpdatesDirectory);
                string target = Path.Combine(UpdatesDirectory, "DesktopTurntable-" + info.Version + ".exe");
                string temp = target + ".download";
                if (File.Exists(temp)) File.Delete(temp);
                DownloadToFile(info.DownloadUrl, temp);
                string actual = ComputeSha256(temp);
                if (!string.IsNullOrEmpty(info.Sha256) && !string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(temp); } catch { }
                    return "更新文件校验失败（SHA-256 不一致），已取消安装。";
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
                stagedPath = target;
                return null;
            }
            catch (Exception ex)
            {
                AppLog.Error("Download update failed", ex);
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
                "try { Wait-Process -Id $oldPid -Timeout 20 -ErrorAction SilentlyContinue } catch { }\r\n" +
                "$done=$false\r\n" +
                "for ($i=0; $i -lt 80; $i++) {\r\n" +
                "  try { Copy-Item -LiteralPath $source -Destination $target -Force -ErrorAction Stop; $done=$true; break } catch { Start-Sleep -Milliseconds 250 }\r\n" +
                "}\r\n" +
                "if ($done) { try { Start-Process -FilePath $target } catch { } }\r\n";
            return ps;
        }

        /// <summary>Writes a small hidden PowerShell helper that waits for this process to exit, swaps the exe and restarts it.</summary>
        public static string WriteApplyScript(string sourceExe, string targetExe, int waitingProcessId)
        {
            Directory.CreateDirectory(UpdateService.UpdatesDirectory);
            string script = Path.Combine(UpdateService.UpdatesDirectory, "apply-update.ps1");
            File.WriteAllText(script, BuildApplyScript(sourceExe, targetExe, waitingProcessId), new UTF8Encoding(false));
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
        public static List<MarketItem> Fetch()
        {
            string json = UpdateService.DownloadString(UpdateService.CatalogUrl);
            string baseUrl = UpdateService.CatalogUrl.Substring(0, UpdateService.CatalogUrl.LastIndexOf('/') + 1);
            return ParseCatalog(json, baseUrl);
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
                string rel = UpdateService.JsonString(block, "path");
                long size;
                string sz = UpdateService.JsonString(block, "size");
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

        /// <summary>Downloads into the matching plugin directory after checking size and SHA-256. Never executes the DLL.</summary>
        public static string Install(MarketItem item)
        {
            string temp = item.InstallPath + ".download";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(item.InstallPath));
                if (File.Exists(temp)) File.Delete(temp);
                UpdateService.DownloadToFile(item.Url, temp);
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
