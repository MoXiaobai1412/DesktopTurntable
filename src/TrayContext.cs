using System;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Tray icon, menu and user-facing messages. Runs on the main UI thread.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        private static volatile TrayContext _instance;

        private readonly WheelController _controller;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly Form _invoker;
        private readonly Icon _icon;
        private bool _exiting;

        public TrayContext(WheelController controller)
        {
            _controller = controller;
            _instance = this;

            // Hidden window used as a marshalling target for errors from other threads and to
            // receive WM_COPYDATA from the shell "固定到转盘" command.
            _invoker = new HiddenWindow(OnSpacePinFromShell);
            _invoker.ShowInTaskbar = false;
            _invoker.FormBorderStyle = FormBorderStyle.None;
            _invoker.StartPosition = FormStartPosition.Manual;
            _invoker.Location = new Point(-32000, -32000);
            _invoker.Size = new Size(1, 1);
            _invoker.Opacity = 0;
            IntPtr unused = _invoker.Handle;

            _icon = LoadAppIcon();
            _menu = new ContextMenuStrip();
            _menu.ShowImageMargin = false;
            // Rebuild the very short menu right before every display. Rebuilding at open time
            // guarantees that only these entries can ever be shown, even if Explorer holds on
            // to an old tray icon or a previous menu instance while the app is being replaced.
            _menu.Opening += delegate { BuildTrayMenu(); };

            _tray = new NotifyIcon();
            _tray.Icon = _icon;
            _tray.Text = "桌面转盘";
            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += delegate { OpenControlPanel("overview"); };
            _tray.Visible = true;

            _tray.ShowBalloonTip(4000, "桌面转盘", "长按桌面文件夹 0.5 秒，拖动到图标上松开即可启动。", ToolTipIcon.Info);
            AppLog.Debug("Tray started, enabled=" + AppSettings.IsEnabled());
        }

        private void BuildTrayMenu()
        {
            for (int i = _menu.Items.Count - 1; i >= 0; i--) _menu.Items[i].Dispose();

            ToolStripMenuItem panelItem = new ToolStripMenuItem("打开控制面板…");
            panelItem.Font = new Font(panelItem.Font, FontStyle.Bold);
            panelItem.Click += delegate { OpenControlPanel("overview"); };
            _menu.Items.Add(panelItem);
            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exit = new ToolStripMenuItem("退出");
            exit.Click += OnExit;
            _menu.Items.Add(exit);
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch { }
            return (Icon)SystemIcons.Application.Clone();
        }

        private void OnSpacePinFromShell(string path)
        {
            string message;
            SpacePins.TryAdd(path, out message);
            try
            {
                if (_tray != null) _tray.ShowBalloonTip(3200, "桌面转盘", message, ToolTipIcon.Info);
            }
            catch { }
        }

        /// <summary>Top-level hidden window with a fixed title so --pin-space can find it.</summary>
        private sealed class HiddenWindow : Form
        {
            private readonly Action<string> _onPin;

            public HiddenWindow(Action<string> onPin)
            {
                _onPin = onPin;
                Text = SpacePinCommand.HiddenWindowTitle;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Native.WM_COPYDATA)
                {
                    string path = SpacePinCommand.DecodeCopyData(m.LParam);
                    if (path != null)
                    {
                        try { if (_onPin != null) _onPin(path); }
                        catch { }
                        m.Result = new IntPtr(1);
                        return;
                    }
                }
                base.WndProc(ref m);
            }
        }

        public static void ReportError(string message)
        {
            TrayContext tray = _instance;
            if (tray == null || tray._exiting)
            {
                AppLog.Error("Controller error: " + message, null);
                return;
            }
            tray.PostToUi(delegate
            {
                if (tray._exiting) return;
                try
                {
                    tray._tray.ShowBalloonTip(6000, "桌面转盘", message, ToolTipIcon.Warning);
                }
                catch { }
            });
        }

        private void PostToUi(Action action)
        {
            try
            {
                if (_invoker != null && _invoker.IsHandleCreated && !_invoker.IsDisposed)
                    _invoker.BeginInvoke(action);
            }
            catch (Exception ex) { AppLog.Error("PostToUi failed", ex); }
        }

        private void OpenControlPanel(string page)
        {
            try
            {
                using (ControlPanelForm panel = new ControlPanelForm(_controller, page))
                {
                    panel.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Control panel failed", ex);
                ReportError("无法打开控制面板：" + ex.Message);
            }
        }


        private void OnExit(object sender, EventArgs e)
        {
            if (_exiting) return;
            _exiting = true;
            _instance = null;
            try
            {
                _controller.SetEnabled(false);
                _controller.Dispose();
            }
            catch (Exception ex) { AppLog.Error("Controller shutdown failed", ex); }
            try
            {
                _tray.Visible = false;
                _tray.Dispose();
                _menu.Dispose();
                _icon.Dispose();
                _invoker.Dispose();
            }
            catch { }
            ExitThread();
        }
    }
}
