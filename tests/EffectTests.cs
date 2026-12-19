using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using DesktopTurntable;

internal static class EffectTests
{
    private static int _pass;
    private static int _fail;

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }

    private static Bitmap RenderStatic(BackdropEffect fx, int w, int h, float dpi)
    {
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        bmp.SetResolution(96f, 96f);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            fx.PaintStatic(g, new Rectangle(0, 0, w, h), dpi);
        }
        return bmp;
    }

    private static int DiffPixels(Bitmap a, Bitmap b)
    {
        int diff = 0;
        for (int y = 0; y < a.Height; y += 3)
        {
            for (int x = 0; x < a.Width; x += 3)
            {
                Color c = a.GetPixel(x, y);
                Color d = b.GetPixel(x, y);
                if (Math.Abs(c.A - d.A) > 6 || Math.Abs(c.R - d.R) > 6 || Math.Abs(c.G - d.G) > 6 || Math.Abs(c.B - d.B) > 6) diff++;
            }
        }
        return diff;
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        string tempDir = Path.Combine(Path.GetTempPath(), "DT_EffectTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string oldOverride = BackdropEffectRegistry.DirectoryOverride;
        try
        {
            BackdropEffectRegistry.DirectoryOverride = tempDir;
            BackdropEffectRegistry.Reload();
            List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
            Check(all.Count >= 8, "at least 8 built-in effects (" + all.Count + ")");
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool allGood = true;
            int animated = 0;
            for (int i = 0; i < all.Count; i++)
            {
                BackdropEffectEntry e = all[i];
                if (string.IsNullOrEmpty(e.Id) || string.IsNullOrEmpty(e.DisplayName) || e.Effect == null) allGood = false;
                if (!ids.Add(e.Id)) allGood = false;
                if (!names.Add(e.DisplayName)) allGood = false;
                if (e.Animated) animated++;
            }
            Check(allGood, "effect ids and display names are unique and non-empty");
            Check(animated >= 4, "several animated effects are available (" + animated + ")");
            Check(BackdropEffectRegistry.Exists("gradient"), "default effect id exists");
            Check(BackdropEffectRegistry.Find(BackdropEffectRegistry.DefaultId) != null && BackdropEffectRegistry.Find(BackdropEffectRegistry.DefaultId).Id == BackdropEffectRegistry.DefaultId, "Find returns the default effect");
            Check(BackdropEffectRegistry.Find("no-such-effect-xyz") != null && BackdropEffectRegistry.Find("no-such-effect-xyz").Id == BackdropEffectRegistry.DefaultId, "unknown effect id falls back to default");
            Check(BackdropEffectRegistry.PluginCount == 0, "no plugins without DLLs");

            bool staticOpaque = true;
            bool framesDiffer = true;
            bool frameSafe = true;
            for (int i = 0; i < all.Count; i++)
            {
                BackdropEffectEntry e = all[i];
                try
                {
                    using (Bitmap s = RenderStatic(e.Effect, 320, 200, 1.5f))
                    {
                        int[][] pts = new int[][] { new int[] { 0, 0 }, new int[] { 319, 0 }, new int[] { 0, 199 }, new int[] { 319, 199 }, new int[] { 160, 100 }, new int[] { 40, 40 } };
                        for (int p = 0; p < pts.Length; p++)
                        {
                            if (s.GetPixel(pts[p][0], pts[p][1]).A != 255) staticOpaque = false;
                        }
                        if (e.Animated)
                        {
                            using (Bitmap f1 = (Bitmap)s.Clone())
                            using (Bitmap f2 = (Bitmap)s.Clone())
                            {
                                using (Graphics g = Graphics.FromImage(f1)) e.Effect.PaintFrame(g, new Rectangle(0, 0, 320, 200), 1.5f, 0.35);
                                using (Graphics g = Graphics.FromImage(f2)) e.Effect.PaintFrame(g, new Rectangle(0, 0, 320, 200), 1.5f, 2.4);
                                if (DiffPixels(f1, f2) < 5) framesDiffer = false;
                            }
                            using (Bitmap f3 = (Bitmap)s.Clone())
                            {
                                using (Graphics g = Graphics.FromImage(f3)) e.Effect.PaintFrame(g, new Rectangle(0, 0, 320, 200), 1.5f, 100000.0);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("  effect " + e.Id + " threw: " + ex.Message);
                    staticOpaque = false;
                    frameSafe = false;
                }
            }
            Check(staticOpaque, "every PaintStatic covers the whole bounds opaquely");
            Check(framesDiffer, "animated effects draw different frames at different times");
            Check(frameSafe, "large time values and frames render without exceptions");

            // corrupt DLLs in the plugin directory must not break the registry
            File.WriteAllText(Path.Combine(tempDir, "broken.dll"), "not a real assembly");
            BackdropEffectRegistry.Reload();
            List<BackdropEffectEntry> again = BackdropEffectRegistry.All();
            Check(again.Count == all.Count, "a broken plugin DLL does not break effect discovery");
            Check(BackdropEffectRegistry.PluginCount == 0, "broken DLL is not registered as plugin");
            BackdropEffectRegistry.Reload();
            Check(BackdropEffectRegistry.All().Count == all.Count, "Reload is stable");
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("EXCEPTION: " + ex);
        }
        finally
        {
            BackdropEffectRegistry.DirectoryOverride = oldOverride;
            try { Directory.Delete(tempDir, true); } catch { }
        }
        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
