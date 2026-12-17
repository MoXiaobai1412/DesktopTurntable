using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using DesktopTurntable;

internal static class LoadProbe
{
    private static int Main(string[] args)
    {
        string many = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "tests", "fixtures", "many"));
        FolderCatalog c = FolderCatalog.Load(many);
        WheelGeometry geometry = new WheelGeometry(2560, 1600, 1.5f, 1280f, 800f);
        c.PageCapacity = geometry.PageCapacity;
        Console.WriteLine("catalog: " + c.TotalCount + " items, cap " + c.PageCapacity + ", " + c.PageCount + " pages");
        LoadOnThread(c, "background-thread", false);
        LoadOnThread(c, "background-thread-2", false);
        LoadOnThread(c, "sta-thread", true);
        return 0;
    }

    private static void LoadOnThread(FolderCatalog c, string label, bool sta)
    {
        ManualResetEvent done = new ManualResetEvent(false);
        Thread t = new Thread((ThreadStart)delegate
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                LoadedPage page = IconExtractor.LoadPage(c, 0, new WheelGeometry(2560, 1600, 1.5f, 1280f, 800f), true);
                int icons = 0;
                foreach (WheelItem it in page.Items) if (it.Icon != null) icons++;
                Console.WriteLine(label + ": " + page.Items.Count + " items, " + icons + " icons, " + sw.ElapsedMilliseconds + "ms, folderIcon=" + (page.FolderIcon != null));
            }
            catch (Exception ex)
            {
                Console.WriteLine(label + ": FAILED " + sw.ElapsedMilliseconds + "ms " + ex);
            }
            finally { done.Set(); }
        });
        if (sta) t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        if (!done.WaitOne(30000)) Console.WriteLine(label + ": timeout");
    }
}
