using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;

namespace DesktopTurntable
{
    /// <summary>
    /// Declarative description of one setting a plugin exposes for editing in the control panel.
    /// Return these from <see cref="WheelExpansion.GetParameters"/>; values are stored per expansion id.
    /// </summary>
    public sealed class WheelPluginParameter
    {
        /// <summary>Stable identifier used with <see cref="WheelExpansion.GetParameterValue"/>, e.g. "baseUrl".</summary>
        public string Key { get; set; }
        /// <summary>Label shown in the control panel.</summary>
        public string Label { get; set; }
        /// <summary>Optional help text shown below the label.</summary>
        public string Description { get; set; }
        /// <summary>Optional hint shown while the input is empty.</summary>
        public string Placeholder { get; set; }
        /// <summary>Value returned until the user saves a different value. Defaults to an empty string.</summary>
        public string DefaultValue { get; set; }
        /// <summary>Mask the input in the control panel (use for API keys and other credentials).</summary>
        public bool IsSecret { get; set; }
        /// <summary>Reject saving when this field is blank.</summary>
        public bool Required { get; set; }
        /// <summary>Maximum number of characters accepted by the editor; 0 means the editor default.</summary>
        public int MaxLength { get; set; }
        public int? Minimum { get; set; }
        public int? Maximum { get; set; }
    }

    /// <summary>The declared parameters of one expansion, ready for display in a dialog.</summary>
    internal sealed class PluginParameterSection
    {
        public string PluginId;
        public string PluginName;
        public List<WheelPluginParameter> Parameters;

        public PluginParameterSection(string pluginId, string pluginName, List<WheelPluginParameter> parameters)
        {
            PluginId = pluginId ?? "";
            PluginName = string.IsNullOrEmpty(pluginName) ? PluginId : pluginName;
            Parameters = parameters ?? new List<WheelPluginParameter>();
        }
    }

    /// <summary>
    /// Persistent, per-user storage for plugin parameters. Values are stored by expansion id in
    /// %LOCALAPPDATA%\DesktopTurntable\plugin-parameters.xml and are available immediately to
    /// <see cref="WheelExpansion.GetParameterValue"/> without restarting the app.
    /// </summary>
    public static class WheelPluginSettings
    {
        private const int MaxParameterLength = 8192;
        private static readonly object SyncRoot = new object();
        private static Dictionary<string, Dictionary<string, string>> _values;
        private static string _loadedPath;

        /// <summary>Overrides the XML file path (used by isolated tests).</summary>
        public static string StoragePathOverride;

        public static string StoragePath
        {
            get
            {
                if (!string.IsNullOrEmpty(StoragePathOverride)) return StoragePathOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DesktopTurntable", "plugin-parameters.xml");
            }
        }

        /// <summary>
        /// Reads a saved value, or <paramref name="defaultValue"/> when no value has been saved.
        /// A value saved as an empty string stays empty instead of falling back to the default.
        /// </summary>
        public static string GetValue(string pluginId, string key, string defaultValue)
        {
            string value;
            if (TryGetValue(pluginId, key, out value)) return value;
            return defaultValue ?? "";
        }

        public static bool TryGetValue(string pluginId, string key, out string value)
        {
            value = null;
            string id = NormalizePart(pluginId);
            string name = NormalizePart(key);
            if (id.Length == 0 || name.Length == 0) return false;
            lock (SyncRoot)
            {
                EnsureLoadedLocked();
                Dictionary<string, string> fields;
                if (!_values.TryGetValue(id, out fields)) return false;
                return fields.TryGetValue(name, out value);
            }
        }

        /// <summary>Stores one value and persists all plugin parameters atomically. Returns false on I/O failure.</summary>
        public static bool SetValue(string pluginId, string key, string value)
        {
            string id = NormalizePart(pluginId);
            string name = NormalizePart(key);
            if (id.Length == 0 || name.Length == 0) return false;
            string next = value ?? "";
            if (next.Length > MaxParameterLength) return false;
            lock (SyncRoot)
            {
                EnsureLoadedLocked();
                Dictionary<string, string> fields;
                bool hadFields = _values.TryGetValue(id, out fields);
                if (!hadFields)
                {
                    fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _values[id] = fields;
                }
                string oldValue;
                bool hadValue = fields.TryGetValue(name, out oldValue);
                if (hadValue && string.Equals(oldValue, next, StringComparison.Ordinal)) return true;
                fields[name] = next;
                if (SaveLocked()) return true;
                if (hadValue) fields[name] = oldValue; else fields.Remove(name);
                if (!hadFields && fields.Count == 0) _values.Remove(id);
                return false;
            }
        }

        /// <summary>Drops the in-memory cache so the next call reads the XML file again.</summary>
        internal static void ResetCache()
        {
            lock (SyncRoot)
            {
                _values = null;
                _loadedPath = null;
            }
        }

