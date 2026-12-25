using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DesktopTurntable
{
    /// <summary>Physical display brightness through the Dxva2 monitor API. Unsupported monitors return false.</summary>
    internal static class SystemBrightness
    {
        private const uint MONITOR_DEFAULTTOPRIMARY = 1;
        private static readonly object SyncRoot = new object();
        private static int _cachedPercent = -1;
        private static int _cacheStamp;
        private static int _pendingPercent = -1;
        private static int _requestVersion;
        private static int _workerRunning;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);
        [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);
        [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool DestroyPhysicalMonitors(uint count, [In] PHYSICAL_MONITOR[] monitors);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint min, out uint current, out uint max);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint value);

        private static bool Read(out int percent, bool write, int newPercent)
        {
            percent = 0;
            try
            {
                IntPtr hmon = MonitorFromPoint(new POINT(), MONITOR_DEFAULTTOPRIMARY);
                if (hmon == IntPtr.Zero) return false;
                uint count;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hmon, out count) || count == 0) return false;
                PHYSICAL_MONITOR[] monitors = new PHYSICAL_MONITOR[count];
                if (!GetPhysicalMonitorsFromHMONITOR(hmon, count, monitors)) return false;
                try
                {
                    for (int i = 0; i < monitors.Length; i++)
                    {
                        uint min, cur, max;
                        if (!GetMonitorBrightness(monitors[i].hPhysicalMonitor, out min, out cur, out max) || max <= min) continue;
                        if (write)
                        {
                            uint target = (uint)Math.Round(min + (max - min) * (Math.Max(0, Math.Min(100, newPercent)) / 100.0));
                            if (!SetMonitorBrightness(monitors[i].hPhysicalMonitor, target)) return false;
                            percent = Math.Max(0, Math.Min(100, (int)Math.Round((target - min) * 100.0 / (max - min))));
                        }
                        else
                        {
                            percent = Math.Max(0, Math.Min(100, (int)Math.Round((cur - min) * 100.0 / (max - min))));
                        }
                        return true;
                    }
                }
                finally { try { DestroyPhysicalMonitors(count, monitors); } catch { } }
            }
            catch { }
            return false;
        }

        // Some DisplayHDR panels reject the Dxva2 brightness call even though the WMI
        // monitor interface is available. Keep it as a quiet fallback, not a requirement.
        private static string RunWmi(string script)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                    Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return "";
                    string output = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(6000))
                    {
                        try { p.Kill(); } catch { }
                        return "";
                    }
                    return (output ?? "").Trim();
                }
            }
            catch { return ""; }
        }

        /// <summary>Returns the next 5% step, clamped to the usable 0..100 range.</summary>
        internal static int NextPercent(int current, int steps)
        {
            return Math.Max(0, Math.Min(100, current + steps * 5));
        }

        private static bool QueryPercent(out int percent)
        {
            percent = 0;
            if (Read(out percent, false, 0)) return true;
            try
            {
                string output = RunWmi("(Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightness | Sort-Object InstanceName | Select-Object -First 1).CurrentBrightness");
                int value;
                if (int.TryParse(output, out value) && value >= 0 && value <= 100)
                {
                    percent = value;
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool TryGet(out int percent)
        {
            int now = Environment.TickCount;
            lock (SyncRoot)
            {
                // The WMI fallback starts a PowerShell process (~0.4 s on some
                // laptops). Never make wheel input or repeated expansion wait for
                // it: while a change is settling return the last known value.
                if (_cachedPercent >= 0 && unchecked(now - _cacheStamp) < 15000)
                {
                    percent = _cachedPercent;
                    return true;
                }
            }
            int value;
            if (!QueryPercent(out value))
            {
                lock (SyncRoot)
                {
                    if (_cachedPercent >= 0)
                    {
                        percent = _cachedPercent;
                        return true;
                    }
                }
                percent = 0;
                return false;
            }
            lock (SyncRoot)
            {
                _cachedPercent = value;
                _cacheStamp = Environment.TickCount;
            }
            percent = value;
            return true;
        }

        public static bool TrySet(int percent)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            lock (SyncRoot)
            {
                int actual;
                if (Read(out actual, true, clamped)) return true;
            }
            string script =
                "$targets=Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightnessMethods; " +
                "$ok=$true; foreach($m in @($targets)){ " +
                "$r=$m | Invoke-CimMethod -MethodName WmiSetBrightness -Arguments @{Timeout=[uint32]1; Brightness=[byte]" + clamped + "}; " +
                "if($r.ReturnValue -ne 0){$ok=$false} }; if($ok){'DTSET|0'}else{'DTSET|1'}";
            RunWmi(script);
            // Some WMI providers apply the brightness change correctly but
            // return an unusable out parameter through PowerShell. Read back the
            // real value instead of treating that as a failed write.
            int actualNow;
            return QueryPercent(out actualNow) && Math.Abs(actualNow - clamped) <= 1;
        }

        /// <summary>
        /// Applies wheel brightness steps on a background worker. Rapid steps are
        /// coalesced to the newest value; the caller can update its 0..1 progress
        /// immediately for a responsive percentage label and arc.
        /// </summary>
        public static void RequestSet(int percent)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            lock (SyncRoot)
            {
                _pendingPercent = clamped;
                _requestVersion++;
                _cachedPercent = clamped;
                _cacheStamp = Environment.TickCount;
                if (_workerRunning != 0) return;
                _workerRunning = 1;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    while (true)
                    {
                        int target, version;
                        lock (SyncRoot)
                        {
                            target = _pendingPercent;
                            version = _requestVersion;
                        }
                        bool ok = false;
                        try { ok = TrySet(target); } catch { }
                        lock (SyncRoot)
                        {
                            // Keep the optimistic value only if the hardware
                            // accepted it; a newer wheel step always wins.
                            if (ok && version == _requestVersion) _cachedPercent = target;
                            _cacheStamp = Environment.TickCount;
                            if (version == _requestVersion)
                            {
                                _workerRunning = 0;
                                return;
                            }
                        }
                    }
                }
                catch
                {
                    lock (SyncRoot) { _workerRunning = 0; }
                }
            });
        }
    }

    /// <summary>Default playback volume (%) through Core Audio. Missing audio endpoints safely disable it.</summary>
    internal static class SystemVolume
    {
        private static readonly object SyncRoot = new object();

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr notify);
            int UnregisterControlChangeNotify(IntPtr notify);
            int GetChannelCount(out uint count);
            int SetMasterVolumeLevel(float levelDb, ref Guid eventContext);
            int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
            int GetMasterVolumeLevel(out float levelDb);
            int GetMasterVolumeLevelScalar(out float level);
        }

        private static IAudioEndpointVolume Open()
        {
            try
            {
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                IMMDevice device;
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return null;
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object o;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) return null;
                return (IAudioEndpointVolume)o;
            }
            catch { return null; }
        }

        public static bool TryGet(out int percent)
        {
            percent = 0;
            lock (SyncRoot)
            {
                try
                {
                    IAudioEndpointVolume ep = Open();
                    if (ep == null) return false;
                    float level;
                    if (ep.GetMasterVolumeLevelScalar(out level) != 0) return false;
                    percent = Math.Max(0, Math.Min(100, (int)Math.Round(level * 100f)));
                    return true;
                }
                catch { return false; }
            }
        }

        public static bool TrySet(int percent)
        {
            lock (SyncRoot)
            {
                try
                {
                    IAudioEndpointVolume ep = Open();
                    if (ep == null) return false;
                    Guid ctx = Guid.Empty;
                    int hr = ep.SetMasterVolumeLevelScalar(Math.Max(0f, Math.Min(1f, percent / 100f)), ref ctx);
                    return hr == 0;
                }
                catch { return false; }
            }
        }
    }

    /// <summary>Toggles the built-in Windows Power saver plan and restores the previous plan when switched off.</summary>
    internal static class SystemEnergySaver
    {
        private static readonly Guid PowerSaver = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a");
        private static readonly Guid Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        private static Guid _previous = Guid.Empty;
        private static readonly object SyncRoot = new object();

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);
        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr mem);

        public static bool IsSupported
        {
            get
            {
                try
                {
                    IntPtr ptr;
                    if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero) return false;
                    LocalFree(ptr);
                    return true;
                }
                catch { return false; }
            }
        }

        public static bool IsOn()
        {
            try
            {
                IntPtr ptr;
                if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero) return false;
                try { return Marshal.PtrToStructure<Guid>(ptr) == PowerSaver; }
                finally { LocalFree(ptr); }
            }
            catch { return false; }
        }

        public static bool Set(bool on)
        {
            lock (SyncRoot)
            {
                try
                {
                    Guid current = Guid.Empty;
                    IntPtr ptr;
                    if (PowerGetActiveScheme(IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero)
                    {
                        try { current = Marshal.PtrToStructure<Guid>(ptr); }
                        finally { LocalFree(ptr); }
                    }
                    Guid target;
                    if (on)
                    {
                        if (current == PowerSaver) return true;
                        if (current != Guid.Empty) _previous = current;
                        target = PowerSaver;
                    }
                    else
                    {
                        target = _previous != Guid.Empty ? _previous : Balanced;
                    }
                    return PowerSetActiveScheme(IntPtr.Zero, ref target) == 0;
                }
                catch { return false; }
            }
        }
    }

    /// <summary>Reads and toggles the Windows Night light CloudStore blob.</summary>
    internal static class SystemNightLight
    {
        private const string StateKey = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
        private static readonly object SyncRoot = new object();

        public static bool IsSupported
        {
            get { try { using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StateKey, false)) return key != null && key.GetValue("Data") is byte[]; } catch { return false; } }
        }

        public static bool IsOn()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StateKey, false))
                {
                    if (key == null) return false;
                    byte[] data = key.GetValue("Data") as byte[];
                    return data != null && data.Length > 24 && data[18] == 0x15;
                }
            }
            catch { return false; }
        }

        public static bool Set(bool on)
        {
            lock (SyncRoot)
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StateKey, true))
                    {
                        if (key == null) return false;
                        byte[] old = key.GetValue("Data") as byte[];
                        if (old == null || old.Length < 41) return false;
                        bool currently = old.Length > 24 && old[18] == 0x15;
                        if (currently == on) return true;
                        int insert = on ? 2 : -2;
                        byte[] next = new byte[old.Length + insert];
                        if (on)
                        {
                            Array.Copy(old, 0, next, 0, 23);
                            next[23] = 0x10;
                            next[24] = 0x00;
                            Array.Copy(old, 23, next, 25, old.Length - 23);
                        }
                        else
                        {
                            Array.Copy(old, 0, next, 0, 23);
                            Array.Copy(old, 25, next, 23, old.Length - 25);
                        }
                        next[18] = (byte)(on ? 0x15 : 0x13);
                        // The blob stores a 7-bit varint Unix timestamp at bytes 10..14. Refresh it so
                        // CloudStore notifies Windows immediately.
                        WriteTimestamp(next);
                        key.SetValue("Data", next, RegistryValueKind.Binary);
                    }
                    // CloudStore also keeps a per-device copy; mirror the state flag when it exists.
                    try
                    {
                        using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current", false))
                        {
                            if (root != null)
                            {
                                foreach (string name in root.GetSubKeyNames())
                                {
                                    if (name.IndexOf("bluelightreductionstateperdevice", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                    using (RegistryKey dst = root.OpenSubKey(name, true))
                                    {
                                        if (dst == null) continue;
                                        foreach (string sub in dst.GetSubKeyNames())
                                        {
                                            using (RegistryKey leaf = dst.OpenSubKey(sub, true))
                                            {
                                                byte[] d = leaf == null ? null : leaf.GetValue("Data") as byte[];
                                                if (d != null && d.Length > 18)
                                                {
                                                    d[18] = (byte)(on ? 0x15 : 0x13);
                                                    if (d.Length > 14) WriteTimestamp(d);
                                                    leaf.SetValue("Data", d, RegistryValueKind.Binary);
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                    return IsOn();
                }
                catch { return false; }
            }
        }

        private static void WriteTimestamp(byte[] data)
        {
            uint seconds = (uint)Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            for (int i = 0; i < 5; i++)
            {
                byte b = (byte)(seconds & 0x7F);
                seconds >>= 7;
                if (i < 4) b |= 0x80;
                data[10 + i] = b;
            }
        }
    }
}
