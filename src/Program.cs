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
                try
                {
                    Application.Run(tray);
                }
                finally
                {
                    controller.Dispose();
                }
            }
        }
    }
}
