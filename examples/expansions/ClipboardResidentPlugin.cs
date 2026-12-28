using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    public sealed class ClipboardResidentPlugin : WheelResidentPlugin
    {
        private static readonly object ClearAction = new object();
        private const string TrashIcon = "<svg viewBox='0 0 64 64'><rect width='64' height='64' rx='14' fill='#dc2626'/><path fill='#fff' d='M24 9H40V14H53V20H11V14H24ZM16 24H48L45 54H19Z'/><path fill='#dc2626' d='M24 29H28V48H24ZM36 29H40V48H36Z'/></svg>";
        private const string TextIcon = "<svg viewBox='0 0 64 64'><rect width='64' height='64' rx='13' fill='#2563eb'/><path fill='#fff' d='M12 13H52V22H37V52H27V22H12Z'/></svg>";
        private const string ImageIcon = "<svg viewBox='0 0 64 64'><rect width='64' height='64' rx='13' fill='#078567'/><circle cx='44' cy='19' r='6' fill='#ffe97a'/><path fill='#fff' d='M6 51L23 21L37 40L45 30L58 51Z'/></svg>";
        public override bool RetainOnReload { get { return true; } }
        public override string Id { get { return "clipboard-history"; } }
        public override string DisplayName { get { return "剪贴板"; } }
        public override string IconSvg { get { return "<svg viewBox='0 0 64 64'><rect width='64' height='64' rx='14' fill='#087ac7'/><rect x='14' y='13' width='36' height='42' rx='5' fill='#fff'/><rect x='22' y='7' width='20' height='12' rx='4' fill='#9be4ff'/><path fill='#087ac7' d='M21 27H43V31H21ZM21 36H43V40H21ZM21 45H35V49H21Z'/></svg>"; } }

        public override IList<WheelPluginParameter> GetParameters()
        {
            return new [] { new WheelPluginParameter { Key="limit", Label="记录上限", Required=true,
                DefaultValue="48", Minimum=6, Maximum=48, MaxLength=8,
                Description="6～48 条，仅保存在内存。文件记录依赖原路径，停用或退出即清除。" } };
        }

        private sealed class Clip
        {
            public string Text;
            public string[] Paths;
            public byte[] Png;
            public DateTime Time;
        }

        private readonly List<Clip> history = new List<Clip>();
        private volatile Listener listener;
        private volatile bool stopped;
        private int generation;

        public override void ParametersChanged() { lock (history) Trim(); }

        private void Trim()
        {
            int limit;
            if (!int.TryParse(GetParameterValue("limit"), out limit)) limit = 48;
            limit = Math.Max(6, Math.Min(48, limit));
            if (history.Count > limit) history.RemoveRange(limit, history.Count - limit);
        }

        private void Remember(Clip clip)
        {
            if (clip == null || stopped) return;
            // A FileDrop clipboard payload can contain many files. Keep each file as its own
            // history entry so its own icon, label, quick grab and restore action stay separate.
            string[] batch = clip.Paths;
            if (batch != null && batch.Length > 1)
            {
                string[] copy = (string[])batch.Clone();
                for (int i = copy.Length - 1; i >= 0; i--)
                {
                    if (string.IsNullOrWhiteSpace(copy[i])) continue;
                    Remember(new Clip { Paths = new string[] { copy[i] }, Time = clip.Time });
                }
                return;
            }
            lock (history)
            {
                if (stopped) return;
                history.Remove(clip);
                clip.Time = DateTime.Now;
                history.Insert(0, clip);
                Trim();
            }
        }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            var list = new List<WheelExpansionItem>();
            list.Add(new WheelExpansionItem { Title="清空剪贴板", IconSvg=TrashIcon, Data=ClearAction, AlwaysShowTitle=true });
            lock (history)
            {
                Trim();
                foreach (Clip c in history)
                {
                    string title = c.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                    if (c.Paths != null && c.Paths.Length > 0)
                    {
                        string fileName = Path.GetFileName(c.Paths[0]);
                        if (!string.IsNullOrWhiteSpace(fileName)) title = fileName;
                    }
                    var item = new WheelExpansionItem { Title=title, Data=c, AlwaysShowTitle=true };
                    if (c.Paths != null)
                    {
                        item.IconPath = c.Paths[0];
                        item.FilePaths = (string[])c.Paths.Clone();
                    }
                    else item.IconSvg = c.Text != null ? TextIcon : ImageIcon;
                    list.Add(item);
                }
            }
            return list;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            Clip clip = item == null ? null : item.Data as Clip;
            Listener target = listener;
            bool clear = item != null && ReferenceEquals(item.Data, ClearAction);
            if ((!clear && clip == null) || target == null || stopped) return;
            try { target.BeginInvoke(new Action(delegate { if (clear) target.ClearClipboard(); else target.Restore(clip); })); }
            catch (InvalidOperationException) { }
        }

        public override void StartResident()
        {
            stopped = false;
            int session = Interlocked.Increment(ref generation);
            Thread thread = new Thread(delegate()
            {
                try
                {
                    using (var window = new Listener(this))
                    {
                        lock (history)
                        {
                            if (stopped || session != generation) return;
                            listener = window;
                        }
                        Application.Run();
                    }
                }
                catch (Exception) { if (!stopped) MessageBox.Show("剪贴板监听启动失败，请重新启用插件。", "剪贴板"); }
                finally { lock (history) if (session == generation) listener = null; }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public override void StopResident()
        {
            Listener target;
            lock (history)
            {
                stopped = true;
                Interlocked.Increment(ref generation);
                target = listener;
                listener = null;
                if (target != null) target.Cancelled = true;
                history.Clear();
            }
            if (target != null)
                try { target.BeginInvoke(new Action(Application.ExitThread)); } catch (InvalidOperationException) { }
        }

        private sealed class Listener : Control
        {
            [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
            [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
            [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
            private readonly ClipboardResidentPlugin owner;
            private readonly System.Windows.Forms.Timer retry = new System.Windows.Forms.Timer();
            public volatile bool Cancelled;
            private uint seen;
            private int attempts;

            public Listener(ClipboardResidentPlugin plugin)
            {
                owner = plugin;
                retry.Interval = 60;
                retry.Tick += delegate { retry.Stop(); Read(); };
                seen = GetClipboardSequenceNumber();
                if (!AddClipboardFormatListener(Handle)) throw new InvalidOperationException();
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (IsHandleCreated) RemoveClipboardFormatListener(Handle);
                    retry.Dispose();
                }
                base.Dispose(disposing);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x031D && !Cancelled && !owner.stopped)
                {
                    attempts = 0;
                    BeginInvoke(new Action(Read));
                }
                base.WndProc(ref m);
            }

            private void Read()
            {
                uint seq = GetClipboardSequenceNumber();
                if (Cancelled || owner.stopped || seq == seen) return;
                try
                {
                    IDataObject data = Clipboard.GetDataObject();
                    if (data == null) return;
                    Clip clip = Decode(data);
                    if (seq != GetClipboardSequenceNumber()) { FailOrRetry(); return; }
                    seen = seq;
                    lock (owner.history) if (!Cancelled && clip != null) owner.Remember(clip);
                }
                catch (Exception) { FailOrRetry(); }
            }

            private void FailOrRetry()
            {
                if (!owner.stopped && ++attempts <= 5) retry.Start();
            }

            private static Clip Decode(IDataObject data)
            {
                if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing", false)) return null;
                const string flag = "CanIncludeInClipboardHistory";
                if (data.GetDataPresent(flag, false))
                {
                    object value = data.GetData(flag, false);
                    MemoryStream bytes = value as MemoryStream;
                    if (bytes != null) { if (bytes.Length < 4 || BitConverter.ToInt32(bytes.ToArray(), 0) == 0) return null; }
                    else if (!(value is int) || (int)value == 0) return null;
                }
                string[] paths = data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length > 0) return new Clip { Paths=paths };
                string text = data.GetData(DataFormats.UnicodeText) as string ?? data.GetData(DataFormats.Text) as string;
                if (!string.IsNullOrEmpty(text)) return new Clip { Text=text };
                if (data.GetDataPresent("PNG", false))
                {
                    MemoryStream png = data.GetData("PNG", false) as MemoryStream;
                    if (png != null && png.Length > 0) return new Clip { Png=png.ToArray() };
                }
                using (Image image = data.GetData(DataFormats.Bitmap) as Image)
                using (MemoryStream buffer = new MemoryStream())
                {
                    if (image == null) return null;
                    image.Save(buffer, ImageFormat.Png);
                    return new Clip { Png=buffer.ToArray() };
                }
            }

            public void ClearClipboard()
            {
                if (Cancelled || owner.stopped) return;
                retry.Stop();
                lock (owner.history) owner.history.Clear();
                try
                {
                    Clipboard.Clear();
                    seen = GetClipboardSequenceNumber();
                }
                catch (ExternalException)
                {
                    MessageBox.Show("插件记录已清空。系统剪贴板正被占用，请稍后再试。", "剪贴板");
                }
            }

            public void Restore(Clip clip)
            {
                if (Cancelled || owner.stopped) return;
                lock (owner.history) if (!owner.history.Contains(clip)) return;
                try
                {
                    if (clip.Paths != null)
                    {
                        var files = new StringCollection();
                        foreach (string path in clip.Paths)
                        {
                            if (!File.Exists(path) && !Directory.Exists(path))
                            {
                                MessageBox.Show("原文件已移动、删除或暂时无法访问，未更改剪贴板。", "剪贴板");
                                return;
                            }
                            files.Add(path);
                        }
                        Clipboard.SetFileDropList(files);
                    }
                    else if (clip.Text != null) Clipboard.SetText(clip.Text);
                    else using (MemoryStream stream = new MemoryStream(clip.Png))
                         using (Bitmap bitmap = new Bitmap(stream)) Clipboard.SetImage(bitmap);
                    seen = GetClipboardSequenceNumber();
                    lock (owner.history) if (!Cancelled) owner.Remember(clip);
                }
                catch (Exception) { MessageBox.Show("无法写入剪贴板，请重试。", "剪贴板"); }
            }
        }
    }
}
