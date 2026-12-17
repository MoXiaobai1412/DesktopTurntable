using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using DesktopTurntable;

internal static class TestTool
{
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, int data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Native.POINT p);

    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint MOUSEEVENTF_HWHEEL = 0x01000;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private static int Parse(string s)
    {
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToInt32(s.Substring(2), 16);
        return int.Parse(s);
    }

    private static int Main(string[] args)
    {
        SetProcessDPIAware();
        if (args.Length == 0) { Console.WriteLine("usage: items|move|down|up|rclick|wheel|keydown|keyup|tap|wind|shot|pos"); return 2; }
        string cmd = args[0];
        try
        {
            if (cmd == "items") return ListItems(args.Length > 1 ? args[1] : null);
            if (cmd == "hit")
            {
                int hx = Parse(args[1]), hy = Parse(args[2]);
                IntPtr hlv = DesktopListView.Find();
                Native.POINT hp = new Native.POINT(hx, hy);
                IntPtr w = Native.WindowFromPoint(hp);
                Console.WriteLine("lv=0x" + hlv.ToInt64().ToString("X") + " wfp=0x" + w.ToInt64().ToString("X") + " onDesktop=" + DesktopListView.IsPointOnDesktop(hlv, hp));
                string f;
                bool ok = DesktopListView.TryGetFolderAtPoint(hp, out f);
                Console.WriteLine("ok=" + ok + " folder=" + f + " lastError=" + DesktopListView.LastError);

                uint dpid;
                Native.GetWindowThreadProcessId(hlv, out dpid);
                IntPtr dp = Native.OpenProcess(0x438, false, dpid);
                IntPtr dm = Native.VirtualAllocEx(dp, IntPtr.Zero, new UIntPtr(16384), Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                Native.RECT dwr;
                Native.GetWindowRect(hlv, out dwr);
                Native.LVHITTESTINFO hi = new Native.LVHITTESTINFO();
                hi.x = hx - dwr.Left;
                hi.y = hy - dwr.Top;
                hi.iItem = -1;
                WriteRemote(dp, dm, ToBytes(hi));
                IntPtr hres = Native.SendMessage(hlv, Native.LVM_HITTEST, IntPtr.Zero, dm);
                hi = (Native.LVHITTESTINFO)FromBytes(ReadRemote(dp, dm, Marshal.SizeOf(typeof(Native.LVHITTESTINFO))), typeof(Native.LVHITTESTINFO));
                Console.WriteLine("hittest ret=" + hres.ToInt32() + " iItem=" + hi.iItem + " flags=" + hi.flags + " x=" + hi.x + " y=" + hi.y);
                int di = hres.ToInt32() >= 0 ? hres.ToInt32() : hi.iItem;
                if (di >= 0)
                {
                    Native.LVITEMW li = new Native.LVITEMW();
                    li.mask = Native.LVIF_TEXT;
                    li.iItem = di;
                    li.iSubItem = 0;
                    li.pszText = new IntPtr(dm.ToInt64() + 8192);
                    li.cchTextMax = 512;
                    WriteRemote(dp, li.pszText, new byte[1024]);
                    WriteRemote(dp, dm, ToBytes(li));
                    Native.SendMessage(hlv, Native.LVM_GETITEMTEXTW, new IntPtr(di), dm);
                    byte[] tb = ReadRemote(dp, li.pszText, 1024);
                    int tl = 0;
                    while (tl + 1 < tb.Length && (tb[tl] != 0 || tb[tl + 1] != 0)) tl += 2;
                    string dname = Encoding.Unicode.GetString(tb, 0, tl);
                    Console.WriteLine("hittest text=[" + dname + "] len=" + dname.Length);
                    string rf;
                    bool rok = DesktopListView.TryResolveDesktopFolder(dname, out rf);
                    Console.WriteLine("resolve ok=" + rok + " path=" + rf);
                }
                Native.VirtualFreeEx(dp, dm, UIntPtr.Zero, Native.MEM_RELEASE);
                Native.CloseHandle(dp);
                return 0;
            }
            if (cmd == "move") { Console.WriteLine(SetCursorPos(Parse(args[1]), Parse(args[2]))); return 0; }
            if (cmd == "pos") { Native.POINT p; GetCursorPos(out p); Console.WriteLine(p.X + "," + p.Y); return 0; }
            if (cmd == "down") { mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero); return 0; }
            if (cmd == "up") { mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero); return 0; }
            if (cmd == "rclick") { mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero); mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero); return 0; }
            if (cmd == "wheel") { mouse_event(MOUSEEVENTF_WHEEL, 0, 0, Parse(args[1]), UIntPtr.Zero); return 0; }
            if (cmd == "hwheel") { mouse_event(MOUSEEVENTF_HWHEEL, 0, 0, Parse(args[1]), UIntPtr.Zero); return 0; }
            if (cmd == "keydown") { keybd_event((byte)Parse(args[1]), 0, 0, UIntPtr.Zero); return 0; }
            if (cmd == "keyup") { keybd_event((byte)Parse(args[1]), 0, KEYEVENTF_KEYUP, UIntPtr.Zero); return 0; }
            if (cmd == "tap") { byte vk = (byte)Parse(args[1]); keybd_event(vk, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(40); keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero); return 0; }
            if (cmd == "wind")
            {
                keybd_event(0x5B, 0, 0, UIntPtr.Zero);
                System.Threading.Thread.Sleep(30);
                keybd_event(0x44, 0, 0, UIntPtr.Zero);
                System.Threading.Thread.Sleep(30);
                keybd_event(0x44, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(0x5B, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                return 0;
            }
            if (cmd == "shot")
            {
                int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
                Console.WriteLine("virtual=" + vx + "," + vy + "," + vw + "," + vh);
                using (Bitmap bmp = new Bitmap(vw, vh, PixelFormat.Format24bppRgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(vx, vy, 0, 0, new Size(vw, vh), CopyPixelOperation.SourceCopy);
                    bmp.Save(args[1], ImageFormat.Png);
                }
                return 0;
            }
            Console.WriteLine("unknown command " + cmd);
            return 2;
        }
        catch (Exception ex)
        {
            Console.WriteLine("ERROR " + ex.Message);
            return 1;
        }
    }

    private static byte[] ToBytes(object value)
    {
        int size = Marshal.SizeOf(value);
        byte[] b = new byte[size];
        IntPtr p = Marshal.AllocHGlobal(size);
        try { Marshal.StructureToPtr(value, p, false); Marshal.Copy(p, b, 0, size); }
        finally { Marshal.FreeHGlobal(p); }
        return b;
    }

    private static object FromBytes(byte[] b, Type type)
    {
        IntPtr p = Marshal.AllocHGlobal(b.Length);
        try { Marshal.Copy(b, 0, p, b.Length); return Marshal.PtrToStructure(p, type); }
        finally { Marshal.FreeHGlobal(p); }
    }

    private static void WriteRemote(IntPtr process, IntPtr addr, byte[] data)
    {
        UIntPtr n;
        if (!Native.WriteProcessMemoryBytes(process, addr, data, new UIntPtr((uint)data.Length), out n))
            throw new Exception("WriteProcessMemory failed: " + Marshal.GetLastWin32Error());
    }

    private static byte[] ReadRemote(IntPtr process, IntPtr addr, int length)
    {
        byte[] b = new byte[length];
        UIntPtr n;
        if (!Native.ReadProcessMemoryBytes(process, addr, b, new UIntPtr((uint)length), out n))
            throw new Exception("ReadProcessMemory failed: " + Marshal.GetLastWin32Error());
        return b;
    }

    private static int ListItems(string filter)
    {
        IntPtr lv = DesktopListView.Find();
        Console.WriteLine("lv=0x" + lv.ToInt64().ToString("X"));
        if (lv == IntPtr.Zero) return 1;
        uint pid;
        Native.GetWindowThreadProcessId(lv, out pid);
        IntPtr process = Native.OpenProcess(0x438, false, pid);
        if (process == IntPtr.Zero) { Console.WriteLine("OpenProcess failed"); return 1; }
        IntPtr mem = Native.VirtualAllocEx(process, IntPtr.Zero, new UIntPtr(16384), Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
        if (mem == IntPtr.Zero) { Console.WriteLine("VirtualAllocEx failed"); Native.CloseHandle(process); return 1; }
        try
        {
            Native.RECT wr;
            Native.GetWindowRect(lv, out wr);
            int count = Native.SendMessage(lv, 0x1004, IntPtr.Zero, IntPtr.Zero).ToInt32();
            Console.WriteLine("count=" + count + " lvRect=" + wr.Left + "," + wr.Top + "," + wr.Right + "," + wr.Bottom);
            Console.OutputEncoding = Encoding.UTF8;
            int rectSize = Marshal.SizeOf(typeof(Native.RECT));
            for (int i = 0; i < count; i++)
            {
                WriteRemote(process, mem, ToBytes(new Native.RECT()));
                Native.SendMessage(lv, 0x100E, new IntPtr(i), mem);
                Native.RECT bounds = (Native.RECT)FromBytes(ReadRemote(process, mem, rectSize), typeof(Native.RECT));

                Native.RECT iconReq = new Native.RECT();
                iconReq.Left = 1;
                WriteRemote(process, mem, ToBytes(iconReq));
                Native.SendMessage(lv, 0x100E, new IntPtr(i), mem);
                Native.RECT ic = (Native.RECT)FromBytes(ReadRemote(process, mem, rectSize), typeof(Native.RECT));

                Native.LVITEMW item = new Native.LVITEMW();
                item.mask = Native.LVIF_TEXT;
                item.iItem = i;
                item.iSubItem = 0;
                item.pszText = new IntPtr(mem.ToInt64() + 8192);
                item.cchTextMax = 512;
                WriteRemote(process, item.pszText, new byte[1024]);
                WriteRemote(process, mem, ToBytes(item));
                Native.SendMessage(lv, Native.LVM_GETITEMTEXTW, new IntPtr(i), mem);
                byte[] buf = ReadRemote(process, item.pszText, 1024);
                int len = 0;
                while (len + 1 < buf.Length && (buf[len] != 0 || buf[len + 1] != 0)) len += 2;
                string name = Encoding.Unicode.GetString(buf, 0, len);
                if (filter != null && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                int cx = wr.Left + ic.Left + (ic.Right - ic.Left) / 2;
                int cy = wr.Top + ic.Top + (ic.Bottom - ic.Top) / 2;
                string folder;
                bool isFolder = DesktopListView.TryGetFolderAtPoint(new Native.POINT(cx, cy), out folder);
                Console.WriteLine(i + " | " + name + " | icon=" + cx + "," + cy + " | iconRect=" + (wr.Left + ic.Left) + "," + (wr.Top + ic.Top) + "," + (wr.Left + ic.Right) + "," + (wr.Top + ic.Bottom) + " | bounds=" + (wr.Left + bounds.Left) + "," + (wr.Top + bounds.Top) + "," + (wr.Left + bounds.Right) + "," + (wr.Top + bounds.Bottom) + " | folder=" + (isFolder ? folder : ""));
            }
        }
        finally
        {
            Native.VirtualFreeEx(process, mem, UIntPtr.Zero, Native.MEM_RELEASE);
            Native.CloseHandle(process);
        }
        return 0;
    }
}
