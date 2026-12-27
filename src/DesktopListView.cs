using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>Reads the Explorer desktop icon list across process boundaries.</summary>
    internal static class DesktopListView
    {
        public static IntPtr Find()
        {
            IntPtr progman = Native.FindWindow("Progman", null);
            IntPtr def = IntPtr.Zero;
            if (progman != IntPtr.Zero)
                def = Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);

            if (def == IntPtr.Zero)
            {
                IntPtr found = IntPtr.Zero;
                Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    IntPtr child = Native.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (child != IntPtr.Zero)
                    {
                        uint pid;
                        Native.GetWindowThreadProcessId(child, out pid);
                        IntPtr lvChild = Native.FindWindowEx(child, IntPtr.Zero, "SysListView32", null);
                        if (lvChild != IntPtr.Zero)
                        {
                            found = child;
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
                def = found;
            }

            if (def == IntPtr.Zero) return IntPtr.Zero;
            IntPtr lv = Native.FindWindowEx(def, IntPtr.Zero, "SysListView32", "FolderView");
            if (lv == IntPtr.Zero) lv = Native.FindWindowEx(def, IntPtr.Zero, "SysListView32", null);
            return lv;
        }

        public static bool IsPointOnDesktop(IntPtr lv, Native.POINT point)
        {
            if (lv == IntPtr.Zero) return false;
            return Native.WindowFromPoint(point) == lv;
        }

        /// <summary>
        /// Hit-tests the desktop icon under the cursor. Only real directories that live directly
        /// on the user's or the public desktop are accepted.
        /// </summary>
        public static string LastError;

        public static bool TryGetFolderAtPoint(Native.POINT screenPoint, out string folderPath)
        {
            Native.POINT iconCenter;
            return TryGetFolderAtPoint(screenPoint, out folderPath, out iconCenter);
        }

        /// <summary>
        /// Same lookup as TryGetFolderAtPoint, also returning the screen-space center of the folder's
        /// desktop icon (the point the wheel is centered on).
        /// </summary>
        public static bool TryGetFolderAtPoint(Native.POINT screenPoint, out string folderPath, out Native.POINT iconCenter)
        {
            string sourcePath;
            return TryGetFolderAtPoint(screenPoint, out folderPath, out iconCenter, out sourcePath);
        }

        /// <summary>
        /// Same lookup, also returning the desktop entry that was actually clicked (the directory
        /// itself, or the .lnk shortcut path when the folder came from a shortcut).
        /// </summary>
        public static bool TryGetFolderAtPoint(Native.POINT screenPoint, out string folderPath, out Native.POINT iconCenter, out string sourcePath)
        {
            folderPath = null;
            sourcePath = null;
            iconCenter = screenPoint;
            LastError = null;
            IntPtr lv = Find();
            if (lv == IntPtr.Zero) return false;
            if (!IsPointOnDesktop(lv, screenPoint)) return false;

            try
            {
                using (RemoteListView remote = RemoteListView.Open(lv))
                {
                    if (remote == null) { LastError = "open"; return false; }
                    int item;
                    uint flags;
                    if (!remote.HitTest(screenPoint, out item, out flags)) { LastError = "hittest"; return false; }
                    if ((flags & Native.LVHT_ONITEM) == 0) { LastError = "flags=" + flags; return false; }
                    string name = remote.GetItemText(item);
                    if (string.IsNullOrEmpty(name)) { LastError = "text item=" + item; return false; }
                    bool ok = TryResolveDesktopFolder(name, out folderPath, out sourcePath);
                    if (!ok) { LastError = "resolve name=" + name; return false; }
                    Native.POINT center;
                    if (remote.GetItemIconCenter(item, out center)) iconCenter = center;
                    return true;
                }
            }
            catch (Exception ex)
            {
                LastError = "ex: " + ex.GetType().Name + " " + ex.Message;
                return false;
            }
        }

        /// <summary>True when the point is over the desktop list view but not over any icon or label.</summary>
        public static bool IsBlankDesktopPoint(Native.POINT screenPoint)
        {
            IntPtr lv = Find();
            if (lv == IntPtr.Zero) return false;
            if (!IsPointOnDesktop(lv, screenPoint)) return false;
            try
            {
                using (RemoteListView remote = RemoteListView.Open(lv))
                {
                    if (remote == null) return false;
                    int item;
                    uint flags;
                    if (!remote.HitTest(screenPoint, out item, out flags)) return true;
                    return (flags & Native.LVHT_ONITEM) == 0;
                }
            }
            catch { return false; }
        }

        public static bool TryResolveDesktopFolder(string displayName, out string folderPath)
        {
            string sourcePath;
            return TryResolveDesktopFolder(displayName, out folderPath, out sourcePath);
        }

        public static bool TryResolveDesktopFolder(string displayName, out string folderPath, out string sourcePath)
        {
            folderPath = null;
            sourcePath = null;
            if (string.IsNullOrEmpty(displayName)) return false;
            if (displayName.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return false;
            if (displayName.IndexOfAny(new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return false;

            string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            if (string.IsNullOrEmpty(publicDesktop))
            {
                string pub = Environment.GetEnvironmentVariable("PUBLIC");
                if (!string.IsNullOrEmpty(pub))
                    publicDesktop = Path.Combine(pub, "Desktop");
            }

            string candidate = CombineIfDir(userDesktop, displayName);
            if (candidate != null) { folderPath = candidate; sourcePath = candidate; return true; }
            candidate = CombineIfDir(publicDesktop, displayName);
            if (candidate != null) { folderPath = candidate; sourcePath = candidate; return true; }
            // Desktop shortcuts (.lnk) count too, but only when the shortcut targets a folder.
            string link;
            candidate = CombineShortcut(userDesktop, displayName, out link);
            if (candidate != null) { folderPath = candidate; sourcePath = link; return true; }
            candidate = CombineShortcut(publicDesktop, displayName, out link);
            if (candidate != null) { folderPath = candidate; sourcePath = link; return true; }
            return false;
        }

        private static string CombineShortcut(string desktopDir, string displayName, out string link)
        {
            link = null;
            if (string.IsNullOrEmpty(desktopDir)) return null;
            try
            {
                string found = null;
                if (displayName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string direct = Path.Combine(desktopDir, displayName);
                    if (File.Exists(direct)) found = direct;
                }
                if (found == null)
                {
                    string withExt = Path.Combine(desktopDir, displayName + ".lnk");
                    if (File.Exists(withExt)) found = withExt;
                }
                if (found == null) return null;
                string folder = ShortcutResolver.ResolveFolder(found);
                if (folder != null) link = found;
                return folder;
            }
            catch
            {
                return null;
            }
        }

        private static string CombineIfDir(string desktopDir, string displayName)
        {
            if (string.IsNullOrEmpty(desktopDir)) return null;
            try
            {
                string candidate = Path.Combine(desktopDir, displayName);
                if (!Directory.Exists(candidate)) return null;
                // Make sure it is not a hidden/system shell folder entry.
                FileAttributes attrs = File.GetAttributes(candidate);
                if ((attrs & FileAttributes.Directory) == 0) return null;
                return Path.GetFullPath(candidate);
            }
            catch
            {
                return null;
            }
        }

        private sealed class RemoteListView : IDisposable
        {
            private const int BufferSize = 16384;
            private const int TextOffset = 4096;
            private const int TextChars = 512;

            private IntPtr _process;
            private IntPtr _memory;
            private IntPtr _lv;
            private Native.RECT _rect;
            private bool _disposed;

            public static RemoteListView Open(IntPtr lv)
            {
                uint pid;
                Native.GetWindowThreadProcessId(lv, out pid);
                if (pid == 0) return null;
                IntPtr process = Native.OpenProcess(
                    Native.PROCESS_VM_OPERATION | Native.PROCESS_VM_READ | Native.PROCESS_VM_WRITE | Native.PROCESS_QUERY_INFORMATION,
                    false, pid);
                if (process == IntPtr.Zero) return null;
                IntPtr memory = Native.VirtualAllocEx(process, IntPtr.Zero, new UIntPtr(BufferSize), Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                if (memory == IntPtr.Zero)
                {
                    Native.CloseHandle(process);
                    return null;
                }
                RemoteListView r = new RemoteListView();
                r._process = process;
                r._memory = memory;
                r._lv = lv;
                if (!Native.GetWindowRect(lv, out r._rect))
                {
                    r.Dispose();
                    return null;
                }
                return r;
            }

            public bool HitTest(Native.POINT screenPoint, out int item, out uint flags)
            {
                item = -1;
                flags = 0;
                Native.LVHITTESTINFO info = new Native.LVHITTESTINFO();
                info.x = screenPoint.X - _rect.Left;
                info.y = screenPoint.Y - _rect.Top;
                info.iItem = -1;
                int size = Marshal.SizeOf(typeof(Native.LVHITTESTINFO));
                if (!WriteStruct(info, 0, size)) return false;
                // Send LVM_HITTEST with the structure in the target process. The return value is the item index.
                // A bounded wait keeps a busy or restarting Explorer from freezing our UI thread.
                IntPtr result;
                if (!SendWithTimeout(Native.LVM_HITTEST, IntPtr.Zero, _memory, out result)) return false;
                object readBack = ReadStruct(0, typeof(Native.LVHITTESTINFO), size);
                if (readBack == null) return false;
                info = (Native.LVHITTESTINFO)readBack;
                int index = result.ToInt32();
                if (index < 0) index = info.iItem;
                item = index;
                flags = info.flags;
                return item >= 0;
            }

            public string GetItemText(int index)
            {
                Native.LVITEMW item = new Native.LVITEMW();
                item.mask = Native.LVIF_TEXT;
                item.iItem = index;
                item.iSubItem = 0;
                item.pszText = new IntPtr(_memory.ToInt64() + TextOffset);
                item.cchTextMax = TextChars;
                int size = Marshal.SizeOf(typeof(Native.LVITEMW));
                byte[] zero = new byte[TextChars * 2];
                UIntPtr transferred;
                if (!Native.WriteProcessMemoryBytes(_process, item.pszText, zero, new UIntPtr((uint)zero.Length), out transferred)) return null;
                if (!WriteStruct(item, 0, size)) return null;
                IntPtr textResult;
                if (!SendWithTimeout(Native.LVM_GETITEMTEXTW, new IntPtr(index), _memory, out textResult)) return null;
                byte[] buffer = new byte[TextChars * 2];
                if (!Native.ReadProcessMemoryBytes(_process, item.pszText, buffer, new UIntPtr((uint)buffer.Length), out transferred)) return null;
                int length = 0;
                while (length + 1 < buffer.Length && (buffer[length] != 0 || buffer[length + 1] != 0))
                    length += 2;
                if (length == 0) return null;
                return Encoding.Unicode.GetString(buffer, 0, length);
            }

            /// <summary>Screen-space center of the icon rect of an item (LVM_GETITEMRECT with LVIR_ICON).</summary>
            public bool GetItemIconCenter(int index, out Native.POINT center)
            {
                center = new Native.POINT();
                Native.RECT rect = new Native.RECT();
                rect.Left = Native.LVIR_ICON;
                rect.Top = 0;
                rect.Right = 0;
                rect.Bottom = 0;
                int size = Marshal.SizeOf(typeof(Native.RECT));
                if (!WriteStruct(rect, 0, size)) return false;
                IntPtr result;
                if (!SendWithTimeout(Native.LVM_GETITEMRECT, new IntPtr(index), _memory, out result)) return false;
                if (result == IntPtr.Zero) return false;
                object readBack = ReadStruct(0, typeof(Native.RECT), size);
                if (readBack == null) return false;
                rect = (Native.RECT)readBack;
                Native.POINT pt = new Native.POINT();
                pt.X = _rect.Left + (rect.Left + rect.Right) / 2;
                pt.Y = _rect.Top + (rect.Top + rect.Bottom) / 2;
                center = pt;
                return true;
            }

            private bool WriteStruct(object value, int offset, int size)
            {
                IntPtr local = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(value, local, false);
                    UIntPtr written;
                    bool ok = Native.WriteProcessMemory(_process, new IntPtr(_memory.ToInt64() + offset), local, new UIntPtr((uint)size), out written);
                    return ok && written.ToUInt64() == (ulong)size;
                }
                finally
                {
                    Marshal.FreeHGlobal(local);
                }
            }

            private bool SendWithTimeout(uint message, IntPtr wParam, IntPtr lParam, out IntPtr result, uint timeoutMs = 250)
            {
                result = IntPtr.Zero;
                try
                {
                    return Native.SendMessageTimeout(_lv, message, wParam, lParam, Native.SMTO_ABORTIFHUNG, timeoutMs, out result) != IntPtr.Zero;
                }
                catch
                {
                    result = IntPtr.Zero;
                    return false;
                }
            }

            private object ReadStruct(int offset, Type type, int size)
            {
                IntPtr local = Marshal.AllocHGlobal(size);
                try
                {
                    UIntPtr read;
                    bool ok = Native.ReadProcessMemory(_process, new IntPtr(_memory.ToInt64() + offset), local, new UIntPtr((uint)size), out read);
                    if (!ok || read.ToUInt64() != (ulong)size) return null;
                    return Marshal.PtrToStructure(local, type);
                }
                finally
                {
                    Marshal.FreeHGlobal(local);
                }
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_memory != IntPtr.Zero)
                {
                    Native.VirtualFreeEx(_process, _memory, UIntPtr.Zero, Native.MEM_RELEASE);
                    _memory = IntPtr.Zero;
                }
                if (_process != IntPtr.Zero)
                {
                    Native.CloseHandle(_process);
                    _process = IntPtr.Zero;
                }
            }
        }
    }
}
