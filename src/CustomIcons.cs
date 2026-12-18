using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>
    /// Stores per-folder / per-link custom SVG icons as hashed SVG files under
    /// %LOCALAPPDATA%\DesktopTurntable\icons. The key is the normalized full path of the
    /// desktop folder or .lnk shortcut, so no extra path mapping file is needed.
    /// </summary>
    public static class CustomIcons
    {
        private static string _rootOverride;

        /// <summary>Test hook: when set, icons are stored in this directory instead of LocalAppData.</summary>
        public static string RootOverride
        {
            get { return _rootOverride; }
            set { _rootOverride = value; }
        }

        public static string IconsDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(_rootOverride)) return _rootOverride;
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
                return Path.Combine(Path.Combine(local, "DesktopTurntable"), "icons");
            }
        }

        public static string GetSvgFile(string path)
        {
            string key = NormalizeKey(path);
            if (key == null) return null;
            return Path.Combine(IconsDirectory, Hash(key) + ".svg");
        }

        public static bool HasCustomIcon(string path)
        {
            try
            {
                string file = GetSvgFile(path);
                return file != null && File.Exists(file);
            }
            catch { return false; }
        }

        public static string ReadSvg(string path)
        {
            try
            {
                string file = GetSvgFile(path);
                if (file == null || !File.Exists(file)) return null;
                return File.ReadAllText(file, Encoding.UTF8);
            }
            catch { return null; }
        }

        public static bool SaveSvg(string path, string svgText, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path)) { error = "路径为空。"; return false; }
            if (string.IsNullOrEmpty(svgText) || svgText.Trim().Length == 0) { error = "SVG 内容为空。"; return false; }
            try
            {
                string file = GetSvgFile(path);
                string dir = Path.GetDirectoryName(file);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, svgText.Trim(), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
                return true;
            }
            catch (Exception ex)
            {
                error = "保存自定义图标失败：" + ex.Message;
                return false;
            }
        }

        public static bool Remove(string path)
        {
            try
            {
                string file = GetSvgFile(path);
                if (file == null) return false;
                if (File.Exists(file)) File.Delete(file);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Renders the stored SVG icon for path at the requested square size; null if none or invalid.</summary>
        public static Bitmap RenderForPath(string path, int size)
        {
            try
            {
                string file = GetSvgFile(path);
                if (file == null || !File.Exists(file)) return null;
                return SvgRenderer.RenderFile(file, size);
            }
            catch { return null; }
        }

        private static string NormalizeKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                string full = Path.GetFullPath(path);
                if (full.Length > 3) full = full.TrimEnd('\\', '/');
                return full.ToLowerInvariant();
            }
            catch { return null; }
        }

        private static string Hash(string text)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
