using System;
using System.Drawing;
using System.Threading;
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
        private readonly UpdateProgressNotifier _progressNotifier;
        private ToolStripMenuItem _startupItem;
        private ToolStripMenuItem _spaceItem;
        private bool _exiting;
        private bool _restartPending;
        internal bool RestartRequested { get; private set; }
        private readonly System.Collections.Generic.List<WheelResidentPlugin> _running =
            new System.Collections.Generic.List<WheelResidentPlugin>();

        private void QueueResidentSync()
        {
            try { _invoker.BeginInvoke(new Action(SyncResidents)); }
            catch (InvalidOperationException) { }
        }

        private void SyncResidents()
        {
            if (_exiting) return;
            var entries = WheelExpansionRegistry.EnabledResidents();
            for (int i = _running.Count - 1; i >= 0; i--)
            {
                if (entries.Exists(e => ReferenceEquals(e.Expansion, _running[i]))) continue;
                try { _running[i].StopResident(); } catch (Exception ex) { AppLog.Error("Stop resident", ex); }
                _running.RemoveAt(i);
            }
            foreach (var entry in entries)
            {
                WheelResidentPlugin plugin = entry.Expansion as WheelResidentPlugin;
                if (plugin == null || _running.Contains(plugin)) continue;
                try { plugin.StartResident(); _running.Add(plugin); }
                catch (Exception ex) { AppLog.Error("Start resident", ex); ReportError(plugin.DisplayName + " 启动失败"); }
            }
        }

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
            _progressNotifier = new UpdateProgressNotifier(_invoker);

            _icon = LoadAppIcon();
            _menu = new ContextMenuStrip();
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = true;
            // Build the complete menu before assigning it to NotifyIcon. Only the check states
            // change between openings; the item list itself is never mutated from Opening.
            BuildTrayMenu();
            RefreshMenuState();
            _menu.Opening += delegate { RefreshMenuState(); };

            _tray = new NotifyIcon();
            _tray.Icon = _icon;
            _tray.Text = "桌面转盘";
            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += delegate { OpenControlPanel("overview"); };
            _tray.Visible = true;
            WheelExpansionRegistry.ResidentsChanged += QueueResidentSync;
            QueueResidentSync();

            _tray.ShowBalloonTip(4000, "桌面转盘", "长按桌面文件夹 0.5 秒，拖动到图标上松开即可启动。", ToolTipIcon.Info);
            AppLog.Debug("Tray started, enabled=" + AppSettings.IsEnabled());
        }

        private void BuildTrayMenu()
        {
            ToolStripMenuItem panelItem = new ToolStripMenuItem("打开控制面板…");
            panelItem.Font = new Font(panelItem.Font, FontStyle.Bold);
            panelItem.Click += delegate { OpenControlPanel("overview"); };
            _menu.Items.Add(panelItem);
            _menu.Items.Add(new ToolStripSeparator());

            _startupItem = new ToolStripMenuItem("开机自启动");
            _startupItem.CheckOnClick = false;
            _startupItem.Click += OnToggleStartup;
            _menu.Items.Add(_startupItem);

            _spaceItem = new ToolStripMenuItem("转盘空间");
            _spaceItem.CheckOnClick = false;
            _spaceItem.Click += OnToggleSpace;
            _menu.Items.Add(_spaceItem);
            _menu.Items.Add(new ToolStripSeparator());

            _menu.Items.Add("重启", null, delegate
            {
                if (_exiting || _restartPending) return;
                RestartRequested = true;
                ShutdownAndExit();
            });
            ToolStripMenuItem exit = new ToolStripMenuItem("退出");
            exit.Click += OnExit;
            _menu.Items.Add(exit);
        }

        private void RefreshMenuState()
        {
            if (_startupItem != null) _startupItem.Checked = AppSettings.IsAutoStart();
            if (_spaceItem != null) _spaceItem.Checked = AppSettings.IsSpaceEnabled();
        }

        private void OnToggleStartup(object sender, EventArgs e)
        {
            bool next = !AppSettings.IsAutoStart();
            AppSettings.SetAutoStart(next);
            bool actual = AppSettings.IsAutoStart();
            _startupItem.Checked = actual;
            if (actual == next)
            {
                _tray.ShowBalloonTip(2500, "桌面转盘",
                    actual ? "已设置为开机自启动。" : "已取消开机自启动。", ToolTipIcon.Info);
            }
            else
            {
                _tray.ShowBalloonTip(2500, "桌面转盘", "更改开机自启动设置失败，请稍后重试。", ToolTipIcon.Warning);
            }
        }

        private void OnToggleSpace(object sender, EventArgs e)
        {
            bool next = !AppSettings.IsSpaceEnabled();
            AppSettings.SetSpaceEnabled(next);
            bool actual = AppSettings.IsSpaceEnabled();
            _spaceItem.Checked = actual;
            if (actual == next)
            {
                _tray.ShowBalloonTip(2500, "桌面转盘",
                    actual ? "已开启转盘空间：在桌面空白处长按 0.5 秒即可唤醒。"
                           : "已关闭转盘空间：空白处长按不再唤醒，桌面文件夹长按不受影响。",
                    ToolTipIcon.Info);
            }
            else
            {
                _tray.ShowBalloonTip(2500, "桌面转盘", "更改转盘空间设置失败，请稍后重试。", ToolTipIcon.Warning);
            }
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
                if (m.Msg == 0x0016 && m.WParam != IntPtr.Zero && _instance != null) // WM_ENDSESSION
                    _instance.StopResidents();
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

        /// <summary>Short non-blocking result feedback for quick actions and cleanup.</summary>
        public static void ShowNotice(string message)
        {
            TrayContext tray = _instance;
            if (tray == null || tray._exiting) { AppLog.Debug(message); return; }
            tray.PostToUi(delegate
            {
                if (tray._exiting) return;
                try { tray._tray.ShowBalloonTip(2600, "桌面转盘", message, ToolTipIcon.Info); }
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

        internal static void HideForRestart()
        {
            TrayContext tray = _instance;
            if (tray == null) return;
            tray._restartPending = true;
            try { tray._tray.Visible = false; } catch { }
        }

        internal static bool IsRestartPending
        {
            get
            {
                TrayContext tray = _instance;
                return tray != null && tray._restartPending;
            }
        }

        /// <summary>Called once after startup. Version checks only concern the app itself, never plugin catalog versions.</summary>
        internal static void RunStartupUpdateCheck()
        {
            TrayContext tray = _instance;
            if (tray == null || tray._exiting || !AppSettings.IsCheckUpdatesOnStartup()) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    UpdateInfo info = UpdateService.CheckForUpdate();
                    if (info == null || !info.IsNewer) return;
                    string staged = null;
                    string error = null;
                    bool auto = AppSettings.IsAutoUpdate();
                    if (auto) error = UpdateService.DownloadUpdate(info, out staged);
                    tray.PostToUi(delegate
                    {
                        if (tray._exiting) return;
                        try
                        {
                            if (auto && !string.IsNullOrEmpty(staged))
                            {
                                tray._tray.ShowBalloonTip(3500, "桌面转盘", "发现新版本 v" + info.Version + "，已自动下载，正在重启完成更新…", ToolTipIcon.Info);
                                UpdateProgress.BeginInstall(info.Version);
                                if (UpdateInstaller.LaunchAndExit(staged, out error))
                                {
                                    tray.ShutdownAndExit();
                                    return;
                                }
                                UpdateProgress.Fail("无法启动更新助手。");
                            }
                            string message = "发现新版本 v" + info.Version + "。打开控制面板 → 更新与下载，可查看说明并手动更新。";
                            if (auto && !string.IsNullOrEmpty(error)) message += "（自动更新失败：" + error + "）";
                            tray._tray.ShowBalloonTip(7000, "桌面转盘", message, ToolTipIcon.Info);
                        }
                        catch (Exception ex) { AppLog.Debug("Startup update reminder failed: " + ex.Message); }
                    });
                }
                catch (Exception ex) { AppLog.Debug("Startup update check skipped: " + ex.Message); }
            });
        }

        private void OpenControlPanel(string page)
        {
            try
            {
                using (ControlPanelForm panel = new ControlPanelForm(_controller, page))
                {
                    panel.ShowDialog();
                }
                // The update flow hides the tray icon and closes this dialog first. The process must really
                // exit afterwards, otherwise the helper can never replace the exe and the tray icon stays gone.
                if (_restartPending)
                {
                    _restartPending = false;
                    ShutdownAndExit();
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Control panel failed", ex);
                ReportError("无法打开控制面板：" + ex.Message);
            }
        }


        private void StopResidents()
        {
            WheelExpansionRegistry.ResidentsChanged -= QueueResidentSync;
            foreach (var plugin in _running)
                try { plugin.StopResident(); } catch (Exception ex) { AppLog.Error("Stop resident", ex); }
            _running.Clear();
        }

        private void OnExit(object sender, EventArgs e)
        {
            ShutdownAndExit();
        }

        /// <summary>Stops the wheel controller, removes the tray icon and ends the message loop exactly once.</summary>
        private void ShutdownAndExit()
        {
            if (_exiting) return;
            _exiting = true;
            StopResidents();
            _instance = null;
            try
            {
                _controller.SetEnabled(false);
                _controller.Dispose();
            }
            catch (Exception ex) { AppLog.Error("Controller shutdown failed", ex); }
            try
            {
                if (_progressNotifier != null) _progressNotifier.Dispose();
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
