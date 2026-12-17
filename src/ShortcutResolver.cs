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
    }
}
