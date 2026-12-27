using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Win32 helpers for the self-contained screenshot / recording plugin. All captures are
    /// made by this process (GDI BitBlt for the display, PrintWindow for a single window);
    /// no Snipping Tool, UIAutomation or external encoder is involved.
    /// </summary>
    internal static class ScreenCaptureNative
    {
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const long WS_VISIBLE = 0x10000000L;
        private const long WS_EX_TOOLWINDOW = 0x00000080L;
        private const long WS_EX_APPWINDOW = 0x00040000L;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;
        private const uint PW_RENDERFULLCONTENT = 2;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
        private const int CURSOR_SHOWING = 1;
        private const uint DI_NORMAL = 3;

        private static readonly string[] ShellClasses = new string[]
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "TaskListThumbnailWnd", "ForegroundStaging", "MultitaskingViewFrame",
            "NotifyIconOverflowWindow", "Windows.UI.Core.CoreWindow"
        };

        [StructLayout(LayoutKind.Sequential)]
        internal struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CursorInfo
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public NativePoint ptScreenPos;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo
        {
            [MarshalAs(UnmanagedType.Bool)]
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder buffer, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder buffer, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern IntPtr GetWindowLongPtr32(IntPtr hWnd, int index);

        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        private static extern int DwmGetWindowAttributeRect(IntPtr hWnd, int attribute, out NativeRect value, int size);

        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        private static extern int DwmGetWindowAttributeInt(IntPtr hWnd, int attribute, out int value, int size);

        [DllImport("user32.dll")]
        internal static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

        [DllImport("user32.dll")]
        private static extern bool GetCursorInfo(ref CursorInfo info);

        [DllImport("user32.dll")]
        private static extern bool GetIconInfo(IntPtr hIcon, out IconInfo info);

        [DllImport("user32.dll")]
        private static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int width, int height, int step, IntPtr hbr, uint flags);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        internal static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        internal static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height,
            IntPtr hdcSrc, int xSrc, int ySrc, uint rasterOp);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int index);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        private static IntPtr GetWindowLongPtr(IntPtr hWnd, int index)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, index) : GetWindowLongPtr32(hWnd, index);
        }

        internal static string GetWindowTitle(IntPtr hWnd)
        {
            try
            {
                int len = GetWindowTextLength(hWnd);
                if (len <= 0) len = 512;
                StringBuilder sb = new StringBuilder(Math.Max(256, len + 2));
                GetWindowText(hWnd, sb, sb.Capacity);
                return sb.ToString();
            }
            catch (Exception) { return ""; }
        }

        private static string GetWindowClass(IntPtr hWnd)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int n = GetClassName(hWnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : "";
            }
            catch (Exception) { return ""; }
        }

        /// <summary>Visible (DWM extended frame) bounds of a top-level window, in screen pixels.</summary>
        internal static Rectangle GetWindowBounds(IntPtr hWnd)
        {
            NativeRect r;
            if (DwmGetWindowAttributeRect(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(NativeRect))) == 0)
            {
                int w = r.Right - r.Left;
                int h = r.Bottom - r.Top;
                if (w > 0 && h > 0) return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            }
            if (GetWindowRect(hWnd, out r))
                return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return Rectangle.Empty;
        }

        /// <summary>True when hWnd belongs to this process, is visible and carries the given title.</summary>
        internal static bool HasVisibleOwnWindowWithTitle(string title)
        {
            bool found = false;
            uint self = (uint)Process.GetCurrentProcess().Id;
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (!IsWindowVisible(h)) return true;
                        uint pid;
                        GetWindowThreadProcessId(h, out pid);
                        if (pid != self) return true;
                        if (string.Equals(GetWindowTitle(h), title, StringComparison.Ordinal))
                        {
                            found = true;
                            return false;
                        }
                    }
                    catch (Exception) { }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception) { }
            return found;
        }

        /// <summary>Waits for the wheel's closing fade so it is not baked into the first frame.</summary>
        internal static void WaitForWheelToClose(int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            // WheelController.Activate is queued after the close gesture has started the fade.
            Thread.Sleep(65);
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (!HasVisibleOwnWindowWithTitle("DesktopTurntable Overlay")) break;
                Thread.Sleep(45);
            }
            // A tiny settle period lets DWM present the desktop without the faded window.
            Thread.Sleep(55);
        }

        private static bool IsCandidateWindow(IntPtr hWnd, int ownPid)
        {
            if (hWnd == IntPtr.Zero || !IsWindowVisible(hWnd) || IsIconic(hWnd)) return false;
            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            if (pid == (uint)ownPid) return false;

            long style = GetWindowLongPtr(hWnd, GWL_STYLE).ToInt64();
            if ((style & WS_VISIBLE) == 0) return false;
            long ex = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
            if ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0) return false;

            string cls = GetWindowClass(hWnd);
            for (int i = 0; i < ShellClasses.Length; i++)
                if (string.Equals(cls, ShellClasses[i], StringComparison.OrdinalIgnoreCase)) return false;

            int cloaked;
            if (DwmGetWindowAttributeInt(hWnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

            string title = GetWindowTitle(hWnd).Trim();
            if (title.Length == 0) return false;

            Rectangle b = GetWindowBounds(hWnd);
            if (b.Width < 24 || b.Height < 24) return false;
            if (!b.IntersectsWith(SystemInformation.VirtualScreen)) return false;
            return true;
        }

        /// <summary>
        /// Returns the topmost visible application window under a screen point, or IntPtr.Zero.
        /// Our own overlay windows are deliberately ignored so the original window stays pickable.
        /// </summary>
        internal static IntPtr FindWindowAt(Point screenPoint)
        {
            IntPtr result = IntPtr.Zero;
            int ownPid = Process.GetCurrentProcess().Id;
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (!IsCandidateWindow(h, ownPid)) return true;
                        Rectangle b = GetWindowBounds(h);
                        if (b.Contains(screenPoint))
                        {
                            result = h;
                            return false;
                        }
                    }
                    catch (Exception) { }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception) { }
            return result;
        }

        internal static bool IsWindowUsable(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd) || !IsWindowVisible(hWnd)) return false;
            Rectangle b = GetWindowBounds(hWnd);
            return b.Width > 0 && b.Height > 0;
        }

        /// <summary>Excludes a window (the recording control bar) from desktop capture where supported.</summary>
        internal static bool TryExcludeWindowFromCapture(IntPtr hWnd)
        {
            try { return SetWindowDisplayAffinity(hWnd, WDA_EXCLUDEFROMCAPTURE); }
            catch (Exception) { return false; }
        }

        internal static bool TrySetCursorPosition(Point p)
        {
            try { return SetCursorPos(p.X, p.Y); } catch (Exception) { return false; }
        }

        internal static Point GetCursorPosition()
        {
            try
            {
                CursorInfo ci = new CursorInfo();
                ci.cbSize = Marshal.SizeOf(typeof(CursorInfo));
                if (GetCursorInfo(ref ci)) return new Point(ci.ptScreenPos.X, ci.ptScreenPos.Y);
            }
            catch (Exception) { }
            try { return Cursor.Position; } catch (Exception) { return Point.Empty; }
        }

        /// <summary>Draws the live mouse pointer into a captured bitmap at its position relative to captureRect.</summary>
        internal static void DrawCursor(Graphics g, Rectangle captureRect)
        {
            try
            {
                CursorInfo ci = new CursorInfo();
                ci.cbSize = Marshal.SizeOf(typeof(CursorInfo));
                if (!GetCursorInfo(ref ci)) return;
                if ((ci.flags & CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero) return;
                Point cursor = new Point(ci.ptScreenPos.X, ci.ptScreenPos.Y);
                if (!captureRect.Contains(cursor)) return;
                IconInfo ii;
                if (!GetIconInfo(ci.hCursor, out ii)) return;
                try
                {
                    int x = ci.ptScreenPos.X - ii.xHotspot - captureRect.Left;
                    int y = ci.ptScreenPos.Y - ii.yHotspot - captureRect.Top;
                    IntPtr hdc = g.GetHdc();
                    try { DrawIconEx(hdc, x, y, ci.hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL); }
                    finally { g.ReleaseHdc(hdc); }
                }
                finally
                {
                    if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                    if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                }
            }
            catch (Exception) { }
        }

        internal static float GetPrimaryScaleFactor()
        {
            try
            {
                IntPtr dc = GetDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) return 1f;
                try { return Math.Max(1f, GetDeviceCaps(dc, 88) / 96f); } // LOGPIXELSX
                finally { ReleaseDC(IntPtr.Zero, dc); }
            }
            catch (Exception) { return 1f; }
        }
    }

    /// <summary>Screen and window bitmap acquisition plus a small JPEG encoder helper.</summary>
    internal static class ScreenCaptureEngine
    {
        private static readonly object CodecSync = new object();
        private static ImageCodecInfo _jpegCodec;

        private static ImageCodecInfo JpegCodec
        {
            get
            {
                lock (CodecSync)
                {
                    if (_jpegCodec == null)
                    {
                        ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
                        for (int i = 0; i < codecs.Length; i++)
                        {
                            if (codecs[i].FormatID == ImageFormat.Jpeg.Guid) { _jpegCodec = codecs[i]; break; }
                        }
                    }
                    return _jpegCodec;
                }
            }
        }

        internal static Bitmap CaptureVirtualScreen()
        {
            Rectangle r = SystemInformation.VirtualScreen;
            if (r.Width <= 0 || r.Height <= 0) throw new InvalidOperationException("桌面尺寸无效，无法截图。");
            return CaptureScreenRect(r);
        }

        internal static Bitmap CaptureScreenRect(Rectangle rect)
        {
            if (rect.Width <= 0 || rect.Height <= 0) throw new ArgumentException("截图区域为空。");
            Bitmap bmp = new Bitmap(rect.Width, rect.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    // Graphics.CopyFromScreen validates its enum and rejects the combined
                    // SRCCOPY | CAPTUREBLT value that is needed to include layered windows
                    // (menus, tooltips, popups) in the shot. Call BitBlt directly instead.
                    IntPtr destDc = g.GetHdc();
                    IntPtr screenDc = IntPtr.Zero;
                    try
                    {
                        screenDc = ScreenCaptureNative.GetDC(IntPtr.Zero);
                        if (screenDc == IntPtr.Zero) throw new InvalidOperationException("无法访问桌面屏幕设备。");
                        const uint SRCCOPY_CAPTUREBLT = 0x00CC0020u | 0x40000000u;
                        if (!ScreenCaptureNative.BitBlt(destDc, 0, 0, rect.Width, rect.Height,
                            screenDc, rect.Left, rect.Top, SRCCOPY_CAPTUREBLT))
                            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "截取屏幕失败。");
                    }
                    finally
                    {
                        if (screenDc != IntPtr.Zero) ScreenCaptureNative.ReleaseDC(IntPtr.Zero, screenDc);
                        g.ReleaseHdc(destDc);
                    }
                }
                return bmp;
            }
            catch
            {
                bmp.Dispose();
                throw;
            }
        }

        /// <summary>Captures one top-level window at its full DWM frame size (including occluded pixels).</summary>
        internal static Bitmap CaptureWindow(IntPtr hWnd)
        {
            if (!ScreenCaptureNative.IsWindowUsable(hWnd))
                throw new InvalidOperationException("目标窗口已经关闭或不可见。");
            Rectangle bounds = ScreenCaptureNative.GetWindowBounds(hWnd);
            if (bounds.Width <= 0 || bounds.Height <= 0) throw new InvalidOperationException("目标窗口尺寸无效。");
            Bitmap bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            bool printed = false;
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try { printed = ScreenCaptureNative.PrintWindow(hWnd, hdc, 2); }
                    finally { g.ReleaseHdc(hdc); }
                }
                if (printed) return bmp;
                // Some windows refuse PrintWindow. Fall back to the visible part of the desktop.
                bmp.Dispose();
                Rectangle screen = SystemInformation.VirtualScreen;
                Rectangle visible = Rectangle.Intersect(bounds, screen);
                if (visible.Width <= 0 || visible.Height <= 0)
                    throw new InvalidOperationException("无法捕获该窗口（窗口不在可见桌面内）。");
                Bitmap result = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
                try
                {
                    using (Graphics rg = Graphics.FromImage(result))
                    using (Bitmap vis = CaptureScreenRect(visible))
                    {
                        rg.DrawImageUnscaled(vis, visible.Left - bounds.Left, visible.Top - bounds.Top);
                    }
                    return result;
                }
                catch { result.Dispose(); throw; }
            }
            catch
            {
                bmp.Dispose();
                throw;
            }
        }

        internal static byte[] EncodeJpeg(Bitmap bitmap, long quality)
        {
            ImageCodecInfo codec = JpegCodec;
            if (codec == null) throw new InvalidOperationException("系统中找不到 JPEG 编码器。");
            using (MemoryStream ms = new MemoryStream(65536))
            using (EncoderParameters ep = new EncoderParameters(1))
            {
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                bitmap.Save(ms, codec, ep);
                return ms.ToArray();
            }
        }

        internal static void SaveImage(Bitmap bitmap, string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg")
            {
                ImageCodecInfo codec = JpegCodec;
                if (codec == null) throw new InvalidOperationException("系统中找不到 JPEG 编码器。");
                using (EncoderParameters ep = new EncoderParameters(1))
                {
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                    bitmap.Save(path, codec, ep);
                }
            }
            else if (ext == ".bmp") bitmap.Save(path, ImageFormat.Bmp);
            else bitmap.Save(path, ImageFormat.Png);
        }

        internal static string FormatDuration(long ms)
        {
            if (ms < 0) ms = 0;
            TimeSpan t = TimeSpan.FromMilliseconds(ms);
            return t.TotalHours >= 1 ? string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                                     : string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
        }

        /// <summary>Top-center above the captured rectangle, clamped to the working area.</summary>
        internal static Point ChooseControlBarLocation(Rectangle target, int barWidth, int barHeight)
        {
            Rectangle area = Screen.FromRectangle(target).WorkingArea;
            int x = target.Left + (target.Width - barWidth) / 2;
            int maxX = area.Right - barWidth - 10;
            if (maxX < area.Left + 8) maxX = area.Left + 8;
            x = Math.Max(area.Left + 8, Math.Min(x, maxX));
            int y = target.Top - barHeight - 10;
            if (y < area.Top + 8) y = area.Top + 8;
            if (y + barHeight > area.Bottom - 8) y = Math.Max(area.Top + 8, area.Bottom - barHeight - 8);
            return new Point(x, y);
        }
    }
}
