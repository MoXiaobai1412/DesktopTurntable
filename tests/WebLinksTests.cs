using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using DesktopTurntable;

internal static class WebLinksTests
{
    private static int _pass;
    private static int _fail;

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        string tempRoot = Path.Combine(Path.GetTempPath(), "DesktopTurntableWebLinksTests_" + Guid.NewGuid().ToString("N"));
        string oldOverride = SpacePins.OverrideFile;
        List<OpenWindowInfo> oldWindows = WheelSpaceBuilder.TestWindows;
        try
        {
            Directory.CreateDirectory(tempRoot);
            SpacePins.OverrideFile = Path.Combine(tempRoot, "space.txt");
            WheelSpaceBuilder.TestWindows = new List<OpenWindowInfo>();

            // --- URL normalization ---
            string url;
            Check(SpacePins.TryNormalizeWebUrl("example.com", out url) && url == "https://example.com", "bare domain gets https:// (" + url + ")");
            Check(SpacePins.TryNormalizeWebUrl("  www.example.com/docs?a=1#part  ", out url) && url == "https://www.example.com/docs?a=1#part", "relative path, query and fragment are kept (" + url + ")");
            Check(SpacePins.TryNormalizeWebUrl("HTTP://Example.COM:80/", out url) && url == "http://example.com", "http is kept and canonical host is lowercase (" + url + ")");
            Check(SpacePins.TryNormalizeWebUrl("\"https://example.com/a/b/\"", out url) && url == "https://example.com/a/b/", "quoted URL is accepted (" + url + ")");
            Check(SpacePins.TryNormalizeWebUrl("localhost:8080/demo", out url) && url == "https://localhost:8080/demo", "host:port without scheme gets https:// (" + url + ")");
            Check(!SpacePins.TryNormalizeWebUrl("javascript:alert(1)", out url), "javascript pseudo URL is rejected");
            Check(!SpacePins.TryNormalizeWebUrl("mailto:user@example.com", out url), "mailto URL is rejected");
            Check(!SpacePins.TryNormalizeWebUrl("ftp://example.com/file", out url), "non-http scheme is rejected");
            Check(!SpacePins.TryNormalizeWebUrl("file:///C:/Windows/win.ini", out url), "file URL is rejected");
            Check(!SpacePins.TryNormalizeWebUrl("C:\\Windows\\win.ini", out url), "Windows path is not a URL");
            Check(!SpacePins.TryNormalizeWebUrl("https://", out url), "missing host is rejected");
            Check(!SpacePins.TryNormalizeWebUrl("", out url), "empty string is rejected");
            Check(SpacePins.IsWebUrl("https://example.com/path") && !SpacePins.IsWebUrl("example.com"), "IsWebUrl requires a stored absolute URL");

            // --- display names ---
            Check(SpacePins.DisplayNameOf("https://www.example.com/article") == "example.com", "pin label strips www and path");
            Check(SpacePins.DisplayNameOf("http://example.com:8080/") == "example.com:8080", "non-default port stays in pin label");
            Check(SpacePins.DisplayNameOf("http://example.com:80/") == "example.com", "default port is omitted from pin label");

            // --- persistence and validation ---
            string message;
            Check(SpacePins.TryAdd("example.com", out message), "URL can be added to space (" + message + ")");
            Check(File.Exists(SpacePins.DataFile), "space.txt is created for a URL pin");
            Check(SpacePins.Load().Count == 1 && SpacePins.Load()[0] == "https://example.com", "URL is stored in canonical form");
            Check(!SpacePins.TryAdd("https://EXAMPLE.com/", out message), "equivalent URL is rejected as duplicate");
            Check(SpacePins.TryAdd("https://www.example.com:8443/path?q=1", out message), "second URL is added");
            string folder = Path.Combine(tempRoot, "资料");
            Directory.CreateDirectory(folder);
            Check(SpacePins.TryAdd(folder, out message) && SpacePins.Load().Count == 3, "local folder can still be pinned next to URLs");
            Check(!SpacePins.TryAdd("not a url", out message), "plain text without a host is rejected");
            for (int i = 0; i < 3; i++)
                Check(SpacePins.TryAdd("https://site" + i + ".example.org", out message), "fills pin slot " + (i + 4));
            Check(SpacePins.Load().Count == SpacePins.MaxPins, "space holds exactly six pins");
            Check(!SpacePins.TryAdd("https://overflow.example.org", out message), "seventh pin is rejected");
            List<string> reordered = SpacePins.Load();
            reordered.Reverse();
            Check(SpacePins.Save(reordered) && SpacePins.Load()[0] == "https://site2.example.org", "URL order is preserved after save");
            Check(SpacePins.Normalize(new List<string> { "https://www.example.com", "https://www.example.com/" }).Count == 1, "equivalent pins are deduplicated");

            // --- generated globe icon ---
            Bitmap icon = SpacePins.CreateUrlIcon(64, "https://example.com");
            Check(icon != null && icon.Width == 64 && icon.Height == 64, "URL icon has the requested size");
            if (icon != null)
            {
                Check(icon.GetPixel(1, 1).A == 0, "rounded URL icon has transparent corners");
                Check(icon.GetPixel(32, 32).A > 240, "URL icon centre is opaque");
                Check(icon.GetPixel(32, 18).G > 120 || icon.GetPixel(32, 46).G > 120, "URL icon draws the globe motif");
                icon.Dispose();
            }
            Bitmap tiny = SpacePins.CreateUrlIcon(2, "bad url");
            Check(tiny != null && tiny.Width == 8 && tiny.Height == 8, "tiny URL icon is clamped to 8px even for bad input");
            if (tiny != null) tiny.Dispose();

            // --- browser selection and fallback ---
            string fakeBrowser = Path.Combine(tempRoot, "MyBrowser.exe");
            File.WriteAllBytes(fakeBrowser, new byte[0]);
            string fakeText = Path.Combine(tempRoot, "not-a-browser.txt");
            File.WriteAllText(fakeText, "x");
            Check(WebLinkLauncher.IsUsableBrowser(fakeBrowser), "existing .exe is a usable browser");
            Check(!WebLinkLauncher.IsUsableBrowser(fakeText), "non-exe file is not treated as a browser");
            Check(!WebLinkLauncher.IsUsableBrowser(Path.Combine(tempRoot, "missing.exe")), "missing exe is not a usable browser");
            ProcessStartInfo psi = WebLinkLauncher.CreateStartInfo("example.com/a b", fakeBrowser);
            Check(psi.FileName == fakeBrowser, "custom browser becomes FileName");
            Check(psi.Arguments == "\"https://example.com/a%20b\"", "URL is passed as one quoted argument (" + psi.Arguments + ")");
            Check(psi.UseShellExecute, "custom browser uses shell execute");
            psi = WebLinkLauncher.CreateStartInfo("https://example.com/x", "");
            Check(psi.FileName == "https://example.com/x" && psi.Arguments == "" && psi.UseShellExecute, "empty preference opens the URL through the system default browser");
            psi = WebLinkLauncher.CreateStartInfo("https://example.com/x", Path.Combine(tempRoot, "missing.exe"));
            Check(psi.FileName == "https://example.com/x", "missing configured browser falls back to system default");
            psi = WebLinkLauncher.CreateStartInfo("https://example.com/x", fakeText);
            Check(psi.FileName == "https://example.com/x", "invalid configured browser falls back to system default");
            bool threw = false;
            try { WebLinkLauncher.CreateStartInfo("javascript:alert(1)", ""); }
            catch (ArgumentException) { threw = true; }
            Check(threw, "launcher refuses a non-http URL");

            // --- wheel-space builder classifies URLs as first-ring pins ---
            File.WriteAllText(SpacePins.DataFile, "https://example.com/\nwww.example.org/news\n", new UTF8Encoding(false));
            WheelGeometry geometry = new WheelGeometry(2560, 1600, 1.5f, 1280f, 800f);
            int pinCount, windowCount;
            using (LoadedPage page = WheelSpaceBuilder.Build(geometry, out pinCount, out windowCount))
            {
                Check(pinCount == 2 && windowCount == 0, "builder reports two URL pins and no fake windows (pins=" + pinCount + ", windows=" + windowCount + ")");
                Check(page.Items.Count == 2, "page contains the two URL wheel items (count=" + page.Items.Count + ")");
                if (page.Items.Count == 2)
                {
                    Check(page.Items[0].SpaceKind == WheelItem.KindSpaceUrl, "URL pin has KindSpaceUrl");
                    Check(!page.Items[0].Entry.IsDirectory, "URL pin is not treated as a folder");
                    Check(page.Items[0].FullPath == "https://example.com", "URL pin keeps its canonical full address");
                    Check(page.Items[0].Name == "example.com", "URL pin label is the host");
                    Check(page.Items[0].Icon != null && page.Items[0].Icon.Width > 0, "URL pin has a rendered globe icon");
                    Check(page.Items[1].Name == "example.org" && page.Items[1].SpaceKind == WheelItem.KindSpaceUrl, "second URL pin is classified too");
                }
            }
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("  FAIL exception: " + ex);
        }
        finally
        {
            SpacePins.OverrideFile = oldOverride;
            WheelSpaceBuilder.TestWindows = oldWindows;
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
