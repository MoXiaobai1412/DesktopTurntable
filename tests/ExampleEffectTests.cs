using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using DesktopTurntable;

internal static class ExampleEffectTests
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
        BackdropEffect[] effects = new BackdropEffect[]
        {
            new NebulaDriftEffect(), new FirefliesEffect(), new OceanTidesEffect(), new OrreryEffect(),
            new DuskRidgeEffect(), new FrostBloomEffect(), new JellyfishDriftEffect(), new SakuraBreezeEffect(),
            new GalaxyEffect(), new BlackHoleEffect(), new MandalaEffect(), new LotusEffect(),
            new SnowflakeEffect(), new ButterflyEffect()
        };
        string[] expectedIds = new string[] {
            "example-nebula", "example-fireflies", "example-tides", "example-orrery",
            "example-dusk-ridge", "example-frost-bloom", "example-jellyfish-drift", "example-sakura-breeze",
            "example-galaxy", "example-black-hole", "example-mandala", "example-lotus",
            "example-snowflake", "example-butterfly" };
        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool metaGood = effects.Length == 14;
        for (int i = 0; i < effects.Length; i++)
        {
            BackdropEffect fx = effects[i];
            if (fx.Id != expectedIds[i] || string.IsNullOrEmpty(fx.DisplayName) || !fx.Animated) metaGood = false;
            if (!ids.Add(fx.Id) || !names.Add(fx.DisplayName)) metaGood = false;
            if (fx.Id == "classic" || fx.Id == "gradient" || fx.Id == "aurora" || fx.Id == "stars" || fx.Id == "ripples" || fx.Id == "grid" || fx.Id == "rain" || fx.Id == "bokeh") metaGood = false;
        }
        Check(effects.Length == 14, "fourteen example effects are provided");
        Check(metaGood, "example ids/names are unique, non-empty, animated and do not collide with built-ins");

        bool cornersOpaque = true, framesDiffer = true, timeSafe = true, frameOpaque = true;
        for (int i = 0; i < effects.Length; i++)
        {
            BackdropEffect fx = effects[i];
            try
            {
                using (Bitmap s = RenderStatic(fx, 480, 300, 1.5f))
                {
                    int[][] pts = new int[][] { new int[] { 0, 0 }, new int[] { 479, 0 }, new int[] { 0, 299 }, new int[] { 479, 299 }, new int[] { 240, 150 }, new int[] { 40, 40 } };
                    for (int p = 0; p < pts.Length; p++) if (s.GetPixel(pts[p][0], pts[p][1]).A != 255) cornersOpaque = false;
                    using (Bitmap f1 = (Bitmap)s.Clone())
                    using (Bitmap f2 = (Bitmap)s.Clone())
                    {
                        using (Graphics g = Graphics.FromImage(f1)) fx.PaintFrame(g, new Rectangle(0, 0, 480, 300), 1.5f, 0.35);
                        using (Graphics g = Graphics.FromImage(f2)) fx.PaintFrame(g, new Rectangle(0, 0, 480, 300), 1.5f, 2.4);
                        if (DiffPixels(f1, f2) < 80) framesDiffer = false;
                        for (int y = 0; y < 300; y += 7) for (int x = 0; x < 480; x += 7) if (f1.GetPixel(x, y).A != 255) frameOpaque = false;
                    }
                }
                using (Bitmap huge = RenderStatic(fx, 320, 200, 1f))
                using (Graphics g = Graphics.FromImage(huge)) fx.PaintFrame(g, new Rectangle(0, 0, 320, 200), 1f, 10000000.5);
            }
            catch (Exception ex)
            {
                Console.WriteLine("  EXCEPTION " + fx.Id + ": " + ex.Message);
                timeSafe = false;
            }
        }
        Check(cornersOpaque, "every example PaintStatic fills an opaque background at the edges and center");
        Check(framesDiffer, "every example PaintFrame visibly animates between two times");
        Check(frameOpaque, "PaintFrame overlays keep the cached background opaque");
        Check(timeSafe, "large elapsed times do not throw");

        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
