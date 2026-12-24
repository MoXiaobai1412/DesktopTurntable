using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable.Tests
{
    /// <summary>
    /// Renders the README's animated demos straight from the real wheel renderer.
    /// This is a development tool: it uses tiny public test fixtures for the folder
    /// contents and fake title/process entries for the wheel-space ring, so no
    /// personal desktop items or window titles end up in the documentation.
    /// Compile with the application sources and /define:TESTHOOKS, then pass an
    /// output directory for the PNG frame sequence. tools/render_readme_gifs.py
    /// turns the frames into the optimized GIFs in docs/gifs.
    /// </summary>
    internal static class DemoGifFrames
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int W = 1706;
        private const int H = 1066;
        private const float Dpi = 1.0f;
        private static string _out;
        private static readonly StringBuilder Manifest = new StringBuilder();
        private static int _serial;

        private static void SetField(object target, string name, object value)
        {
            Type t = target.GetType();
            FieldInfo fi = null;
            while (t != null && fi == null)
            {
                fi = t.GetField(name, Flags);
                t = t.BaseType;
            }
            if (fi == null) throw new Exception("field not found: " + name);
            fi.SetValue(target, value);
        }

        private static float EaseOut(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = 1f - t;
            return 1f - u * u * u;
        }

        private static WheelForm NewForm(string folderName, float cx, float cy)
        {
            WheelForm form = new WheelForm();
            form.StartPosition = FormStartPosition.Manual;
            form.Bounds = new Rectangle(0, 0, W, H);
            form.Prepare();
            if (form.ClientSize.Width != W || form.ClientSize.Height != H)
                form.ClientSize = new Size(W, H);
            SetField(form, "_monitorBounds", new Rectangle(0, 0, W, H));
            SetField(form, "_dpi", Dpi);
            SetField(form, "_folderName", folderName ?? "");
            SetField(form, "_centerX", cx);
            SetField(form, "_centerY", cy);
            return form;
        }

        private static void Render(WheelForm form, string gif, int durationMs)
        {
            string name = string.Format("{0}_{1:000}.png", gif, _serial++);
            string path = Path.Combine(_out, name);
            // Use premultiplied alpha like WheelForm's real layered surface: the
            // animated effects blend their radial glows with GDI AlphaBlend.
            using (Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                Paint(form, g);
                // The real window paints onto a layered surface whose alpha survives
                // BitBlt from the cached HBITMAP. A managed Bitmap can lose that alpha
                // in BitBlt, which would corrupt the animated glows, so use the
                // regular DrawImage path once the static backdrop has been cached.
                FieldInfo hbitmap = typeof(WheelForm).GetField("_backdropHBitmap", Flags);
                if (hbitmap != null && (IntPtr)hbitmap.GetValue(form) != IntPtr.Zero)
                {
                    hbitmap.SetValue(form, IntPtr.Zero);
                    g.Clear(Color.Black);
                    Paint(form, g);
                }
                bmp.Save(path, ImageFormat.Png);
            }
            Manifest.Append(gif).Append('\t').Append(name).Append('\t').Append(durationMs).Append('\n');
        }

        private static void Paint(WheelForm form, Graphics g)
        {
            PaintEventArgs pea = new PaintEventArgs(g, new Rectangle(0, 0, W, H));
            try { typeof(WheelForm).GetMethod("OnPaint", Flags).Invoke(form, new object[] { pea }); }
            catch (TargetInvocationException ex) { throw new Exception("Paint failed: " + ex.InnerException); }
        }

        private static LoadedPage LoadFixture(string fixture, WheelGeometry geometry)
        {
            FolderCatalog catalog = FolderCatalog.Load(Path.GetFullPath(Path.Combine("tests", "fixtures", fixture)));
            catalog.PageCapacity = WheelLayout.ComputePageCapacity(W, H, Dpi, W * 0.5f, H * 0.5f);
            Console.WriteLine("fixture " + fixture + ": total=" + catalog.TotalCount + " cap=" + catalog.PageCapacity + " pages=" + catalog.PageCount);
            return IconExtractor.LoadPage(catalog, 0, geometry, true);
        }

        private static void WheelHero(string gif)
        {
            float cx = W * 0.5f, cy = H * 0.5f;
            WheelGeometry geometry = new WheelGeometry(W, H, Dpi, cx, cy);
            LoadedPage page = LoadFixture("many", geometry);
            try
            {
                using (WheelForm form = NewForm("设计素材", cx, cy))
                {
                    form.SetPageData(FolderCatalog.Load(Path.GetFullPath(Path.Combine("tests", "fixtures", "many"))), page, 0, false);
                    form.SetBackdropEffect("gradient");
                    SetField(form, "_animating", false);
                    SetField(form, "_animT", 1f);
                    WheelLayout layout = form.CurrentLayout;
                    int ring0 = 0, ring1 = 0, ring2 = 0;
                    for (int i = 0; i < layout.Items.Count; i++)
                    {
                        if (layout.Items[i].Ring == 0) ring0++;
                        else if (layout.Items[i].Ring == 1) ring1++;
                        else if (layout.Items[i].Ring == 2) ring2++;
                    }
                    Console.WriteLine("hero layout: rings=" + layout.RingCount + " items=" + layout.Items.Count + " (" + ring0 + "/" + ring1 + "/" + ring2 + ") iconPx=" + layout.IconPx);
                    float[] reveal = new float[] { 0.04f, 0.11f, 0.19f, 0.28f, 0.38f, 0.49f, 0.60f, 0.72f, 0.84f, 0.93f, 1.0f };
                    for (int i = 0; i < reveal.Length; i++)
                    {
                        bool animating = reveal[i] < 1f;
                        SetField(form, "_animating", animating);
                        SetField(form, "_animT", reveal[i]);
                        Render(form, gif, 30);
                    }
                    SetField(form, "_animating", false);
                    SetField(form, "_animT", 1f);
                    SetField(form, "_hoverIndex", -1);
                    SetField(form, "_hoverProgress", 0f);
                    Render(form, gif, 480);

                    int hoverPlaced = Math.Min(2, layout.Items.Count - 1);
                    Console.WriteLine("hero hover placed=" + hoverPlaced + " item=" + layout.Items[hoverPlaced].ItemIndex + " name=" + page.Items[layout.Items[hoverPlaced].ItemIndex].Name);
                    float[] fade = new float[] { 0.12f, 0.24f, 0.36f, 0.48f, 0.62f, 0.76f, 0.90f, 1.0f };
                    for (int i = 0; i < fade.Length; i++)
                    {
                        SetField(form, "_hoverIndex", hoverPlaced);
                        SetField(form, "_hoverProgress", EaseOut(fade[i]));
                        Render(form, gif, 20);
                    }
                    Render(form, gif, 1400);

                    // Smooth fade-out, like moving off the item while the mouse button is held.
                    for (int i = 0; i < fade.Length; i++)
                    {
                        SetField(form, "_hoverIndex", -1);
                        SetField(form, "_hoverOutIndex", hoverPlaced);
                        SetField(form, "_hoverOutProgress", 1f - EaseOut(fade[i]));
                        SetField(form, "_hoverProgress", 0f);
                        Render(form, gif, 20);
                    }
                    SetField(form, "_hoverOutIndex", -1);
                    SetField(form, "_hoverOutProgress", 0f);
                    Render(form, gif, 520);
                    SetField(form, "_animating", false);
                }
            }
            finally { page.Dispose(); }
        }

        private static OpenWindowInfo Window(string title, string exe, int i)
        {
            OpenWindowInfo w = new OpenWindowInfo();
            w.Hwnd = new IntPtr(0x1000 + i);
            w.Title = title;
            w.ProcessPath = exe;
            w.ProcessId = 2000 + i;
            return w;
        }

        private static void WheelSpace(string gif)
        {
            string temp = Path.Combine(Path.GetTempPath(), "dt_gif_work", "space_pins");
            Directory.CreateDirectory(temp);
            string[] pinNames = new string[] { "项目资料", "设计素材", "学习笔记" };
            List<string> pins = new List<string>();
            for (int i = 0; i < pinNames.Length; i++)
            {
                string dir = Path.Combine(temp, pinNames[i]);
                Directory.CreateDirectory(dir);
                pins.Add(dir);
            }
            // A mixed inner ring shows that website pins sit next to ordinary folders.
            pins.Add("https://github.com/MoXiaobai1412/DesktopTurntable");
            pins.Add("https://docs.python.org/3/");
            pins.Add("https://www.bilibili.com/");
            string oldOverride = SpacePins.OverrideFile;
            List<OpenWindowInfo> oldWindows = WheelSpaceBuilder.TestWindows;
            try
            {
                SpacePins.OverrideFile = Path.Combine(temp, "space.txt");
                SpacePins.Save(pins);
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                List<OpenWindowInfo> wins = new List<OpenWindowInfo>();
                wins.Add(Window("项目计划 - 记事本", Path.Combine(sys, "notepad.exe"), 0));
                wins.Add(Window("远程桌面", Path.Combine(sys, "mstsc.exe"), 1));
                wins.Add(Window("计算器", Path.Combine(sys, "calc.exe"), 2));
                wins.Add(Window("工作文件夹", Path.Combine(Path.GetDirectoryName(sys), "explorer.exe"), 3));
                wins.Add(Window("命令提示符", Path.Combine(sys, "cmd.exe"), 4));
                wins.Add(Window("Windows PowerShell", Path.Combine(sys, "WindowsPowerShell", "v1.0", "powershell.exe"), 5));
                wins.Add(Window("任务管理器", Path.Combine(sys, "Taskmgr.exe"), 6));
                wins.Add(Window("系统信息", Path.Combine(sys, "msinfo32.exe"), 7));
                WheelSpaceBuilder.TestWindows = wins;

                float cx = W * 0.5f, cy = H * 0.5f;
                WheelGeometry geometry = new WheelGeometry(W, H, Dpi, cx, cy);
                int pinCount, windowCount;
                LoadedPage page = WheelSpaceBuilder.Build(geometry, out pinCount, out windowCount);
                try
                {
                    Console.WriteLine("space: pins=" + pinCount + " windows=" + windowCount + " items=" + page.Items.Count);
                    using (WheelForm form = NewForm("转盘空间", cx, cy))
                    {
                        form.ShowSpaceOverlay(new Rectangle(0, 0, W, H), Dpi, cx, cy);
                        form.SetSpacePage(page, pinCount, windowCount, 0, false);
                        form.SetBackdropEffect("gradient");
                        SetField(form, "_animating", false);
                        SetField(form, "_animT", 1f);
                        WheelLayout layout = form.CurrentLayout;
                        int hoverPlaced = -1;
                        int hoverUrl = -1;
                        for (int i = 0; i < layout.Items.Count; i++)
                        {
                            int ii = layout.Items[i].ItemIndex;
                            if (hoverPlaced < 0 && ii >= pinCount && ii < page.Items.Count) hoverPlaced = i;
                            if (hoverUrl < 0 && ii < pinCount && page.Items[ii].SpaceKind == WheelItem.KindSpaceUrl) hoverUrl = i;
                        }
                        if (hoverPlaced < 0) hoverPlaced = Math.Min(pinCount, layout.Items.Count - 1);
                        Console.WriteLine("space layout rings=" + layout.RingCount + " shown=" + layout.Items.Count + " hoverWindow=" + hoverPlaced + " name=" + page.Items[layout.Items[hoverPlaced].ItemIndex].Name + " hoverUrl=" + hoverUrl + (hoverUrl >= 0 ? " name=" + page.Items[layout.Items[hoverUrl].ItemIndex].Name : ""));

                        float[] reveal = new float[] { 0.04f, 0.11f, 0.19f, 0.28f, 0.38f, 0.49f, 0.60f, 0.72f, 0.84f, 0.93f, 1.0f };
                        for (int i = 0; i < reveal.Length; i++)
                        {
                            bool animating = reveal[i] < 1f;
                            SetField(form, "_animating", animating);
                            SetField(form, "_animT", reveal[i]);
                            Render(form, gif, 30);
                        }
                        SetField(form, "_animating", false);
                        SetField(form, "_animT", 1f);
                        Render(form, gif, 480);

                        float[] fade = new float[] { 0.12f, 0.24f, 0.36f, 0.48f, 0.62f, 0.76f, 0.90f, 1.0f };
                        // First show the website hover (browser hint), then the window hover
                        // with its close button, so both faces of the space wheel are covered.
                        if (hoverUrl >= 0)
                        {
                            SetField(form, "_hoverOutIndex", -1);
                            SetField(form, "_hoverOutProgress", 0f);
                            for (int i = 0; i < fade.Length; i++)
                            {
                                SetField(form, "_hoverIndex", hoverUrl);
                                SetField(form, "_hoverProgress", EaseOut(fade[i]));
                                SetField(form, "_closeHot", false);
                                Render(form, gif, 20);
                            }
                            Render(form, gif, 1550);
                            for (int i = 0; i < fade.Length; i++)
                            {
                                SetField(form, "_hoverIndex", -1);
                                SetField(form, "_hoverOutIndex", hoverUrl);
                                SetField(form, "_hoverOutProgress", 1f - EaseOut(fade[i]));
                                SetField(form, "_hoverProgress", 0f);
                                Render(form, gif, 20);
                            }
                            SetField(form, "_hoverOutIndex", -1);
                            SetField(form, "_hoverOutProgress", 0f);
                            Render(form, gif, 180);
                        }
                        for (int i = 0; i < fade.Length; i++)
                        {
                            SetField(form, "_hoverIndex", hoverPlaced);
                            SetField(form, "_hoverProgress", EaseOut(fade[i]));
                            SetField(form, "_hoverOutIndex", -1);
                            SetField(form, "_hoverOutProgress", 0f);
                            SetField(form, "_closeHot", false);
                            Render(form, gif, 20);
                        }
                        Render(form, gif, 950);
                        SetField(form, "_closeHot", true);
                        Render(form, gif, 850);
                        SetField(form, "_closeHot", false);
                        for (int i = 0; i < fade.Length; i++)
                        {
                            SetField(form, "_hoverIndex", -1);
                            SetField(form, "_hoverOutIndex", hoverPlaced);
                            SetField(form, "_hoverOutProgress", 1f - EaseOut(fade[i]));
                            SetField(form, "_hoverProgress", 0f);
                            Render(form, gif, 20);
                        }
                        SetField(form, "_hoverOutIndex", -1);
                        SetField(form, "_hoverOutProgress", 0f);
                        Render(form, gif, 520);
                    }
                }
                finally { page.Dispose(); }
            }
            finally
            {
                WheelSpaceBuilder.TestWindows = oldWindows;
                SpacePins.OverrideFile = oldOverride;
            }
        }

        private static void WheelEffects(string gif)
        {
            float cx = W * 0.5f, cy = H * 0.5f;
            WheelGeometry geometry = new WheelGeometry(W, H, Dpi, cx, cy);
            FolderCatalog catalog = FolderCatalog.Load(Path.GetFullPath(Path.Combine("tests", "fixtures", "small9")));
            catalog.PageCapacity = WheelLayout.ComputePageCapacity(W, H, Dpi, cx, cy);
            LoadedPage page = IconExtractor.LoadPage(catalog, 0, geometry, true);
            try
            {
                using (WheelForm form = NewForm("素材", cx, cy))
                {
                    form.SetPageData(catalog, page, 0, false);
                    SetField(form, "_animating", false);
                    SetField(form, "_animT", 1f);

                    // Showcase four of the eight built-in animated effects. These
                    // are the GDI+ based ones, whose soft colours reproduce
                    // faithfully in an off-screen frame on every Windows version.
                    string[] ids = new string[] { "stars", "ripples", "grid", "rain" };
                    for (int e = 0; e < ids.Length; e++)
                    {
                        form.SetBackdropEffect(ids[e]);
                        double span = ids[e] == "rain" ? 1.2 : 1.5;
                        int count = 16;
                        for (int i = 0; i < count; i++)
                        {
                            double t = span * i / (double)(count - 1);
                            if (i == 0) t = 0.001;
                            SetField(form, "_effectSeconds", t);
                            Render(form, gif, ids[e] == "rain" ? 80 : 100);
                        }
                    }
                    form.SetBackdropEffect("gradient");
                }
            }
            finally { page.Dispose(); }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.Error.WriteLine("usage: DemoGifFrames.exe <frame-output-directory> [wheel|space|effects|all]");
                return 2;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _out = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(_out);
            string only = args.Length > 1 ? args[1] : "all";
            try
            {
                if (only == "all" || only == "wheel") WheelHero("wheel-hero");
                if (only == "all" || only == "space") WheelSpace("wheel-space");
                if (only == "all" || only == "effects") WheelEffects("backdrop-effects");
                File.WriteAllText(Path.Combine(_out, "manifest_" + only + ".tsv"), Manifest.ToString(), new UTF8Encoding(false));
                Console.WriteLine("frames written to " + _out + " (" + _serial + " total)");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }
    }
}
