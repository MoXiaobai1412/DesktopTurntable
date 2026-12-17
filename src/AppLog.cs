using System;
using System.IO;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>Minimal file logger. Debug logging is opt-in via DESKTOP_TURNTABLE_DEBUG=1.</summary>
    internal static class AppLog
    {
        private static readonly object Sync = new object();
        private const long MaxBytes = 256 * 1024;

        private static string LogPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTurntable");
                return Path.Combine(dir, "log.txt");
            }
        }

        private static bool DebugEnabled
        {
            get { return Environment.GetEnvironmentVariable("DESKTOP_TURNTABLE_DEBUG") == "1"; }
        }

        public static void Debug(string message)
        {
            if (!DebugEnabled) return;
            Write("DEBUG", message, null);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", message, ex);
        }

        private static void Write(string level, string message, Exception ex)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                sb.Append(" [").Append(level).Append("] ");
                sb.Append(message);
                if (ex != null)
                {
                    sb.Append(Environment.NewLine);
                    sb.Append(ex.ToString());
                }
                sb.Append(Environment.NewLine);
                string line = sb.ToString();
                lock (Sync)
                {
                    string path = LogPath;
                    string dir = Path.GetDirectoryName(path);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    try
                    {
                        FileInfo fi = new FileInfo(path);
                        if (fi.Exists && fi.Length > MaxBytes)
                        {
                            string old = path + ".old";
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(path, old);
                        }
                    }
                    catch { }
                    File.AppendAllText(path, line, Encoding.UTF8);
                }
            }
            catch { }
        }
    }
}
