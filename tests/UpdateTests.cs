using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>Offline tests for update fallback parsing and marketplace duplicate-name detection.</summary>
    internal static class UpdateTests
    {
        private static int _pass;
        private static int _fail;

        private static void Check(bool ok, string name)
        {
            if (ok) _pass++;
            else { _fail++; Console.WriteLine("FAIL: " + name); }
        }

        private const string AtomFeed =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n" +
            "<feed xmlns=\"http://www.w3.org/2005/Atom\">\r\n" +
            "  <entry>\r\n" +
            "    <id>tag:github.com,2008:Repository/123456/v1.6.0</id>\r\n" +
            "    <updated>2026-12-25T00:00:00Z</updated>\r\n" +
            "    <link rel=\"alternate\" type=\"text/html\" href=\"https://github.com/MoXiaobai1412/DesktopTurntable/releases/tag/v1.6.0\"/>\r\n" +
            "    <title>v1.6.0 &amp; fixes</title>\r\n" +
            "    <content type=\"html\">&lt;p&gt;Fixed 404 &amp;amp; 403 in update check.&lt;/p&gt;</content>\r\n" +
            "  </entry>\r\n" +
            "  <entry>\r\n" +
            "    <id>tag:github.com,2008:Repository/123456/v1.5.0</id>\r\n" +
            "    <updated>2026-12-20T00:00:00Z</updated>\r\n" +
            "    <link rel=\"alternate\" type=\"text/html\" href=\"https://github.com/MoXiaobai1412/DesktopTurntable/releases/tag/v1.5.0\"/>\r\n" +
            "    <title>v1.5.0</title>\r\n" +
            "    <content type=\"html\">&lt;p&gt;Older release&lt;/p&gt;</content>\r\n" +
            "  </entry>\r\n" +
            "</feed>\r\n";

        private static MarketItem Item(string id, string name, string file)
        {
            MarketItem item = new MarketItem();
            item.Id = id;
            item.Name = name;
            item.Kind = "effect";
            item.Version = "1.0.0";
            item.FileName = file;
            item.Sha256 = new string('a', 64);
            item.Size = 10;
            return item;
        }

        private static InstalledPluginRef Installed(string id, string name, string source)
        {
            InstalledPluginRef r = new InstalledPluginRef();
            r.Id = id;
            r.DisplayName = name;
            r.Source = source;
            return r;
        }

        private static int Main()
        {
            // ---------- version ----------
            Check(AppVersion.Current == "1.10.2", "current version is 1.10.2");
            Check(VersionMath.IsNewer("1.6.0", "1.5.0"), "1.6.0 is newer than 1.5.0");
            Check(!VersionMath.IsNewer("1.5.0", "1.5.0"), "equal versions are not newer");
            Check(VersionMath.IsNewer("v1.6", "1.5.9"), "v-prefixed minor bump is newer");
            Check(!VersionMath.IsNewer("1.5.0", "1.6.0"), "older is not newer");

            // ---------- releases.atom parsing ----------
            const string prefix = "https://github.com/MoXiaobai1412/DesktopTurntable/releases/download/";
            UpdateInfo info = UpdateService.ParseAtomRelease(AtomFeed, "v1.6.0", prefix);
            Check(info != null, "atom: matching tag parsed");
            if (info != null)
            {
                Check(info.Tag == "v1.6.0", "atom: tag kept");
                Check(info.Version == "1.6.0", "atom: version parsed from tag");
                Check(info.Title == "v1.6.0 & fixes", "atom: title html-decoded");
                Check(info.Notes.IndexOf("Fixed 404 & 403 in update check.", StringComparison.Ordinal) >= 0, "atom: notes html-decoded and tags stripped");
                Check(info.DownloadUrl == prefix + "v1.6.0/DesktopTurntable.exe", "atom: download url derived from tag");
                Check(info.ChecksumUrl == prefix + "v1.6.0/SHA256SUMS.txt", "atom: checksum url derived from tag");
                Check(info.PageUrl == "https://github.com/MoXiaobai1412/DesktopTurntable/releases/tag/v1.6.0", "atom: page url from entry link");
                Check(info.PublishedAt.Year == 2026, "atom: published date parsed");
            Check(!info.IsNewer, "atom: v1.6.0 is not newer than current 1.9.3");
            }

            UpdateInfo newest = UpdateService.ParseAtomRelease(AtomFeed, "", prefix);
            Check(newest != null && newest.Tag == "v1.6.0", "atom: newest entry used when no preferred tag");

            UpdateInfo older = UpdateService.ParseAtomRelease(AtomFeed, "v1.5.0", prefix);
            Check(older != null && older.Tag == "v1.5.0" && older.Version == "1.5.0", "atom: preferred older tag selects that entry");
            Check(older != null && !older.IsNewer, "atom: v1.5.0 is not newer than current");

            Check(UpdateService.ParseAtomRelease(AtomFeed, "v9.9.9", prefix) == null, "atom: missing preferred tag returns null");
            Check(UpdateService.ParseAtomRelease("", "v1.6.0", prefix) == null, "atom: empty feed returns null");
            Check(UpdateService.ParseAtomRelease("<feed></feed>", "", prefix) == null, "atom: feed without entries returns null");

            // ---------- tag-only fallback ----------
            UpdateInfo tagged = UpdateService.BuildReleaseFromTag("v2.0.0", prefix);
            Check(tagged.Version == "2.0.0" && tagged.Tag == "v2.0.0", "tag fallback: version from tag");
            Check(tagged.DownloadUrl == prefix + "v2.0.0/DesktopTurntable.exe", "tag fallback: download url");
            Check(tagged.ChecksumUrl == prefix + "v2.0.0/SHA256SUMS.txt", "tag fallback: checksum url");
            Check(tagged.IsNewer, "tag fallback: newer than current");
            bool threw = false;
            try { UpdateService.BuildReleaseFromTag("not-a-version", prefix); }
            catch (InvalidDataException) { threw = true; }
            Check(threw, "tag fallback: invalid tag throws");

            // ---------- network error description ----------
            Check(UpdateService.DescribeNetworkError(new WebException("timeout")).IndexOf("timeout", StringComparison.Ordinal) >= 0, "error description: falls back to exception message");

            // ---------- marketplace transport: live GitHub contents, not the stale @main CDN ----------
            string apiBase = MarketService.ContentsBaseUrl;
            Check(apiBase == "https://api.github.com/repos/MoXiaobai1412/DesktopTurntable/contents/marketplace/", "store: contents API base URL");
            string apiAsset = UpdateService.GitHubContentsUrl("marketplace/effects/GalaxyEffect.dll");
            Check(UpdateService.IsGitHubContentsUrl(apiAsset), "store: API asset URL is recognized");
            Check(!UpdateService.IsGitHubContentsUrl(UpdateService.CatalogUrl), "store: legacy raw URL is not an API URL");
            Check(!UpdateService.IsGitHubContentsUrl("https://api.github.com.example.test/repos/MoXiaobai1412/DesktopTurntable/contents/marketplace/catalog.json"), "store: lookalike host rejected");
            string apiRequest = UpdateService.GitHubContentsRequestUrl(MarketService.CatalogContentsUrl);
            Check(apiRequest.StartsWith(MarketService.CatalogContentsUrl + "?", StringComparison.Ordinal), "store: API request keeps contents endpoint");
            Check(apiRequest.IndexOf("ref=main", StringComparison.Ordinal) > 0, "store: API request pins branch name");
            Check(apiRequest.IndexOf("&t=", StringComparison.Ordinal) > 0, "store: API request includes cache buster");
            string alreadyPinned = UpdateService.GitHubContentsRequestUrl(apiAsset + "?ref=23f86ab");
            Check(alreadyPinned.StartsWith(apiAsset + "?ref=23f86ab&t=", StringComparison.Ordinal), "store: explicit ref kept, cache buster appended");

            const string ContentsCatalogJson =
                "{\"schema\":1,\"name\":\"store\",\"items\":[{\"id\":\"example-galaxy\",\"kind\":\"effect\",\"name\":\"银河\",\"version\":\"1.0.0\",\"description\":\"紫蓝旋臂\",\"file\":\"GalaxyEffect.dll\",\"path\":\"effects/GalaxyEffect.dll\",\"sha256\":\"" +
                "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" +
                "\",\"size\":15872}]}";
            List<MarketItem> apiItems = MarketService.ParseCatalog(ContentsCatalogJson, apiBase);
            Check(apiItems.Count == 1 && apiItems[0].Id == "example-galaxy" && apiItems[0].Name == "银河", "store: live catalog fields parsed");
            Check(apiItems.Count == 1 && apiItems[0].Url == apiAsset, "store: catalogue items use the API asset URL");
            Check(apiItems.Count == 1 && apiItems[0].Size == 15872 && apiItems[0].Sha256 == "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "store: live catalog size and hash parsed");

            // ---------- marketplace duplicate detection ----------
            string effectsDir = BackdropEffectRegistry.EffectsDirectory;
            MarketItem a = Item("example-a", "同名插件", "UnitTestDummyA.dll");
            MarketItem b = Item("example-b", "同名插件", "UnitTestDummyB.dll");
            MarketItem c = Item("example-a", "另一个名字", "UnitTestDummyC.dll");

            List<MarketEvaluation> fresh = MarketService.Evaluate(new List<MarketItem> { a }, new List<InstalledPluginRef>());
            Check(fresh.Count == 1 && fresh[0].State == MarketItemState.NotInstalled && fresh[0].CanSelect, "store: absent item is not installed and selectable");

            List<InstalledPluginRef> installedByName = new List<InstalledPluginRef>();
            installedByName.Add(Installed("other-id", "同名插件", Path.Combine(effectsDir, "SomeOtherFile.dll")));
            List<MarketEvaluation> byName = MarketService.Evaluate(new List<MarketItem> { a }, installedByName);
            Check(byName[0].State == MarketItemState.NameConflict && !byName[0].CanSelect, "store: same display name from another file is a conflict");
            Check(byName[0].Reason.IndexOf("同名", StringComparison.Ordinal) >= 0, "store: conflict reason mentions duplicate name");

            List<InstalledPluginRef> installedBySource = new List<InstalledPluginRef>();
            installedBySource.Add(Installed("other-id", "同名插件", a.InstallPath));
            List<MarketEvaluation> sameFile = MarketService.Evaluate(new List<MarketItem> { a }, installedBySource);
            Check(sameFile[0].State != MarketItemState.NameConflict, "store: the same file is not a conflict");

            List<InstalledPluginRef> installedById = new List<InstalledPluginRef>();
            installedById.Add(Installed("example-a", "完全不同的名字", Path.Combine(effectsDir, "AnotherFile.dll")));
            List<MarketEvaluation> byId = MarketService.Evaluate(new List<MarketItem> { a }, installedById);
            Check(byId[0].State == MarketItemState.NameConflict, "store: same identifier from another file is a conflict");

            List<MarketEvaluation> catalogDup = MarketService.Evaluate(new List<MarketItem> { a, b }, new List<InstalledPluginRef>());
            Check(catalogDup[0].State == MarketItemState.NotInstalled, "store: first catalog entry stays selectable");
            Check(catalogDup[1].State == MarketItemState.NameConflict, "store: second catalog entry with the same name is skipped");
            Check(catalogDup[1].Reason.IndexOf("重名", StringComparison.Ordinal) >= 0, "store: catalog duplicate reason mentions duplicate name");

            List<MarketEvaluation> catalogDupId = MarketService.Evaluate(new List<MarketItem> { a, c }, new List<InstalledPluginRef>());
            Check(catalogDupId[1].State == MarketItemState.NameConflict, "store: second catalog entry with the same id is skipped");

            // Case-insensitive matching for display names.
            List<InstalledPluginRef> caseInsensitive = new List<InstalledPluginRef>();
            caseInsensitive.Add(Installed("x", "同名插件".ToUpperInvariant(), Path.Combine(effectsDir, "X.dll")));
            List<MarketEvaluation> ci = MarketService.Evaluate(new List<MarketItem> { a }, caseInsensitive);
            Check(ci[0].State == MarketItemState.NameConflict, "store: display-name comparison ignores case");

            // Mixed list: only the duplicate one is blocked.
            List<MarketEvaluation> mixed = MarketService.Evaluate(new List<MarketItem> { a, b, Item("example-z", "独有插件", "UnitTestDummyZ.dll") }, new List<InstalledPluginRef>());
            Check(mixed[0].State == MarketItemState.NotInstalled && mixed[1].Conflict && mixed[2].State == MarketItemState.NotInstalled, "store: duplicates do not block unrelated items");

            // Real registry snapshot: every catalog item is evaluated without exceptions.
            List<InstalledPluginRef> realInstalled = MarketService.InstalledPlugins();
            Check(realInstalled != null, "store: installed plugins can be listed");

            // ---------- update progress state ----------
            int progressEvents = 0;
            Action progressHandler = delegate { progressEvents++; };
            UpdateProgress.Changed += progressHandler;
            try
            {
                UpdateProgress.Begin("1.9.5");
                UpdateProgressSnapshot p = UpdateProgress.Snapshot();
                Check(p.Active && p.Version == "1.9.5" && p.Fraction == 0d && progressEvents > 0, "progress: begin activates at 0% and notifies");
                UpdateProgress.ReportDownload("1.9.5", 50, 100);
                p = UpdateProgress.Snapshot();
                Check(p.Active && p.BytesReceived == 50 && p.BytesTotal == 100 && Math.Abs(p.Fraction - 0.425d) < 1e-9d, "progress: download maps bytes into the first 85%");
                UpdateProgress.Begin("1.9.5");
                UpdateProgress.ReportDownload("1.9.5", 1234, 0);
                p = UpdateProgress.Snapshot();
                Check(p.Active && p.BytesReceived == 1234 && p.BytesTotal == 0 && p.Fraction == 0d, "progress: unknown total keeps byte count without a fake percentage");
                UpdateProgress.SetPhase("正在校验更新文件（SHA-256）…", 0.88d);
                p = UpdateProgress.Snapshot();
                Check(p.Active && p.Phase.IndexOf("SHA-256", StringComparison.Ordinal) >= 0 && Math.Abs(p.Fraction - 0.88d) < 1e-9d, "progress: verification phase is reported");
                UpdateProgress.BeginInstall("1.9.5");
                p = UpdateProgress.Snapshot();
                Check(p.Active && p.Phase.IndexOf("安装", StringComparison.Ordinal) >= 0 && Math.Abs(p.Fraction - 0.96d) < 1e-9d, "progress: install hand-off is reported");
                UpdateProgress.Complete();
                Check(!UpdateProgress.Snapshot().Active, "progress: complete clears the active state");
                UpdateProgress.Begin("1.9.5");
                UpdateProgress.Fail("下载更新失败。");
                p = UpdateProgress.Snapshot();
                Check(!p.Active && p.Error == "下载更新失败。", "progress: failure clears the active state and keeps the message");
                Check(UpdateProgress.FormatBytes(512) == "512 B" && UpdateProgress.FormatBytes(1536) == "1.5 KB" &&
                    UpdateProgress.FormatBytes(5L * 1024 * 1024) == "5.0 MB", "progress: byte formatting switches units");
            }
            finally { UpdateProgress.Changed -= progressHandler; }

            // ---------- update helper script ----------
            string script = UpdateInstaller.BuildApplyScript(@"C:\stage\it's.exe", @"D:\app\DesktopTurntable.exe", 4321);
            Check(script.IndexOf("$oldPid=4321", StringComparison.Ordinal) >= 0, "helper: waiting pid embedded");
            Check(script.IndexOf("C:\\stage\\it''s.exe", StringComparison.Ordinal) >= 0, "helper: single quotes in staged path escaped");
            Check(script.IndexOf("D:\\app\\DesktopTurntable.exe", StringComparison.Ordinal) >= 0, "helper: target path embedded");
            Check(script.IndexOf("Get-Process -Id $oldPid", StringComparison.Ordinal) >= 0, "helper: waits for old process by polling");
            Check(script.IndexOf("Start-Sleep -Milliseconds 250", StringComparison.Ordinal) >= 0, "helper: retry loop present");
            Check(script.IndexOf("Start-Process -FilePath $target -WorkingDirectory $dir", StringComparison.Ordinal) >= 0, "helper: restarts with working directory");
            Check(script.IndexOf("apply-update.log", StringComparison.Ordinal) >= 0, "helper: writes diagnostics log");
            Check(script.IndexOf("Wait-Process", StringComparison.Ordinal) < 0, "helper: no fixed short Wait-Process timeout");
            Check(script.IndexOf("Get-FileHash -LiteralPath $source -Algorithm SHA256", StringComparison.Ordinal) >= 0 &&
                script.IndexOf("Get-FileHash -LiteralPath $target -Algorithm SHA256", StringComparison.Ordinal) >= 0 &&
                script.IndexOf("hash mismatch", StringComparison.Ordinal) >= 0, "helper: verifies the copied executable hash before restart");

            // Windows PowerShell 5.1 decodes BOM-less scripts with the ANSI code page.
            // The shipped helper must carry a UTF-8 BOM so Chinese install paths survive.
            string helperDir = Path.Combine(Path.GetTempPath(), "DesktopTurntable-更新助手-" + Guid.NewGuid().ToString("N"));
            try
            {
                string helper = UpdateInstaller.WriteApplyScript(@"C:\stage\DesktopTurntable-1.9.3.exe",
                    @"D:\work\AI\桌面插件\dist\DesktopTurntable.exe", 4321, helperDir);
                byte[] bytes = File.ReadAllBytes(helper);
                Check(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                    "helper: apply script starts with a UTF-8 BOM");
                string decoded = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                Check(decoded.IndexOf(@"D:\work\AI\桌面插件\dist\DesktopTurntable.exe", StringComparison.Ordinal) >= 0,
                    "helper: Chinese target path survives UTF-8 decoding");
            }
            finally
            {
                try { if (Directory.Exists(helperDir)) Directory.Delete(helperDir, true); } catch { }
            }

            Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
            return _fail == 0 ? 0 : 1;
        }
    }
}
