using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace DesktopTurntable.Tests
{
    internal static class VisualHarness
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo OnPaintMethod = typeof(WheelForm).GetMethod("OnPaint", Flags);

        private static void SetField(WheelForm form, string name, object value)
        {
            FieldInfo fi = typeof(WheelForm).GetField(name, Flags);
            if (fi == null) throw new Exception("field not found: " + name);
            fi.SetValue(form, value);
        }

        private static WheelForm NewForm(int w, int h, float dpi, string folderName, float cx, float cy)
        {
            WheelForm form = new WheelForm();
            form.StartPosition = FormStartPosition.Manual;
            form.Bounds = new Rectangle(0, 0, w, h);
            form.Prepare();
            if (form.ClientSize.Width != w || form.ClientSize.Height != h)
            {
                form.ClientSize = new Size(w, h);
            }
            SetField(form, "_monitorBounds", new Rectangle(0, 0, w, h));
            SetField(form, "_dpi", dpi);
            SetField(form, "_folderName", folderName ?? "");
            SetField(form, "_centerX", cx);
            SetField(form, "_centerY", cy);
            return form;
        }

        private static void Render(WheelForm form, int w, int h, string path)
        {
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                PaintEventArgs pea = new PaintEventArgs(g, new Rectangle(0, 0, w, h));
                try
                {
                    OnPaintMethod.Invoke(form, new object[] { pea });
                }
                catch (TargetInvocationException ex)
                {
                    Console.WriteLine("PAINT ERROR " + path + ": " + ex.InnerException);
                    throw;
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        private static void Scenario(string outDir, string name, string folderPath, int pageIndex,
            int hoverItem, int w, int h, float dpi, string state, string label, float cx, float cy)
        {
            string file = Path.Combine(outDir, name + ".png");
            FolderCatalog catalog = null;
            LoadedPage page = null;
            string folderName = label;
            try
            {
                bool needsCatalog = state == "empty" || state == "ready" || state == "hover" || state == "pageloading" || state == "page2" || state == "page3";
                if (needsCatalog)
                {
                    catalog = FolderCatalog.Load(folderPath);
                    catalog.PageCapacity = WheelLayout.ComputePageCapacity(w, h, dpi, cx, cy);
                    if (folderName == null) folderName = catalog.FolderName;
                }
                WheelGeometry geometry = new WheelGeometry(w, h, dpi, cx, cy);
                if (catalog != null && (state == "ready" || state == "hover" || state == "page2" || state == "page3"))
                {
                    int p = state == "page2" ? 1 : (state == "page3" ? 2 : pageIndex);
                    page = IconExtractor.LoadPage(catalog, p, geometry, true);
                }
                using (WheelForm form = NewForm(w, h, dpi, folderName, cx, cy))
                {
                    if (state == "loading")
                    {
                        SetField(form, "_state", OverlayState.Loading);
                    }
                    else if (state == "error")
                    {
                        form.SetError(label);
                    }
                    else if (state == "empty")
                    {
                        LoadedPage emptyPage = IconExtractor.LoadPage(catalog, 0, geometry, true);
                        try { form.SetPageData(catalog, emptyPage, 0); Render(form, w, h, file); }
                        finally { emptyPage.Dispose(); }
                        Console.WriteLine("saved " + file + " state=" + state + " items=" + catalog.TotalCount + " rings=" + (form.CurrentLayout == null ? 0 : form.CurrentLayout.RingCount));
                        return;
                    }
                    else if (state == "pageloading")
                    {
                        form.SetPageLoading(catalog, 1);
                    }
                    else
                    {
                        int p = state == "page2" ? 1 : (state == "page3" ? 2 : pageIndex);
                        form.SetPageData(catalog, page, p);
                        // Static screenshots show the settled state of the opening animation.
                        SetField(form, "_animating", false);
                        SetField(form, "_animT", 1f);
                        if (state == "hover" && hoverItem >= 0)
                        {
                            WheelLayout layout = form.CurrentLayout;
                            int idx = layout.Items[hoverItem % layout.Items.Count].ItemIndex;
                            form.SetHover(idx);
                        }
                    }
                    Render(form, w, h, file);
                    WheelLayout l = form.CurrentLayout;
                    Console.WriteLine("saved " + file + " state=" + state
                        + (catalog != null ? " total=" + catalog.TotalCount + " cap=" + catalog.PageCapacity + " pages=" + catalog.PageCount : "")
                        + (l != null ? " rings=" + l.RingCount + " items=" + l.Items.Count + " iconPx=" + l.IconPx + " center=" + l.CenterX.ToString("0") + "," + l.CenterY.ToString("0") + " hub=" + l.HubRadius.ToString("0.0") + " outer=" + l.OuterEdgeRadius.ToString("0.0") : ""));
                }
            }
            finally
            {
                if (page != null) page.Dispose();
            }
        }

        /// <summary>Renders frames of the centre-out reveal (t = 0..1) for the many fixture.</summary>
        private static void RevealFrames(string outDir, int w, int h, float dpi, float cx, float cy)
        {
            string many = Path.GetFullPath(Path.Combine("tests", "fixtures", "many"));
            FolderCatalog catalog = FolderCatalog.Load(many);
            catalog.PageCapacity = WheelLayout.ComputePageCapacity(w, h, dpi, cx, cy);
            WheelGeometry geometry = new WheelGeometry(w, h, dpi, cx, cy);
            LoadedPage page = IconExtractor.LoadPage(catalog, 0, geometry, true);
            try
            {
                using (WheelForm form = NewForm(w, h, dpi, "many", cx, cy))
                {
                    form.SetPageData(catalog, page, 0);
                    float[] times = new float[] { 0.08f, 0.20f, 0.36f, 0.56f, 0.80f };
                    for (int i = 0; i < times.Length; i++)
                    {
                        SetField(form, "_animating", true);
                        SetField(form, "_animT", times[i]);
                        string file = Path.Combine(outDir, "17_reveal_" + (i + 1) + ".png");
                        Stopwatch sw = Stopwatch.StartNew();
                        Render(form, w, h, file);
                        sw.Stop();
                        Console.WriteLine("saved " + file + " t=" + times[i] + " paintMs=" + sw.ElapsedMilliseconds);
                    }
                    SetField(form, "_animating", false);
                    SetField(form, "_animT", 1f);
                    Render(form, w, h, Path.Combine(outDir, "17_reveal_final.png"));
                }
            }
            finally { page.Dispose(); }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            string outDir = args.Length > 0 ? args[0] : "tests\\out";
            Directory.CreateDirectory(outDir);
            int w = 2560, h = 1600;
            float dpi = 1.5f;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string req = Path.Combine(desktop, "需求文档");
            string games = Path.Combine(desktop, "Games");
            string many = Path.GetFullPath(Path.Combine("tests", "fixtures", "many"));
            string empty = Path.GetFullPath(Path.Combine("tests", "fixtures", "empty"));

            // Concentric wheel centred on the folder icon position for real desktop folders.
            Scenario(outDir, "01_loading", null, 0, -1, w, h, dpi, "loading", "需求文档", 977f, 778f);
            Scenario(outDir, "02_req_ready", req, 0, -1, w, h, dpi, "ready", null, 977f, 778f);
            Scenario(outDir, "03_req_hover", req, 0, 2, w, h, dpi, "hover", null, 977f, 778f);
            Scenario(outDir, "04_games_ready", games, 0, -1, w, h, dpi, "ready", null, 1667f, 925f);
            Scenario(outDir, "05_games_hover", games, 0, 1, w, h, dpi, "hover", null, 1667f, 925f);
            Scenario(outDir, "06_many_page1", many, 0, -1, w, h, dpi, "ready", null, 1280f, 800f);
            Scenario(outDir, "07_many_page1_hover", many, 0, 5, w, h, dpi, "hover", null, 1280f, 800f);
            Scenario(outDir, "08_many_pageloading", many, 1, -1, w, h, dpi, "pageloading", null, 1280f, 800f);
            Scenario(outDir, "09_many_page2", many, 1, -1, w, h, dpi, "page2", null, 1280f, 800f);
            Scenario(outDir, "10_empty", empty, 0, -1, w, h, dpi, "empty", null, 977f, 778f);
            Scenario(outDir, "11_error", null, 0, -1, w, h, dpi, "error", "无法读取", 977f, 778f);
            Scenario(outDir, "12_games_1080", games, 0, 3, 1920, 1080, 1.0f, "hover", null, 960f, 540f);
            // Corner folder: only the visible quarter of the wheel is used, three rings, pages grow.
            Scenario(outDir, "13_many_corner", many, 0, -1, w, h, dpi, "ready", null, 202f, 125f);
            Scenario(outDir, "14_many_corner_hover", many, 0, 2, w, h, dpi, "hover", null, 202f, 125f);
            // Left edge folder: roughly half of the wheel is visible.
            Scenario(outDir, "15_many_left", many, 0, -1, w, h, dpi, "ready", null, 150f, 800f);
            // Last page of the centre folder.
            Scenario(outDir, "16_many_page3", many, 2, -1, w, h, dpi, "page3", null, 1280f, 800f);
            RevealFrames(outDir, w, h, dpi, 1280f, 800f);
            return 0;
        }
    }
}
