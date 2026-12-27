using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    internal sealed class ScreenRecordingResult
    {
        public bool Success;
        public bool Canceled;
        public string FilePath = "";
        public string ErrorMessage = "";
        public string Warning = "";
        public long DurationMs;
        public int Frames;
        public int Width;
        public int Height;
        public int Fps;
        public long FileSize;
    }

    /// <summary>
    /// Records a screen rectangle or a single window as MJPEG AVI on a worker thread while
    /// a top-most, capture-excluded control bar runs on the owning STA UI thread.
    /// </summary>
    internal sealed class ScreenRecordingSession
    {
        private const int Fps = 10;
        private const int FrameMs = 1000 / Fps;
        private const int JpegQuality = 82;

        private readonly Rectangle _rect;
        private readonly IntPtr _window;
        private readonly bool _windowMode;
        private readonly string _folder;
        private readonly string _finalPath;
        private readonly Stopwatch _clock = new Stopwatch();
        private Thread _worker;
        private RecordingBarForm _bar;
        private ScreenRecordingResult _result;
        private volatile bool _stopRequested;
        private volatile bool _cancelRequested;
        private bool _workerStarted;

        public ScreenRecordingSession(Rectangle rect, IntPtr window)
        {
            if (rect.Width <= 0 || rect.Height <= 0) throw new ArgumentException("录制区域无效。");
            if (rect.Width > 32000 || rect.Height > 32000) throw new ArgumentException("录制区域过大。");
            _rect = rect;
            _window = window;
            _windowMode = window != IntPtr.Zero;
            if (_windowMode && !ScreenCaptureNative.IsWindowUsable(window))
                throw new InvalidOperationException("目标窗口已经关闭或不可见。");
            string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(videos)) videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos");
            _folder = Path.Combine(videos, "桌面转盘录制");
            Directory.CreateDirectory(_folder);
            _finalPath = MakeUniquePath(_folder, DateTime.Now);
        }

        public long ElapsedMs { get { return _clock.ElapsedMilliseconds; } }
        public string FinalPath { get { return _finalPath; } }
        public string Folder { get { return _folder; } }

        private static string MakeUniquePath(string folder, DateTime now)
        {
            string baseName = "录制_" + now.ToString("yyyyMMdd_HHmmss");
            string candidate = Path.Combine(folder, baseName + ".avi");
            int n = 2;
            while (File.Exists(candidate)) { candidate = Path.Combine(folder, baseName + "_" + n + ".avi"); n++; }
            return candidate;
        }

        internal void RequestStop(bool cancel)
        {
            if (cancel) _cancelRequested = true;
            _stopRequested = true;
        }

        internal void OnBarShown()
        {
            if (_workerStarted) return;
            _workerStarted = true;
            _clock.Start();
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = "DesktopTurntable Screen Recorder";
            _worker.Start();
        }

        public ScreenRecordingResult Run()
        {
            RecordingBarForm bar = new RecordingBarForm(this, _rect);
            _bar = bar;
            try
            {
                Application.Run(bar);
            }
            finally
            {
                _stopRequested = true;
                _clock.Stop();
                try
                {
                    if (_worker != null && !_worker.Join(12000))
                    {
                        if (_result == null)
                            _result = new ScreenRecordingResult { Success = false, ErrorMessage = "录制线程未能及时结束。" };
                    }
                }
                catch (Exception) { }
                _bar = null;
                try { bar.Dispose(); } catch (Exception) { }
            }
            if (_result == null) _result = new ScreenRecordingResult { Success = false, ErrorMessage = "录制结束状态异常。" };
            return _result;
        }

        private Bitmap CaptureWindowFrame()
        {
            Bitmap raw = ScreenCaptureEngine.CaptureWindow(_window);
            if (raw.Width == _rect.Width && raw.Height == _rect.Height) return raw;
            Bitmap normalized = new Bitmap(_rect.Width, _rect.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(normalized))
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(raw, new Rectangle(0, 0, normalized.Width, normalized.Height));
                }
                return normalized;
            }
            catch { normalized.Dispose(); throw; }
            finally { raw.Dispose(); }
        }

        private byte[] CaptureJpegFrame()
        {
            Bitmap frame = null;
            try
            {
                if (_windowMode) frame = CaptureWindowFrame();
                else frame = ScreenCaptureEngine.CaptureScreenRect(_rect);
                using (Graphics g = Graphics.FromImage(frame))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    ScreenCaptureNative.DrawCursor(g, _rect);
                }
                return ScreenCaptureEngine.EncodeJpeg(frame, JpegQuality);
            }
            finally { if (frame != null) frame.Dispose(); }
        }

        private void WorkerLoop()
        {
            MjpegAviWriter writer = null;
            int frames = 0;
            byte[] last = null;
            string captureError = null;
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                Directory.CreateDirectory(_folder);
                writer = new MjpegAviWriter(_finalPath, _rect.Width, _rect.Height, Fps);
                while (true)
                {
                    if (_cancelRequested) break;
                    bool stopping = _stopRequested;
                    long elapsed = sw.ElapsedMilliseconds;
                    int target = (int)(elapsed / FrameMs) + 1;
                    if (stopping)
                    {
                        if (frames == 0) target = 1;
                        else break;
                    }
                    if (frames >= target)
                    {
                        Thread.Sleep(3);
                        continue;
                    }
                    byte[] jpg;
                    try { jpg = CaptureJpegFrame(); }
                    catch (Exception ex)
                    {
                        captureError = ex.Message;
                        break;
                    }
                    // If capture/encoding took longer than a frame interval, repeat the last
                    // frame for the skipped slots so the AVI timeline still matches real time.
                    while (frames < target && last != null)
                    {
                        writer.WriteFrame(last);
                        frames++;
                    }
                    writer.WriteFrame(jpg);
                    last = jpg;
                    frames++;
                    if (_stopRequested) break;
                }
                if (_cancelRequested)
                {
                    writer.Abort();
                    _result = new ScreenRecordingResult
                    {
                        Success = false, Canceled = true, FilePath = "", ErrorMessage = "",
                        Frames = frames, Fps = Fps, Width = _rect.Width, Height = _rect.Height,
                        DurationMs = (long)frames * FrameMs
                    };
                }
                else if (frames == 0)
                {
                    writer.Abort();
                    _result = new ScreenRecordingResult
                    {
                        Success = false, ErrorMessage = string.IsNullOrEmpty(captureError) ? "未能捕获任何录制画面。" : captureError,
                        Frames = 0, Fps = Fps, Width = _rect.Width, Height = _rect.Height
                    };
                }
                else
                {
                    writer.Finish();
                    _result = new ScreenRecordingResult
                    {
                        Success = true, FilePath = _finalPath, Frames = frames,
                        Fps = Fps, Width = _rect.Width, Height = _rect.Height,
                        DurationMs = (long)frames * FrameMs,
                        FileSize = new FileInfo(_finalPath).Length,
                        Warning = string.IsNullOrEmpty(captureError) ? "" : "录制中途无法继续捕获目标（" + captureError + "），已自动停止并保存。"
                    };
                }
            }
            catch (Exception ex)
            {
                try { if (writer != null) writer.Abort(); } catch (Exception) { }
                _result = new ScreenRecordingResult
                {
                    Success = false, ErrorMessage = ex.Message, Frames = frames,
                    Fps = Fps, Width = _rect.Width, Height = _rect.Height
                };
            }
            finally
            {
                try { if (writer != null) writer.Dispose(); } catch (Exception) { }
                NotifyBarFinished();
            }
        }

        private void NotifyBarFinished()
        {
            RecordingBarForm bar = _bar;
            if (bar == null) return;
            try
            {
                if (bar.IsHandleCreated && !bar.IsDisposed)
                {
                    bar.BeginInvoke((MethodInvoker)delegate
                    {
                        try { bar.FinishFromSession(); } catch (Exception) { }
                    });
                }
            }
            catch (Exception) { }
        }
    }

    /// <summary>Small top-most recording control bar, excluded from screen capture by WDA.</summary>
    internal sealed class RecordingBarForm : Form
    {
        private readonly ScreenRecordingSession _session;
        private readonly Label _timerLabel;
        private readonly Button _stopButton;
        private readonly Button _cancelButton;
        private readonly System.Windows.Forms.Timer _uiTimer = new System.Windows.Forms.Timer();
        private bool _finishing;
        private bool _allowClose;

        public RecordingBarForm(ScreenRecordingSession session, Rectangle target)
        {
            _session = session;
            Text = "桌面转盘 · 屏幕录制";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(392, 62);
            BackColor = Color.FromArgb(15, 23, 42);
            DoubleBuffered = true;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            Location = ScreenCaptureEngine.ChooseControlBarLocation(target, 392, 62);

            _timerLabel = new Label();
            _timerLabel.AutoSize = false;
            _timerLabel.Location = new Point(34, 18);
            _timerLabel.Size = new Size(150, 28);
            _timerLabel.ForeColor = Color.White;
            _timerLabel.BackColor = Color.Transparent;
            _timerLabel.Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            _timerLabel.Text = "录制中  00:00";
            _timerLabel.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_timerLabel);

            _stopButton = new Button();
            _stopButton.Text = "停止并保存";
            _stopButton.Location = new Point(184, 13);
            _stopButton.Size = new Size(104, 36);
            StyleButton(_stopButton, Color.FromArgb(220, 38, 38), Color.White);
            _stopButton.Click += delegate { BeginStop(false); };
            Controls.Add(_stopButton);

            _cancelButton = new Button();
            _cancelButton.Text = "取消";
            _cancelButton.Location = new Point(295, 13);
            _cancelButton.Size = new Size(78, 36);
            StyleButton(_cancelButton, Color.FromArgb(51, 65, 85), Color.White);
            _cancelButton.Click += delegate { BeginStop(true); };
            Controls.Add(_cancelButton);

            _uiTimer.Interval = 200;
            _uiTimer.Tick += delegate
            {
                if (_finishing) return;
                _timerLabel.Text = "录制中  " + ScreenCaptureEngine.FormatDuration(_session.ElapsedMs);
            };
        }

        private static void StyleButton(Button b, Color back, Color fore)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = back;
            b.ForeColor = fore;
            b.UseVisualStyleBackColor = false;
            b.TabStop = false;
            b.Cursor = Cursors.Hand;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                using (GraphicsPath path = RoundRect(new Rectangle(0, 0, Width, Height), 14))
                {
                    Region old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch (Exception) { }
            try { ScreenCaptureNative.TryExcludeWindowFromCapture(Handle); } catch (Exception) { }
            _uiTimer.Start();
            BringToFront();
            Activate();
            if (_session != null) _session.OnBarShown();
        }

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen border = new Pen(Color.FromArgb(71, 85, 105), 1.2f))
            using (GraphicsPath p = RoundRect(new Rectangle(1, 1, Width - 3, Height - 3), 13))
                e.Graphics.DrawPath(border, p);
            using (SolidBrush dot = new SolidBrush(_finishing ? Color.FromArgb(245, 158, 11) : Color.FromArgb(239, 68, 68)))
                e.Graphics.FillEllipse(dot, 16, 25, 11, 11);
        }

        private void BeginStop(bool cancel)
        {
            if (_finishing || _allowClose) return;
            _finishing = true;
            _stopButton.Enabled = false;
            _cancelButton.Enabled = false;
            _stopButton.Text = cancel ? "取消中…" : "保存中…";
            _timerLabel.Text = cancel ? "正在取消…" : "正在保存…";
            if (_session != null) _session.RequestStop(cancel);
            Invalidate();
        }

        /// <summary>Called on the UI thread after the worker has completed or canceled.</summary>
        internal void FinishFromSession()
        {
            _allowClose = true;
            _uiTimer.Stop();
            try { Close(); } catch (Exception) { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                BeginStop(false);
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _uiTimer.Stop();
            _uiTimer.Dispose();
            base.OnFormClosed(e);
        }
    }

    /// <summary>Result dialog for a saved recording: open it, reveal it, or save a copy.</summary>
    internal sealed class RecordingDoneForm : Form
    {
        private readonly string _path;

        public RecordingDoneForm(ScreenRecordingResult result)
        {
            _path = result.FilePath;
            Text = "桌面转盘 · 录制完成";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            TopMost = true;
            ClientSize = new Size(620, 310);
            BackColor = Color.FromArgb(248, 250, 252);
            ForeColor = Color.FromArgb(15, 23, 42);
            Font = new Font("Microsoft YaHei UI", 10f);
            KeyPreview = true;

            Label title = new Label();
            title.Text = "录制已保存";
            title.Font = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(15, 23, 42);
            title.AutoSize = true;
            title.Location = new Point(24, 20);
            Controls.Add(title);

            Label fileLabel = new Label();
            fileLabel.Text = Path.GetFileName(_path);
            fileLabel.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            fileLabel.ForeColor = Color.FromArgb(30, 41, 59);
            fileLabel.AutoSize = false;
            fileLabel.Location = new Point(26, 64);
            fileLabel.Size = new Size(566, 26);
            fileLabel.AutoEllipsis = true;
            Controls.Add(fileLabel);

            Label pathLabel = new Label();
            pathLabel.Text = _path;
            pathLabel.ForeColor = Color.FromArgb(100, 116, 139);
            pathLabel.AutoSize = false;
            pathLabel.Location = new Point(26, 91);
            pathLabel.Size = new Size(566, 24);
            pathLabel.AutoEllipsis = true;
            Controls.Add(pathLabel);

            string info = string.Format("时长 {0}   ·   {1} × {2}   ·   {3} 帧/秒   ·   {4:0.0} MB",
                ScreenCaptureEngine.FormatDuration(result.DurationMs), result.Width, result.Height, result.Fps, result.FileSize / 1048576.0);
            Label infoLabel = new Label();
            infoLabel.Text = info;
            infoLabel.ForeColor = Color.FromArgb(51, 65, 85);
            infoLabel.AutoSize = false;
            infoLabel.Location = new Point(26, 126);
            infoLabel.Size = new Size(566, 26);
            Controls.Add(infoLabel);

            if (!string.IsNullOrEmpty(result.Warning))
            {
                Label warning = new Label();
                warning.Text = "⚠ " + result.Warning;
                warning.ForeColor = Color.FromArgb(180, 83, 9);
                warning.AutoSize = false;
                warning.Location = new Point(26, 158);
                warning.Size = new Size(566, 48);
                Controls.Add(warning);
            }
            else
            {
                Label tip = new Label();
                tip.Text = "录制文件已自动保存到“视频”文件夹的“桌面转盘录制”中。";
                tip.ForeColor = Color.FromArgb(100, 116, 139);
                tip.AutoSize = false;
                tip.Location = new Point(26, 160);
                tip.Size = new Size(566, 24);
                Controls.Add(tip);
            }

            Button open = MakeButton("打开录制", 106, Color.FromArgb(37, 99, 235), Color.White, new Point(24, 248));
            open.Click += delegate { OpenFile(); };
            Button folder = MakeButton("打开文件夹", 116, Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), new Point(140, 248));
            folder.Click += delegate { OpenFolder(); };
            Button saveAs = MakeButton("另存为…", 100, Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), new Point(266, 248));
            saveAs.Click += delegate { SaveCopy(); };
            Button close = MakeButton("关闭", 88, Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), new Point(508, 248));
            close.Click += delegate { Close(); };
            AcceptButton = open;
            CancelButton = close;
        }

        private Button MakeButton(string text, int width, Color back, Color fore, Point location)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(width, 38);
            b.Location = location;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = back;
            b.ForeColor = fore;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            Controls.Add(b);
            return b;
        }

        private void OpenFile()
        {
            try
            {
                Process.Start(new ProcessStartInfo(_path) { UseShellExecute = true });
                Close();
            }
            catch (Exception ex) { MessageBox.Show(this, "无法打开录制文件：\n" + ex.Message, "桌面转盘 · 录制", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private void OpenFolder()
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _path + "\"") { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show(this, "无法打开文件夹：\n" + ex.Message, "桌面转盘 · 录制", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private void SaveCopy()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "另存录制";
                dlg.Filter = "AVI 视频 (*.avi)|*.avi";
                dlg.DefaultExt = "avi";
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                dlg.InitialDirectory = Path.GetDirectoryName(_path);
                dlg.FileName = Path.GetFileName(_path);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string dest = dlg.FileName;
                if (string.Equals(Path.GetFullPath(dest), Path.GetFullPath(_path), StringComparison.OrdinalIgnoreCase)) return;
                try
                {
                    File.Copy(_path, dest, true);
                    MessageBox.Show(this, "已另存为：\n" + dest, "桌面转盘 · 录制", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show(this, "另存失败：\n" + ex.Message, "桌面转盘 · 录制", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
        }
    }
}
