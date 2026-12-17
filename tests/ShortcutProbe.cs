using System;
using System.IO;
using DesktopTurntable;
static class P {
    [STAThread]
    static int Main() {
        foreach (string n in new string[] { "作业", "projects", "tools", "搞钱 - 快捷方式", "简历 - 快捷方式", "记录 - 快捷方式", "chrome", "小说", "需求文档", "不存在的名字" }) {
            string f;
            bool ok = DesktopListView.TryResolveDesktopFolder(n, out f);
            Console.WriteLine(n + " => " + ok + " " + f);
        }
        string[] files = Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "*.lnk");
        int okc = 0, failc = 0;
        foreach (string file in files) {
            string t = ShortcutResolver.ResolveFolder(file);
            if (t != null) { okc++; Console.WriteLine("LNK " + Path.GetFileName(file) + " => " + t); } else failc++;
        }
        Console.WriteLine("lnk resolvable=" + okc + " not-expandable=" + failc);
        return 0;
    }
}