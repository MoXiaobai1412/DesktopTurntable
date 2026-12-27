using System;
using System.Globalization;

namespace DesktopTurntable
{
    /// <summary>Immutable snapshot of an in-flight application update, safe to read from any thread.</summary>
    internal sealed class UpdateProgressSnapshot
    {
        public bool Active;
        public string Version = "";
        public string Phase = "";
        public long BytesReceived;
        public long BytesTotal;
        public double Fraction;
        public string Error = "";
    }

    /// <summary>
    /// Process-wide progress of an application update download, SHA-256 verification and install hand-off.
    /// Both the update page (large card) and the tray notifier (small bottom-right bar when the panel is
    /// closed) subscribe to <see cref="Changed"/>; reporting is thread-safe and never throws into the
    /// background download thread.
    /// </summary>
    internal static class UpdateProgress
    {
        private static readonly object Sync = new object();
        private static bool _active;
        private static string _version = "";
        private static string _phase = "";
        private static long _received;
        private static long _total;
        private static double _fraction;
        private static string _error = "";

        public static event Action Changed;

        public static void Begin(string version)
        {
            lock (Sync)
            {
                _active = true;
                _version = version ?? "";
                _phase = "正在下载更新";
                _received = 0;
                _total = 0;
                _fraction = 0d;
                _error = "";
            }
            Raise();
        }

        public static void ReportDownload(string version, long received, long total)
        {
            lock (Sync)
            {
                if (!_active)
                {
                    _active = true;
                    _version = version ?? "";
                    _error = "";
                }
                if (!string.IsNullOrEmpty(version)) _version = version;
                if (total > 0) _total = total;
                _received = Math.Max(0, received);
                _phase = "正在下载更新";
                double ratio = _total > 0 ? Math.Min(1d, (double)_received / (double)_total) : 0d;
                _fraction = 0.85d * ratio;
            }
            Raise();
        }

        public static void SetPhase(string phase, double fraction)
        {
            lock (Sync)
            {
                if (!_active) return;
                _phase = phase ?? "";
                _fraction = Math.Max(0d, Math.Min(1d, fraction));
            }
            Raise();
        }

        public static void BeginInstall(string version)
        {
            lock (Sync)
            {
                _active = true;
                if (!string.IsNullOrEmpty(version)) _version = version;
                _phase = "正在安装更新并重启…";
                _fraction = 0.96d;
                _error = "";
            }
            Raise();
        }

        public static void Complete()
        {
            lock (Sync)
            {
                _active = false;
                _error = "";
            }
            Raise();
        }

        public static void Fail(string message)
        {
            lock (Sync)
            {
                _active = false;
                _error = message ?? "";
            }
            Raise();
        }

        public static UpdateProgressSnapshot Snapshot()
        {
            lock (Sync)
            {
                UpdateProgressSnapshot s = new UpdateProgressSnapshot();
                s.Active = _active;
                s.Version = _version;
                s.Phase = _phase;
                s.BytesReceived = _received;
                s.BytesTotal = _total;
                s.Fraction = _fraction;
                s.Error = _error;
                return s;
            }
        }

        /// <summary>Re-evaluates the notifier's visibility (for example after the control panel opens or closes).</summary>
        public static void Raise()
        {
            Action handler = Changed;
            if (handler == null) return;
            try { handler(); } catch { }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double kb = bytes / 1024d;
            if (kb < 1024d) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024d;
            if (mb < 1024d) return mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024d).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }
    }
}
