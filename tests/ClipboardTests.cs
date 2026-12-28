using DesktopTurntable;
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

class ClipboardTests
{
    static ClipboardResidentPlugin plugin = new ClipboardResidentPlugin();
    static object Decode(DataObject data)
    {
        Type listener = plugin.GetType().GetNestedType("Listener", BindingFlags.NonPublic);
        return listener.GetMethod("Decode", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[]{data});
    }
    static void Remember(object clip)
    {
        plugin.GetType().GetMethod("Remember", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(plugin, new object[]{clip});
    }
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }
    [STAThread] static int Main()
    {
        string config = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")+".xml");
        WheelPluginSettings.StoragePathOverride = config;
        try
        {
            var text = new DataObject(DataFormats.UnicodeText, "模拟文字");
            for (int i=0;i<53;i++) Remember(Decode(text));
            var items=plugin.Expand(null);
            Check(items.Count==49, "48 record limit");
            string error;
            Check(items[0].Title=="清空剪贴板" && items[0].AlwaysShowTitle,"clear action first");
            using (var trash=SvgRenderer.Render(items[0].IconSvg,64,out error))
                Check(trash!=null && trash.GetPixel(10,32).R>180 && trash.GetPixel(10,32).G<80,"red trash icon renders");
            using (var icon=SvgRenderer.Render(items[1].IconSvg,64,out error)) Check(icon!=null,"text icon renders");
            Check(System.Text.RegularExpressions.Regex.IsMatch(items[1].Title,@"^\d\d:\d\d:\d\d$"),"timestamp");
            object old = items[18].Data;
            Remember(old);
            Check(plugin.Expand(null)[1].Data==old && plugin.Expand(null).Count==49,"reuse promotes without duplicate");
            WheelPluginSettings.SetValue(plugin.Id,"limit","6");
            Check(plugin.Expand(null).Count==7,"smaller limit");
            string[] paths={"report.wps","slides.pptx","paper.pdf","book.xlsx","doc.docx"};
            object file=Decode(new DataObject(DataFormats.FileDrop,paths));
            Remember(file);
            var split=plugin.Expand(null);
            Check(split.Count==7,"five copied files become five entries");
            for(int k=0;k<paths.Length;k++)
            {
                var entry=split[k+1];
                var entryPaths=(string[])entry.FilePaths;
                Check(entry.IconPath==paths[k] && entryPaths.Length==1 && entryPaths[0]==paths[k],"each copied file has its own icon and path "+k);
                Check(entry.Title==paths[k],"each copied file shows its own name "+k);
            }
            Check(split[1].Data!=split[2].Data && split[2].Data!=split[3].Data,"each copied file has an independent record");
            using (Bitmap b=new Bitmap(16,16))
            {
                var image=Decode(new DataObject(DataFormats.Bitmap,b));
                byte[] png=(byte[])image.GetType().GetField("Png").GetValue(image);
                Check(png[0]==137 && png[1]==80,"bitmap to PNG");
            }
            text.SetData("CanIncludeInClipboardHistory",false,new MemoryStream(new byte[4]));
            Check(Decode(text)==null,"history exclusion");
            plugin.StopResident();
            Check(plugin.Expand(null)[0].Title=="清空剪贴板" && plugin.Expand(null).Count==1,"stop clears all records");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally {File.Delete(config);}
    }
}
