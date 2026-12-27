using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using DesktopTurntable;

// Compile with src/*.cs and /main:PanelCacheTests. Run from the repository root.
internal static class PanelCacheTests
{
    private static object Field(object owner, string name)
    {
        return owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }

    private static void Paint(Control control)
    {
        using (Bitmap bitmap = new Bitmap(control.Width, control.Height))
            control.DrawToBitmap(bitmap, control.ClientRectangle);
    }

    private static void TestGallery(string svgPath)
    {
        File.WriteAllText(svgPath, "<svg viewBox='0 0 32 32'><circle cx='16' cy='16' r='12' fill='#2468ab'/></svg>");
        using (IconRepositoryPage page = new IconRepositoryPage(null))
        {
            page.Size = new Size(800, 630);
            var items = (List<IconRepositoryItem>)Field(page, "_items");
            for (int i = 0; i < 1000; ++i)
                items.Add(new IconRepositoryItem { SvgPath = svgPath, Name = "Icon " + i, Removable = true });
            var board = (IconGalleryBoard)Field(page, "_board");
            var cache = (IconPreviewCache)Field(board, "_previews");
            var images = (IDictionary)Field(cache, "_images");
            var show = page.GetType().GetMethod("ShowPage", BindingFlags.Instance | BindingFlags.NonPublic);
            show.Invoke(page, new object[] { 0 });
            Check(images.Count == 0, "No previews rendered before paint");
            Paint(board);
            Check(images.Count == 10 && images[0] is Bitmap, "1000 icons, 10 cached previews");
            show.Invoke(page, new object[] { 99 });
            Check(images.Count == 0, "Previous page released");
            Paint(board);
            Check(images.Count == 10 && ((List<IconRepositoryItem>)Field(board, "_items"))[9].Name == "Icon 999",
                "Last page reachable with the same memory bound");
            page.ReleaseGallery();
            Check(images.Count == 0 && ((IList)Field(page, "_items")).Count == 0, "Gallery released on navigation");
            for (int i = 0; i < 40; ++i) cache.Get(i, svgPath);
            Check(images.Count == 12 && !images.Contains(0), "Picker cache evicts old images");
        }
    }

    private static void TestPluginImages(string file)
    {
        File.Copy("marketplace/effects/OrreryEffect.dll", file);
        var first = PluginAssemblyCache.Load(file);
        for (int i = 0; i < 20; i++)
            if (!ReferenceEquals(first, PluginAssemblyCache.Load(file)))
                throw new InvalidOperationException("Duplicate assembly loaded");
        File.Copy("marketplace/effects/GalaxyEffect.dll", file, true);
        Check(!ReferenceEquals(first, PluginAssemblyCache.Load(file)), "Changed DLL at the same path is reloaded");
        File.Copy("marketplace/effects/OrreryEffect.dll", file, true);
        Check(ReferenceEquals(first, PluginAssemblyCache.Load(file)), "Unchanged and restored DLLs reuse their assembly");
    }

    [STAThread]
    private static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "PanelCache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string svg = Path.Combine(dir, "sample.svg");
        string dll = Path.Combine(dir, "plugin.dll");
        try { TestGallery(svg); TestPluginImages(dll); return 0; }
        catch (Exception ex) { Console.WriteLine("FAIL " + ex); return 1; }
        finally { File.Delete(svg); File.Delete(dll); Directory.Delete(dir); }
    }
}
