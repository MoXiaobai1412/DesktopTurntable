using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Lives on the tray UI thread and owns the small bottom-right progress window. The window is shown
    /// only while an update is in flight and no visible control panel already shows the large card.
    /// </summary>
    internal sealed class UpdateProgressNotifier : IDisposable
    {
        private readonly Form _invoker;
        private readonly object _sync = new object();
        private UpdateProgressWindow _window;
        private bool _disposed;
        private bool _pending;

        public UpdateProgressNotifier(Form invoker)
        {
            _invoker = invoker;
            UpdateProgress.Changed += OnChanged;
        }

        private void OnChanged()
        {
            Form invoker = _invoker;
            if (_disposed || invoker == null || invoker.IsDisposed || !invoker.IsHandleCreated) return;
            lock (_sync)
            {
                if (_pending) return;
                _pending = true;
            }
            try
            {
                invoker.BeginInvoke(new Action(Sync));
            }
            catch
            {
                lock (_sync) { _pending = false; }
            }
        }

        private void Sync()
        {
            lock (_sync) { _pending = false; }
            if (_disposed) return;
            UpdateProgressSnapshot snap = UpdateProgress.Snapshot();
            bool panelOpen = false;
            try
            {
                foreach (Form form in Application.OpenForms)
                {
                    ControlPanelForm panel = form as ControlPanelForm;
                    if (panel != null && panel.Visible && panel.WindowState != FormWindowState.Minimized)
                    {
                        panelOpen = true;
                        break;
                    }
                }
            }
            catch { }
            if (snap.Active && !panelOpen && !TrayContext.IsRestartPending)
            {
                if (_window == null || _window.IsDisposed) _window = new UpdateProgressWindow();
                _window.SetState(snap);
                _window.ShowNoActivate();
            }
            else if (_window != null && !_window.IsDisposed)
            {
                _window.Hide();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UpdateProgress.Changed -= OnChanged;
            try
            {
                if (_window != null)
                {
                    _window.Close();
                    _window.Dispose();
                    _window = null;
                }
            }
            catch { }
        }
    }

    /// <summary>Small, non-activating bottom-right progress bar shown while the control panel is closed.</summary>
    internal sealed class UpdateProgressWindow : Form
    {
        private UpdateProgressSnapshot _state = new UpdateProgressSnapshot();

        public UpdateProgressWindow()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = PanelTheme.PageBg;
            Text = "桌面转盘更新进度";
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateShape();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateShape();
        }

        private void UpdateShape()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
            try
            {
                float radius = 14f * PanelTheme.UiScale;
                RectangleF bounds = new RectangleF(0f, 0f, Width, Height);
                using (GraphicsPath path = PanelTheme.RoundPath(bounds, radius))
                {
                    Region old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(PanelTheme.PageBg);
        }

        public void SetState(UpdateProgressSnapshot state)
        {
            if (state != null) _state = state;
            Invalidate();
            try { Update(); } catch { }
        }

        public void ShowNoActivate()
        {
            float s = PanelTheme.UiScale;
            int w = Math.Max(260, (int)Math.Round(360f * s));
            int h = Math.Max(72, (int)Math.Round(94f * s));
            if (Width != w || Height != h)
            {
                Width = w;
                Height = h;
            }
            Rectangle area;
            try { area = Screen.FromPoint(Cursor.Position).WorkingArea; }
            catch { area = Screen.PrimaryScreen.WorkingArea; }
            int margin = (int)Math.Round(16f * s);
            int x = area.Right - Width - margin;
            int y = area.Bottom - Height - margin;
            if (Left != x || Top != y) Location = new Point(x, y);
            if (!Visible)
            {
                Show();
                try { Native.ShowWindow(Handle, 4); } catch { }
            }
            else
            {
                Invalidate();
                try { Update(); } catch { }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = Width / PanelTheme.UiScale;
            float h = Height / PanelTheme.UiScale;
            RectangleF card = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            PanelTheme.FillRound(g, card, 14f, PanelTheme.Card);
            PanelTheme.DrawRound(g, card, 14f, PanelTheme.Border, 1f);

            UpdateProgressSnapshot s = _state ?? new UpdateProgressSnapshot();
            int percent = (int)Math.Floor(Math.Max(0d, Math.Min(1d, s.Fraction)) * 100d);
            string title = "正在更新桌面转盘" + (string.IsNullOrEmpty(s.Version) ? "" : " v" + s.Version);
            PanelTheme.DrawText(g, title, PanelTheme.GetFont(12.5f, FontStyle.Bold), PanelTheme.TextPrimary,
                18f, 11f, w - 88f, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, percent.ToString(CultureInfo.InvariantCulture) + "%", PanelTheme.GetFont(13f, FontStyle.Bold), PanelTheme.Accent,
                w - 78f, 11f, 60f, 22f, StringAlignment.Far, StringAlignment.Center);

            RectangleF track = new RectangleF(18f, 39f, w - 36f, 9f);
            PanelTheme.FillRound(g, track, 4.5f, Color.FromArgb(226, 232, 240));
            float fillWidth = (float)((w - 36f) * Math.Max(0d, Math.Min(1d, s.Fraction)));
            if (fillWidth > 0.5f)
            {
                float rounded = Math.Min(fillWidth, 9f);
                RectangleF fill = new RectangleF(track.X, track.Y, Math.Max(fillWidth, rounded), track.Height);
                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddRectangle(new RectangleF(track.X - 2f, track.Y - 4f, fillWidth + 2f, track.Height + 8f));
                    GraphicsState saved = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    PanelTheme.FillRound(g, track, 4.5f, PanelTheme.Accent);
                    g.Restore(saved);
                }
            }

            string detail;
            if (!string.IsNullOrEmpty(s.Phase) && s.Phase.StartsWith("正在下载", StringComparison.Ordinal))
            {
                if (s.BytesTotal > 0)
                    detail = "已下载 " + UpdateProgress.FormatBytes(s.BytesReceived) + " / " + UpdateProgress.FormatBytes(s.BytesTotal);
                else if (s.BytesReceived > 0)
                    detail = "已下载 " + UpdateProgress.FormatBytes(s.BytesReceived);
                else
                    detail = "正在连接下载服务器…";
            }
            else
            {
                detail = string.IsNullOrEmpty(s.Phase) ? "请稍候…" : s.Phase;
            }
            PanelTheme.DrawText(g, detail, PanelTheme.GetFont(10.5f), PanelTheme.TextSecondary,
                18f, 57f, w - 36f, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
        }
    }
}
