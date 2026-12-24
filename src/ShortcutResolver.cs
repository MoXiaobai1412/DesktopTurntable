using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>Resolves .lnk shortcuts on the desktop to a folder that can be shown in the wheel.</summary>
    internal static class ShortcutResolver
    {
        [ComImport]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            [PreserveSig]
            int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            [PreserveSig]
            int GetIDList(out IntPtr ppidl);
            [PreserveSig]
            int SetIDList(IntPtr pidl);
            [PreserveSig]
            int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            [PreserveSig]
            int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            [PreserveSig]
            int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            [PreserveSig]
            int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            [PreserveSig]
            int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            [PreserveSig]
            int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            [PreserveSig]
            int GetHotkey(out short pwHotkey);
            [PreserveSig]
            int SetHotkey(short wHotkey);
            [PreserveSig]
            int GetShowCmd(out int piShowCmd);
            [PreserveSig]
            int SetShowCmd(int iShowCmd);
            [PreserveSig]
            int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            [PreserveSig]
            int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            [PreserveSig]
            int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            [PreserveSig]
            int Resolve(IntPtr hwnd, uint fFlags);
            [PreserveSig]
            int SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport]
        [Guid("0000010b-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            [PreserveSig]
            int GetClassID(out Guid pClassID);
            [PreserveSig]
            int IsDirty();
            [PreserveSig]
            int Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            [PreserveSig]
            int Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
            [PreserveSig]
            int SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            [PreserveSig]
            int GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }

        /// <summary>
        /// Reads the target path of a .lnk file. Returns "" for anything unreadable.
        /// </summary>
        public static string ResolveLinkTarget(string linkPath)
        {
            object link = null;
            try
            {
                Type type = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"));
                if (type == null) return "";
                link = Activator.CreateInstance(type);
                IPersistFile file = (IPersistFile)link;
                if (file.Load(linkPath, 0) != 0) return "";
                IShellLinkW shellLink = (IShellLinkW)link;
                StringBuilder sb = new StringBuilder(1024);
                if (shellLink.GetPath(sb, sb.Capacity, IntPtr.Zero, 0) != 0) return "";
                return sb.ToString();
            }
            catch
            {
                return "";
            }
            finally
            {
                try
                {
                    if (link != null) Marshal.FinalReleaseComObject(link);
                }
                catch { }
            }
        }

        /// <summary>Creates a real Windows .lnk shortcut pointing at a file or directory.</summary>
        public static bool CreateShortcut(string linkPath, string targetPath, out string error)
        {
            error = null;
            object link = null;
            try
            {
                Type type = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"));
                if (type == null) { error = "无法创建 Windows 快捷方式对象。"; return false; }
                link = Activator.CreateInstance(type);
                IShellLinkW shellLink = (IShellLinkW)link;
                int hr = shellLink.SetPath(targetPath);
                if (hr != 0) { error = "无法设置快捷方式的目标路径。"; return false; }
                string workDir = Directory.Exists(targetPath) ? targetPath : Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(workDir)) shellLink.SetWorkingDirectory(workDir);
                IPersistFile file = (IPersistFile)link;
                if (file.Save(linkPath, true) != 0) { error = "无法写入快捷方式文件。"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = "创建快捷方式失败：" + ex.Message;
                return false;
            }
            finally
            {
                try
                {
                    if (link != null) Marshal.FinalReleaseComObject(link);
                }
                catch { }
            }
        }

        /// <summary>
        /// For a desktop shortcut: only a shortcut whose target really is a directory can be
        /// expanded (the wheel shows that folder). Shortcuts to files, programs, documents,
        /// URLs or anything else return null and are ignored by the wheel.
        /// </summary>
        public static string ResolveFolder(string linkPath)
        {
            string target = ResolveLinkTarget(linkPath);
            if (string.IsNullOrEmpty(target)) return null;
            for (int depth = 0; depth < 4; depth++)
            {
                try
                {
                    if (Directory.Exists(target))
                    {
                        return Path.GetFullPath(target);
                    }
                    if (string.Equals(Path.GetExtension(target), ".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                    {
                        string next = ResolveLinkTarget(target);
                        if (string.IsNullOrEmpty(next)) return null;
                        target = next;
                        continue;
                    }
                    return null;
                }
                catch
                {
                    return null;
                }
            }
            return null;
        }

        /// <summary>Reads the icon location stored in a .lnk (empty location means the default icon).</summary>
        public static bool TryGetIconLocation(string linkPath, out string location, out int index)
        {
            location = "";
            index = 0;
            object link = null;
            try
            {
                Type type = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"));
                if (type == null) return false;
                link = Activator.CreateInstance(type);
                IPersistFile file = (IPersistFile)link;
                if (file.Load(linkPath, 0) != 0) return false;
                IShellLinkW shellLink = (IShellLinkW)link;
                StringBuilder sb = new StringBuilder(1024);
                int iconIndex;
                if (shellLink.GetIconLocation(sb, sb.Capacity, out iconIndex) != 0) return false;
                location = sb.ToString();
                index = iconIndex;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                try
                {
                    if (link != null) Marshal.FinalReleaseComObject(link);
                }
                catch { }
            }
        }

        /// <summary>Sets the icon location of a .lnk and saves it. An empty location restores the target's own icon.</summary>
        public static bool SetIconLocation(string linkPath, string location, int index)
        {
            object link = null;
            try
            {
                Type type = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"));
                if (type == null) return false;
                link = Activator.CreateInstance(type);
                IPersistFile file = (IPersistFile)link;
                if (file.Load(linkPath, 0) != 0) return false;
                IShellLinkW shellLink = (IShellLinkW)link;
                if (shellLink.SetIconLocation(location ?? "", index) != 0) return false;
                if (file.Save(linkPath, true) != 0) return false;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                try
                {
                    if (link != null) Marshal.FinalReleaseComObject(link);
                }
                catch { }
            }
        }
    }
}