        internal static List<WheelPluginParameter> NormalizeParameters(IList<WheelPluginParameter> declared)
        {
            List<WheelPluginParameter> result = new List<WheelPluginParameter>();
            if (declared == null) return result;
            HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < declared.Count; i++)
            {
                WheelPluginParameter source = declared[i];
                if (source == null) continue;
                string key = NormalizePart(source.Key);
                if (key.Length == 0 || !keys.Add(key)) continue;
                string label = (source.Label ?? "").Trim();
                if (label.Length == 0) label = key;
                int maxLength = source.MaxLength;
                if (maxLength < 0) maxLength = 0;
                if (maxLength > MaxParameterLength) maxLength = MaxParameterLength;
                WheelPluginParameter parameter = new WheelPluginParameter();
                parameter.Key = key;
                parameter.Label = label;
                parameter.Description = (source.Description ?? "").Trim();
                parameter.Placeholder = (source.Placeholder ?? "").Trim();
                parameter.DefaultValue = source.DefaultValue ?? "";
                parameter.IsSecret = source.IsSecret;
                parameter.Required = source.Required;
                parameter.MaxLength = maxLength;
                parameter.Minimum = source.Minimum;
                parameter.Maximum = source.Maximum;
                result.Add(parameter);
            }
            return result;
        }

        private static string NormalizePart(string text)
        {
            return (text ?? "").Trim();
        }

        private static void EnsureLoadedLocked()
        {
            string path = StoragePath;
            if (_values != null && string.Equals(_loadedPath, path, StringComparison.OrdinalIgnoreCase)) return;
            _loadedPath = path;
            _values = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return;
                XmlDocument document = new XmlDocument();
                document.XmlResolver = null;
                XmlReaderSettings readerSettings = new XmlReaderSettings();
                readerSettings.DtdProcessing = DtdProcessing.Prohibit;
                readerSettings.XmlResolver = null;
                using (XmlReader reader = XmlReader.Create(path, readerSettings)) document.Load(reader);
                XmlElement root = document.DocumentElement;
                if (root == null) return;
                foreach (XmlNode pluginNode in root.SelectNodes("plugin"))
                {
                    XmlElement plugin = pluginNode as XmlElement;
                    if (plugin == null) continue;
                    string id = NormalizePart(plugin.GetAttribute("id"));
                    if (id.Length == 0) continue;
                    Dictionary<string, string> fields;
                    if (!_values.TryGetValue(id, out fields))
                    {
                        fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        _values[id] = fields;
                    }
                    foreach (XmlNode parameterNode in plugin.SelectNodes("parameter"))
                    {
                        XmlElement parameter = parameterNode as XmlElement;
                        if (parameter == null) continue;
                        string key = NormalizePart(parameter.GetAttribute("key"));
                        if (key.Length == 0) continue;
                        string value = parameter.InnerText ?? "";
                        if (value.Length > MaxParameterLength) value = value.Substring(0, MaxParameterLength);
                        fields[key] = value;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Debug("Read plugin parameters failed: " + ex.Message);
                _values = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private static bool SaveLocked()
        {
            string path = StoragePath;
            string temp = path + ".tmp";
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                XmlWriterSettings writerSettings = new XmlWriterSettings();
                writerSettings.Indent = true;
                writerSettings.Encoding = new UTF8Encoding(false);
                writerSettings.NewLineChars = "\r\n";
                using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (XmlWriter writer = XmlWriter.Create(stream, writerSettings))
                {
                    writer.WriteStartDocument();
                    writer.WriteStartElement("plugin-parameters");
                    writer.WriteAttributeString("version", "1");
                    List<string> ids = new List<string>(_values.Keys);
                    ids.Sort(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < ids.Count; i++)
                    {
                        Dictionary<string, string> fields = _values[ids[i]];
                        if (fields.Count == 0) continue;
                        writer.WriteStartElement("plugin");
                        writer.WriteAttributeString("id", ids[i]);
                        List<string> keys = new List<string>(fields.Keys);
                        keys.Sort(StringComparer.OrdinalIgnoreCase);
                        for (int k = 0; k < keys.Count; k++)
                        {
                            writer.WriteStartElement("parameter");
                            writer.WriteAttributeString("key", keys[k]);
                            writer.WriteString(fields[keys[k]] ?? "");
                            writer.WriteEndElement();
                        }
                        writer.WriteEndElement();
                    }
                    writer.WriteEndElement();
                    writer.WriteEndDocument();
                }
                if (File.Exists(path))
                {
                    try { File.Replace(temp, path, null, true); }
                    catch
                    {
                        File.Delete(path);
                        File.Move(temp, path);
                    }
                }
                else File.Move(temp, path);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Debug("Save plugin parameters failed: " + ex.Message);
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return false;
            }
        }
    }
}
