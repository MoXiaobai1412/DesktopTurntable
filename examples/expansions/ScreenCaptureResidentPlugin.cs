using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// 截图与录制常驻插件（Windows 11，完全自研实现，不依赖系统“截图工具”）。
    /// 常驻在转盘空间外圈；点击后提供全屏截图、窗口截图、矩形截图、窗口录制、矩形录制。
    ///
    /// 截图：GDI 截取屏幕 / PrintWindow 捕获窗口 / 冻结桌面快照的自绘选区层，
    /// 完成后进入自带编辑器（画笔、荧光笔、矩形、箭头、文字、撤销、复制、另存为）。
    /// 录制：后台线程按 10 帧/秒抓帧并编码为 MJPEG，直接写成标准 AVI 文件；
    /// 置顶自绘控制条提供停止、保存和取消，并设置为不被屏幕录制捕获。
    ///
    /// Build: csc /nologo /target:library /platform:anycpu /optimize+ /debug- /codepage:65001
    ///        /out:dist\ScreenCaptureResidentPlugin.dll
    ///        /reference:dist\DesktopTurntable.exe /reference:System.dll
    ///        /reference:System.Drawing.dll /reference:System.Windows.Forms.dll
    ///        examples\expansions\ScreenCapture*.cs
    /// Install: copy dist\ScreenCaptureResidentPlugin.dll to %LOCALAPPDATA%\DesktopTurntable\expansions
    /// </summary>
    public sealed class ScreenCaptureResidentPlugin : WheelResidentPlugin
    {
        private static int _busy;
        private const int WheelFadeTimeoutMs = 900;

        public override string Id { get { return "screen-capture"; } }
        public override string DisplayName { get { return "截图与录制"; } }

        public override string IconSvg
        {
            get
            {
                return "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='#4F46E5'/>" +
                    "<path d='M23 15 H14 V24 M41 15 H50 V24 M50 40 V49 H41 M23 49 H14 V40' fill='none' stroke='#fff' stroke-width='4.2' stroke-linecap='round' stroke-linejoin='round'/>" +
                    "<circle cx='32' cy='32' r='7.5' fill='none' stroke='#fff' stroke-width='4'/>" +
                    "<circle cx='43' cy='22' r='3.2' fill='#FB7185'/></svg>";
            }
        }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            List<WheelExpansionItem> list = new List<WheelExpansionItem>();
            list.Add(Make("snip:fullscreen", "全屏截图", "#4F46E5", Glyph("fullscreen")));
            list.Add(Make("snip:window", "窗口截图", "#2563EB", Glyph("window")));
            list.Add(Make("snip:rect", "矩形截图", "#0D9488", Glyph("rect")));
            list.Add(Make("record:window", "窗口录制", "#E11D48", Glyph("record-window")));
            list.Add(Make("record:rect", "矩形录制", "#BE123C", Glyph("record-rect")));
            return list;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            string key = item == null ? "" : (item.Data as string) ?? "";
            if (key.Length == 0) return;
            // WheelController 在线程池线程调用 Activate；这里另起 STA 线程，
            // 让 WinForms 选区层、编辑器和对话框、剪贴板都在正确的线程模型里运行。
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            try
            {
                Thread thread = new Thread(delegate()
                {
                    try
                    {
                        Run(key);
                    }
                    catch (Exception ex)
                    {
                        AppLog.Error("Screen capture expansion action failed: " + key, ex);
                        try
                        {
                            MessageBox.Show("截图 / 录制操作失败：\r\n" + ex.Message, "桌面转盘 · 截图与录制",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        catch (Exception) { }
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _busy, 0);
                    }
                });
                thread.IsBackground = true;
                thread.Name = "DesktopTurntable Screen Capture";
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
            }
            catch
            {
                Interlocked.Exchange(ref _busy, 0);
                throw;
            }
        }

        private static void Run(string key)
        {
            if (key != "snip:fullscreen" && key != "snip:window" && key != "snip:rect" &&
                key != "record:window" && key != "record:rect")
                throw new ArgumentException("未知的截图 / 录制操作：" + key);

            AppLog.Debug("Screen capture: starting " + key);
            // Let the wheel finish its closing fade before anything reads the desktop.
            ScreenCaptureNative.WaitForWheelToClose(WheelFadeTimeoutMs);
            try
            {
                if (key == "snip:fullscreen") RunFullScreenSnip();
                else if (key == "snip:rect") RunRectangleSnip();
                else if (key == "snip:window") RunWindowSnip();
                else if (key == "record:rect") RunRectangleRecord();
                else RunWindowRecord();
            }
            finally
            {
                AppLog.Debug("Screen capture: finished " + key);
            }
        }

        private static void RunFullScreenSnip()
        {
            AppLog.Debug("Screen capture: grabbing full desktop");
            Bitmap image = ScreenCaptureEngine.CaptureVirtualScreen();
            ShowEditor(image, "全屏截图");
        }

        private static void RunRectangleSnip()
        {
            Rectangle rect = Rectangle.Empty;
            Bitmap selected = null;
            using (ScreenCaptureOverlayForm overlay = new ScreenCaptureOverlayForm(ScreenCaptureSelectionKind.Rectangle))
            {
                if (overlay.ShowDialog() != DialogResult.OK) { AppLog.Debug("Screen capture: rectangle selection canceled"); return; }
                rect = overlay.SelectedRectangle;
                if (rect.Width < 1 || rect.Height < 1) return;
                selected = overlay.CreateSelectedBitmap();
            }
            AppLog.Debug("Screen capture: rectangle " + rect.Width + "x" + rect.Height + " selected");
            try { ShowEditor(selected, "矩形截图"); }
            catch { if (selected != null) selected.Dispose(); throw; }
        }

        private static void RunWindowSnip()
        {
            IntPtr hWnd = IntPtr.Zero;
            string title = "";
            using (ScreenCaptureOverlayForm overlay = new ScreenCaptureOverlayForm(ScreenCaptureSelectionKind.Window))
            {
                if (overlay.ShowDialog() != DialogResult.OK) { AppLog.Debug("Screen capture: window selection canceled"); return; }
                hWnd = overlay.SelectedWindow;
                title = overlay.SelectedWindowTitle;
            }
            if (hWnd == IntPtr.Zero) return;
            Thread.Sleep(90);
            AppLog.Debug("Screen capture: capturing window");
            Bitmap image = ScreenCaptureEngine.CaptureWindow(hWnd);
            try { ShowEditor(image, "窗口截图 — " + ShortTitle(title)); }
            catch { if (image != null) image.Dispose(); throw; }
        }

        private static void RunRectangleRecord()
        {
            Rectangle rect = Rectangle.Empty;
            using (ScreenCaptureOverlayForm overlay = new ScreenCaptureOverlayForm(ScreenCaptureSelectionKind.Rectangle))
            {
                if (overlay.ShowDialog() != DialogResult.OK) { AppLog.Debug("Screen capture: recording rectangle canceled"); return; }
                rect = overlay.SelectedRectangle;
            }
            if (rect.Width < 1 || rect.Height < 1) return;
            // Let DWM present the desktop again without our dimmed selection layer.
            Thread.Sleep(90);
            AppLog.Debug("Screen capture: starting rectangle recording " + rect.Width + "x" + rect.Height);
            RunRecording(rect, IntPtr.Zero);
        }

        private static void RunWindowRecord()
        {
            IntPtr hWnd = IntPtr.Zero;
            string title = "";
            using (ScreenCaptureOverlayForm overlay = new ScreenCaptureOverlayForm(ScreenCaptureSelectionKind.Window))
            {
                if (overlay.ShowDialog() != DialogResult.OK) { AppLog.Debug("Screen capture: recording window canceled"); return; }
                hWnd = overlay.SelectedWindow;
                title = overlay.SelectedWindowTitle;
            }
            if (hWnd == IntPtr.Zero) return;
            Thread.Sleep(90);
            if (!ScreenCaptureNative.IsWindowUsable(hWnd))
                throw new InvalidOperationException("目标窗口已经关闭或不可见。");
            Rectangle rect = ScreenCaptureNative.GetWindowBounds(hWnd);
            if (rect.Width <= 0 || rect.Height <= 0) throw new InvalidOperationException("目标窗口尺寸无效。");
            AppLog.Debug("Screen capture: starting window recording " + rect.Width + "x" + rect.Height);
            RunRecording(rect, hWnd);
        }

        private static void ShowEditor(Bitmap image, string title)
        {
            using (ScreenshotEditorForm editor = new ScreenshotEditorForm(image, title))
            {
                editor.ShowDialog();
            }
        }

        private static void RunRecording(Rectangle rect, IntPtr hWnd)
        {
            ScreenRecordingSession session = new ScreenRecordingSession(rect, hWnd);
            ScreenRecordingResult result = session.Run();
            if (result == null) throw new InvalidOperationException("录制结束状态异常。");
            if (result.Canceled)
            {
                AppLog.Debug("Screen capture: recording canceled by user");
                return;
            }
            if (!result.Success)
            {
                AppLog.Debug("Screen capture: recording failed: " + result.ErrorMessage);
                MessageBox.Show("录制未完成：\r\n" + result.ErrorMessage, "桌面转盘 · 录制",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            AppLog.Debug("Screen capture: recording saved (" + result.Frames + " frames, " + result.DurationMs + " ms) " + result.FilePath);
            using (RecordingDoneForm done = new RecordingDoneForm(result))
            {
                done.ShowDialog();
            }
        }

        private static string ShortTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return "窗口";
            title = title.Trim();
            return title.Length > 28 ? title.Substring(0, 27) + "…" : title;
        }

        private static WheelExpansionItem Make(string key, string title, string accent, string glyph)
        {
            string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='" + accent + "'/>" + glyph + "</svg>";
            WheelExpansionItem it = new WheelExpansionItem();
            it.Title = title;
            it.Data = key;
            it.IconSvg = svg;
            it.HoverActivate = false;
            return it;
        }

        private static string Glyph(string kind)
        {
            if (kind == "fullscreen")
            {
                // 四角取景框 + 中间小窗口：整屏截图。
                return "<path d='M24 15 H14 V25 M40 15 H50 V25 M50 39 V49 H40 M24 49 H14 V39' fill='none' stroke='#fff' stroke-width='4.2' stroke-linecap='round' stroke-linejoin='round'/>" +
                    "<rect x='24' y='26' width='16' height='12' rx='2.5' fill='none' stroke='#fff' stroke-width='3.6'/>";
            }
            if (kind == "window")
            {
                // 带标题栏的单个窗口。
                return "<rect x='12' y='15' width='40' height='34' rx='5' fill='none' stroke='#fff' stroke-width='4'/>" +
                    "<path d='M12 26 H52' stroke='#fff' stroke-width='4'/>" +
                    "<circle cx='18' cy='20.5' r='1.8' fill='#fff'/><circle cx='24' cy='20.5' r='1.8' fill='#fff'/>" +
                    "<rect x='20' y='32' width='24' height='10' rx='2' fill='none' stroke='#fff' stroke-width='3'/>";
            }
            if (kind == "rect")
            {
                // 矩形选框 + 四角手柄。
                return "<rect x='17' y='18' width='30' height='28' rx='2' fill='none' stroke='#fff' stroke-width='3.4'/>" +
                    "<rect x='13' y='14' width='8' height='8' rx='1.5' fill='#fff'/><rect x='43' y='14' width='8' height='8' rx='1.5' fill='#fff'/>" +
                    "<rect x='13' y='42' width='8' height='8' rx='1.5' fill='#fff'/><rect x='43' y='42' width='8' height='8' rx='1.5' fill='#fff'/>";
            }
            if (kind == "record-window")
            {
                // 窗口轮廓 + 白色实心录点。
                return "<rect x='13' y='14' width='38' height='36' rx='5' fill='none' stroke='#fff' stroke-width='3.8'/>" +
                    "<path d='M13 25 H51' stroke='#fff' stroke-width='3.8'/>" +
                    "<circle cx='32' cy='36' r='8' fill='#fff'/><circle cx='32' cy='36' r='3.4' fill='#E11D48'/>";
            }
            // record-rect：圆角矩形框 + 白色实心录点。
            return "<rect x='15' y='15' width='34' height='34' rx='7' fill='none' stroke='#fff' stroke-width='3.8'/>" +
                "<circle cx='32' cy='32' r='8' fill='#fff'/><circle cx='32' cy='32' r='3.4' fill='#BE123C'/>";
        }
    }
}
