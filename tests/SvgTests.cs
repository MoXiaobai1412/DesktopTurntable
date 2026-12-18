using System;
using System.Drawing;
using System.Text;
using DesktopTurntable;

internal static class SvgTests
{
    private static int _pass;
    private static int _fail;

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }

    private static Color Center(Bitmap b)
    {
        return b.GetPixel(b.Width / 2, b.Height / 2);
    }

    private static Bitmap Render(string svg, int size)
    {
        string error;
        Bitmap b = SvgRenderer.Render(svg, size, out error);
        if (b == null) Console.WriteLine("  render error: " + error);
        return b;
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            using (Bitmap b = Render("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\" fill=\"#00ff00\"><rect width=\"10\" height=\"10\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.G > 220 && c.R < 40 && c.B < 40 && c.A > 200, "root fill is inherited (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\" style=\"fill:#ff0000\"><rect width=\"10\" height=\"10\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.R > 220 && c.G < 40 && c.B < 40, "root style is applied (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.R > 220 && c.G > 220 && c.B > 220 && c.A > 200, "unspecified fill renders light (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\" fill=\"currentColor\"><rect width=\"10\" height=\"10\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.R > 220 && c.G > 220 && c.B > 220 && c.A > 200, "currentColor defaults to light (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\" color=\"#ff8800\" fill=\"currentColor\"><rect width=\"10\" height=\"10\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.R > 220 && c.G > 100 && c.G < 180 && c.B < 50, "currentColor follows color property (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 100 100\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"10\"><rect x=\"20\" y=\"20\" width=\"60\" height=\"60\"/></svg>", 64))
            {
                Color edge = b.GetPixel(13, 32);
                Color mid = Center(b);
                Check(edge.A > 200 && edge.R > 200 && edge.G > 200 && edge.B > 200, "root stroke painted on outline (got " + edge + ")");
                Check(mid.A < 20, "root fill=none leaves interior transparent (got " + mid + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 16 16\"><path d=\"M8 1a7 7 0 1 0 0 14A7 7 0 0 0 8 1zM0 0h2v2H0z\" fill=\"#ffffff\"/></svg>", 64))
            {
                Color mid = Center(b);
                Color corner = b.GetPixel(4, 4);
                Color outside = b.GetPixel(60, 4);
                Check(mid.A > 200, "compact arc flags path renders the disc (got " + mid + ")");
                Check(corner.A > 200, "subpath after arc is kept (got " + corner + ")");
                Check(outside.A < 20, "outside the disc stays transparent (got " + outside + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\"><style>.c{fill:#00ff00}</style><rect class=\"c\" fill=\"#ff0000\" width=\"10\" height=\"10\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.G > 220 && c.R < 40, "class CSS overrides presentation attribute (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\"><style>.c{fill:#00ff00}</style><rect class=\"c\" style=\"fill:#0000ff\" width=\"10\" height=\"10\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.B > 220 && c.G < 40, "inline style overrides CSS (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\"><style>g .d{fill:#00ff00}</style><g><rect class=\"d\" width=\"10\" height=\"10\" fill=\"#ff0000\"/></g></svg>", 32))
            {
                Color c = Center(b);
                Check(c.G > 220 && c.R < 40, "descendant selector matches (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\"><style>g > rect{fill:#00ffff}</style><g><rect width=\"10\" height=\"10\"/></g></svg>", 32))
            {
                Color c = Center(b);
                Check(c.G > 220 && c.B > 220 && c.R < 40, "child combinator matches (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 10 10\"><defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"#ff0000\"/><stop offset=\"1\" stop-color=\"#0000ff\"/></linearGradient></defs><rect width=\"10\" height=\"10\" style=\"fill:url('#g')\"/></svg>", 32))
            {
                Color left = b.GetPixel(2, 16);
                Color right = b.GetPixel(29, 16);
                Check(left.R > 150 && left.B < 120 && right.B > 150 && right.R < 120, "quoted url gradient resolves (left " + left + ", right " + right + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 100 100\"><defs><symbol id=\"ic\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"#00ff00\"/></symbol></defs><use href=\"#ic\" x=\"25\" y=\"25\" width=\"50\" height=\"50\"/></svg>", 100))
            {
                Color mid = Center(b);
                Color corner = b.GetPixel(10, 10);
                Check(mid.G > 220 && mid.A > 200, "symbol use viewBox maps to x/y/width/height (got " + mid + ")");
                Check(corner.A < 20, "symbol use stays inside its viewport (got " + corner + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 100 100\"><defs><clipPath id=\"c\"><circle cx=\"50\" cy=\"50\" r=\"20\"/></clipPath></defs><rect width=\"100\" height=\"100\" fill=\"#ff0000\" clip-path=\"url(#c)\"/></svg>", 100))
            {
                Color mid = Center(b);
                Color corner = b.GetPixel(10, 10);
                Check(mid.R > 200 && mid.A > 200, "clip-path keeps the clipped region (got " + mid + ")");
                Check(corner.A < 20, "clip-path hides outside the clip (got " + corner + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 100 100\"><path fill-rule=\"evenodd\" fill=\"#ffffff\" d=\"M0 0h100v100H0zM30 30h40v40H30z\"/></svg>", 100))
            {
                Color mid = Center(b);
                Color ring = b.GetPixel(10, 50);
                Check(mid.A < 20, "evenodd hole is transparent (got " + mid + ")");
                Check(ring.A > 200, "evenodd outer region is filled (got " + ring + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 100 100\"><svg x=\"25\" y=\"25\" width=\"50\" height=\"50\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"#00ff00\"/></svg></svg>", 100))
            {
                Color mid = Center(b);
                Color corner = b.GetPixel(10, 10);
                Check(mid.G > 220 && mid.A > 200, "nested svg viewBox maps correctly");
                Check(corner.A < 20, "nested svg stays inside viewport");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 100 100\"><image x=\"0\" y=\"0\" width=\"100\" height=\"100\" href=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==\"/></svg>", 64))
            {
                Color c = Center(b);
                Check(c.A > 80 && c.R > 200 && c.G < 80, "embedded data:image/png is drawn (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 100 100\"><rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"url('#missing')\"/></svg>", 32))
            {
                Color c = Center(b);
                Check(c.A > 200 && c.R > 200 && c.G > 200 && c.B > 200, "missing gradient falls back to light colour (got " + c + ")");
            }
            using (Bitmap b = Render("<svg viewBox=\"0 0 200 200\"><use href=\"#ic\" transform=\"translate(10 0)\" x=\"90\" y=\"90\" width=\"20\" height=\"20\"/><defs><symbol id=\"ic\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"#00ffff\"/></symbol></defs></svg>", 100))
            {
                Color hit = b.GetPixel(55, 50);
                Color miss = b.GetPixel(5, 5);
                Check(hit.B > 220 && hit.G > 220 && hit.A > 200, "use symbol honours transform before x/y (got " + hit + ")");
                Check(miss.A < 20, "use symbol does not paint at origin (got " + miss + ")");
            }
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("EXCEPTION: " + ex);
        }
        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
