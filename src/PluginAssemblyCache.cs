using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace DesktopTurntable
{
    // .NET Framework keeps assemblies loaded for the lifetime of the AppDomain.
    // Reuse identical images across rescans, while still creating fresh plugin instances.
    internal static class PluginAssemblyCache
    {
        private static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>();

        public static Assembly Load(string path)
        {
            byte[] image = File.ReadAllBytes(path);
            string key;
            using (SHA256 sha = SHA256.Create())
                key = Convert.ToBase64String(sha.ComputeHash(image));

            lock (Loaded)
            {
                Assembly assembly;
                if (!Loaded.TryGetValue(key, out assembly))
                {
                    // Loading bytes keeps the file replaceable while the tray app is running.
                    assembly = Assembly.Load(image);
                    Loaded.Add(key, assembly);
                }
                return assembly;
            }
        }
    }
}
