using System;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // 宿主的终端/IDE/工具可能为自身运行设置了 ELECTRON_RUN_AS_NODE=1（例如把 Electron 可执行文件当 Node 用）。
            // 这个变量会被子进程原样继承，让 Electron 应用（作家助手、Typora 等）以纯 Node 模式启动后立刻静默退出。
            // 转盘本身是 WinForms 程序，用不到它；启动时清掉，保证从这里拉起的软件和从资源管理器打开的行为一致。
            Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", null);

            if (args != null && args.Length >= 2 && string.Equals(args[0], "--pin-space", StringComparison.OrdinalIgnoreCase))
            {
                SpacePinCommand.PinToSpace(args[1]);
                return;
            }

            if (args != null && args.Length >= 2 && string.Equals(args[0], "--change-icon", StringComparison.OrdinalIgnoreCase))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                IconDialog.ShowForPath(args[1]);
                return;
            }

            ShellIntegration.Register();

            bool restart = false;
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\DesktopTurntable.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("桌面转盘已经在运行，请在系统托盘中查看。", "桌面转盘", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    AppLog.Error("Unhandled UI exception", e.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    AppLog.Error("Unhandled exception", e.ExceptionObject as Exception);
                };

                // Keep the wheel's icon extractor in sync with the user's shortcut-arrow preference.
                try { ShortcutArrowState.Hidden = AppSettings.IsShortcutArrowsHidden(); }
                catch (Exception ex) { AppLog.Error("Init ShortcutArrowState failed", ex); }

                bool enabled = AppSettings.IsEnabled();
                WheelController controller = new WheelController(TrayContext.ReportError);
                controller.SetEnabled(enabled);
                string error;
                if (!controller.Start(out error))
                {
                    controller.Dispose();
                    MessageBox.Show("桌面转盘启动失败：" + (error ?? "未知错误"), "桌面转盘", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                TrayContext tray = new TrayContext(controller);
                TrayContext.RunStartupUpdateCheck();
                try
                {
                    Application.Run(tray);
                    restart = tray.RestartRequested;
                }
                finally
                {
                    controller.Dispose();
                }
            }
            // Release the single-instance mutex before starting the replacement.
            if (restart)
            {
                try { System.Diagnostics.Process.Start(Application.ExecutablePath); }
                catch (Exception ex) { MessageBox.Show("重启失败：" + ex.Message, "桌面转盘"); }
            }
        }
    }
}
