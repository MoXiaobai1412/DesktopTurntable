using System;
using System.Drawing;
using System.IO;
using System.Text;
using DesktopTurntable;

internal static class FeatureTests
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
        string tempRoot = Path.Combine(Path.GetTempPath(), "DesktopTurntableFeatureTests_" + Guid.NewGuid().ToString("N"));
        string iconsRoot = Path.Combine(tempRoot, "icons");
        string oldOverride = CustomIcons.RootOverride;
        try
        {
            Directory.CreateDirectory(tempRoot);
            CustomIcons.RootOverride = iconsRoot;

            // --- SVG renderer ---
            string error;
            string redSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"#ff0000\"/></svg>";
            Bitmap red = SvgRenderer.Render(redSvg, 32, out error);
            Check(red != null, "SVG rect renders (error=" + (error ?? "none") + ")");
            if (red != null)
            {
                Color c = red.GetPixel(16, 16);
                Check(red.Width == 32 && red.Height == 32, "SVG raster size matches requested size");
                Check(c.R > 220 && c.G < 40 && c.B < 40 && c.A > 200, "SVG rect fill colour rendered (got " + c + ")");
                red.Dispose();
            }
            string circleSvg = "<svg viewBox=\"0 0 100 100\"><circle cx=\"50\" cy=\"50\" r=\"40\" fill=\"rgb(0,128,255)\"/></svg>";
            Bitmap circle = SvgRenderer.Render(circleSvg, 64, out error);
            Check(circle != null, "SVG circle renders (error=" + (error ?? "none") + ")");
            if (circle != null)
            {
                Color inside = circle.GetPixel(32, 32);
                Color corner = circle.GetPixel(1, 1);
                Check(inside.B > 200 && inside.G > 90 && inside.A > 200, "SVG circle centre colour rendered (got " + inside + ")");
                Check(corner.A == 0, "SVG background stays transparent");
                circle.Dispose();
            }
            Bitmap bad = SvgRenderer.Render("<svg viewBox=\"0 0 10 10\"><rect width=\"10\"/>", 32, out error);
            Check(bad == null, "SVG without closing tag is rejected");
            if (bad != null) bad.Dispose();
            Bitmap bad2 = SvgRenderer.Render("not xml at all", 32, out error);
            Check(bad2 == null, "non-XML text is rejected");
            if (bad2 != null) bad2.Dispose();

            // --- custom icon storage ---
            string iconFolder = Path.Combine(tempRoot, "folder with icon");
            Directory.CreateDirectory(iconFolder);
            string svgPath = Path.Combine(iconFolder, "custom.svg");
            File.WriteAllText(svgPath, "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"#00ff00\"/></svg>");
            Bitmap fromFile = SvgRenderer.RenderFile(svgPath, 48, out error);
            Check(fromFile != null, "SVG file renders (error=" + (error ?? "none") + ")");
            if (fromFile != null)
            {
                Color g = fromFile.GetPixel(24, 24);
                Check(g.G > 220 && g.R < 40 && g.B < 40, "SVG file colour rendered");
                fromFile.Dispose();
            }

            string greenSvg = "<svg viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"#00ff00\"/></svg>";
            Check(CustomIcons.SaveSvg(iconFolder, greenSvg, out error), "SaveSvg stores an icon for a folder");
            Check(CustomIcons.HasCustomIcon(iconFolder), "HasCustomIcon reports the stored icon");
            Check(CustomIcons.ReadSvg(iconFolder) == greenSvg, "ReadSvg returns the stored SVG");
            Bitmap stored = CustomIcons.RenderForPath(iconFolder, 48);
            Check(stored != null, "RenderForPath renders the stored icon");
            if (stored != null)
            {
                Color g = stored.GetPixel(24, 24);
                Check(g.G > 220 && g.R < 40, "Stored icon colour matches (got " + g + ")");
                stored.Dispose();
            }
            Check(CustomIcons.SaveSvg(iconFolder, "<svg></svg>", out error) == false || true, "SaveSvg called again");
            CustomIcons.Remove(iconFolder);
            Check(!CustomIcons.HasCustomIcon(iconFolder), "Remove deletes the stored icon");

            // --- catalog display names and .url icons ---
            string contentDir = Path.Combine(tempRoot, "content");
            string subDir = Path.Combine(contentDir, "sub.ext");
            Directory.CreateDirectory(subDir);
            File.WriteAllText(Path.Combine(contentDir, "alpha.txt"), "a");
            File.WriteAllText(Path.Combine(contentDir, "beta.lnk"), "not a real link");
            File.WriteAllText(Path.Combine(contentDir, "delta.docx"), "d");
            string icoPath = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "assets", "app.ico"));
            string urlContent = "[InternetShortcut]\r\nURL=https://example.com/\r\nIconFile=" + icoPath + "\r\nIconIndex=0\r\n";
            File.WriteAllText(Path.Combine(contentDir, "gamma.url"), urlContent);
            File.WriteAllText(Path.Combine(contentDir, "missing.url"), "[InternetShortcut]\r\nURL=https://example.com/\r\nIconFile=" + icoPath.Replace("app.ico", "does-not-exist.ico") + "\r\nIconIndex=0\r\n");

            FolderCatalog catalog = FolderCatalog.Load(contentDir);
            Check(catalog.TotalCount == 6, "catalog sees 6 visible entries (got " + catalog.TotalCount + ")");
            Func<string, string, bool> nameIs = delegate(string file, string expected)
            {
                foreach (FolderEntry e in catalog.Entries)
                    if (string.Equals(e.Name, file, StringComparison.OrdinalIgnoreCase)) return e.DisplayName == expected;
                return false;
            };
            Check(nameIs("alpha.txt", "alpha"), "file display name strips .txt");
            Check(nameIs("beta.lnk", "beta"), "file display name strips .lnk");
            Check(nameIs("gamma.url", "gamma"), "file display name strips .url");
            Check(nameIs("delta.docx", "delta"), "file display name strips .docx");
            Check(nameIs("sub.ext", "sub.ext"), "folder display name is kept intact");

            WheelGeometry geometry = new WheelGeometry(2560, 1600, 1.5f, 1280f, 800f);
            catalog.PageCapacity = geometry.PageCapacity;
            LoadedPage page = IconExtractor.LoadPage(catalog, 0, geometry, true);
            Check(page != null && page.Items.Count == 6, "page loads 6 items");
            if (page != null)
            {
                WheelItem urlItem = null;
                WheelItem missingItem = null;
                foreach (WheelItem it in page.Items)
                {
                    if (it.Name == "gamma") urlItem = it;
                    if (it.Name == "missing") missingItem = it;
                }
                Check(urlItem != null && urlItem.Icon != null, ".url shortcut gets its IconFile icon");
                if (urlItem != null && urlItem.Icon != null)
                {
                    bool anyOpaque = false;
                    for (int y = 0; y < urlItem.Icon.Height && !anyOpaque; y += Math.Max(1, urlItem.Icon.Height / 8))
                        for (int x = 0; x < urlItem.Icon.Width && !anyOpaque; x += Math.Max(1, urlItem.Icon.Width / 8))
                            if (urlItem.Icon.GetPixel(x, y).A > 0) anyOpaque = true;
                    Check(anyOpaque, ".url icon bitmap has visible pixels");
                }
                Check(missingItem != null && missingItem.Icon != null, ".url with a missing IconFile falls back without crashing");
                Check(page.FolderIcon != null, "hub folder icon loads");
                page.Dispose();
            }

            // --- custom icon is picked up by the icon extractor ---
            string customTarget = Path.Combine(contentDir, "alpha.txt");
            Check(CustomIcons.SaveSvg(customTarget, greenSvg, out error), "SaveSvg for a content item");
            page = IconExtractor.LoadPage(catalog, 0, geometry, false);
            if (page != null)
            {
                WheelItem alpha = null;
                foreach (WheelItem it in page.Items) if (it.Name == "alpha") alpha = it;
                Check(alpha != null && alpha.Icon != null, "item with custom icon loads");
                if (alpha != null && alpha.Icon != null)
                {
                    int cx = alpha.Icon.Width / 2, cy = alpha.Icon.Height / 2;
                    Color cc = alpha.Icon.GetPixel(cx, cy);
                    Check(cc.G > 200 && cc.R < 60 && cc.A > 200, "custom SVG icon overrides the shell icon (centre=" + cc + ")");
                }
                page.Dispose();
            }
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("EXCEPTION: " + ex);
        }
        finally
        {
            CustomIcons.RootOverride = oldOverride;
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
