using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using DesktopTurntable;

internal static class PluginParameterTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("  PASS " + name); }
        else { _failed++; Console.WriteLine("  FAIL " + name); }
    }

    /// <summary>A source-compatible WheelExpansion that declares the two settings a translator needs.</summary>
    private sealed class TranslatorExpansion : WheelExpansion
    {
        public override string Id { get { return "translate-demo"; } }
        public override string DisplayName { get { return "翻译演示"; } }
        public override bool Matches(WheelExpansionContext context) { return false; }
        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context) { return null; }
        public override IList<WheelPluginParameter> GetParameters()
        {
            return new List<WheelPluginParameter>
            {
                new WheelPluginParameter { Key = "baseUrl", Label = "Base URL", Description = "兼容 OpenAI 的接口地址", Placeholder = "https://api.example.com/v1", DefaultValue = "https://api.example.com/v1", Required = true },
                new WheelPluginParameter { Key = "apiKey", Label = "API Key", Description = "仅保存在本机；留空表示使用默认值", IsSecret = true, Required = true },
                new WheelPluginParameter { Key = "baseUrl", Label = "重复项应被忽略" }
            };
        }
        public string BaseUrl { get { return GetParameterValue("baseUrl"); } }
        public string ApiKey { get { return GetParameterValue("apiKey"); } }
    }

    private static int Main()
    {
        Console.WriteLine("PluginParameterTests");
        string root = Path.Combine(Path.GetTempPath(), "dt-plugin-param-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "plugin-parameters.xml");
        string oldOverride = WheelPluginSettings.StoragePathOverride;
        try
        {
            WheelPluginSettings.StoragePathOverride = file;
            WheelPluginSettings.ResetCache();
            TranslatorExpansion translator = new TranslatorExpansion();

            Check(translator.BaseUrl == "https://api.example.com/v1", "declared default is used before the user saves anything");
            Check(translator.ApiKey == "", "missing default falls back to an empty string");
            Check(translator.GetParameterValue("not-declared") == "", "unknown parameter returns an empty string");
            Check(!File.Exists(file), "reading defaults does not create the storage file");

            Check(WheelPluginSettings.SetValue("translate-demo", "baseUrl", "https://openrouter.ai/api/v1"), "SetValue saves a URL");
            Check(WheelPluginSettings.SetValue("translate-demo", "apiKey", "sk-test-a&b<c>\"'"), "SetValue saves special characters and a key");
            Check(translator.BaseUrl == "https://openrouter.ai/api/v1", "plugin reads saved Base URL immediately");
            Check(translator.ApiKey == "sk-test-a&b<c>\"'", "plugin reads saved API Key immediately");
            Check(WheelPluginSettings.SetValue("another-plugin", "apiKey", "other-key"), "a second expansion stores the same key independently");
            Check(translator.ApiKey == "sk-test-a&b<c>\"'", "same-named parameters stay isolated by expansion id");
            Check(WheelPluginSettings.SetValue("TRANSLATE-DEMO", "APIKEY", "sk-updated"), "ids and keys are case-insensitive");
            Check(translator.ApiKey == "sk-updated", "updating with different casing is visible to the plugin");
            Check(WheelPluginSettings.SetValue("translate-demo", "baseUrl", "https://example.test/v1?a=1&b=2"), "targeted update keeps other fields");
            Check(translator.ApiKey == "sk-updated", "updating one field does not disturb another field");

            Check(File.Exists(file), "parameter XML file is created on first save");
            byte[] bytes = File.ReadAllBytes(file);
            Check(bytes.Length > 3 && !(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF), "parameter XML is UTF-8 without a BOM");
            string xml = Encoding.UTF8.GetString(bytes);
            Check(xml.Contains("<plugin-parameters") && xml.Contains("translate-demo") && xml.Contains("another-plugin"), "XML contains both expansions");
            Check(File.Exists(file + ".tmp") == false, "atomic save leaves no temporary file behind");

            WheelPluginSettings.ResetCache();
            TranslatorExpansion reopened = new TranslatorExpansion();
            Check(reopened.BaseUrl == "https://example.test/v1?a=1&b=2", "Base URL survives a fresh read (XML round-trip)");
            Check(reopened.ApiKey == "sk-updated", "API Key survives a fresh read");
            Check(WheelPluginSettings.GetValue("another-plugin", "apiKey", "") == "other-key", "other expansion survives a fresh read");

            Check(WheelPluginSettings.SetValue("translate-demo", "baseUrl", ""), "an explicitly empty value can be saved");
            string stored;
            Check(WheelPluginSettings.TryGetValue("translate-demo", "baseUrl", out stored) && stored == "", "empty saved value is distinguishable from an unset value");
            Check(reopened.BaseUrl == "", "saved empty value does not fall back to the declared default");
            Check(WheelPluginSettings.SetValue("translate-demo", "baseUrl", "https://example.test/v1"), "URL can be restored after clearing");
            WheelPluginSettings.ResetCache();
            Check(reopened.BaseUrl == "https://example.test/v1", "restored URL persists");

            Check(!WheelPluginSettings.SetValue("", "x", "v"), "blank plugin id is rejected");
            Check(!WheelPluginSettings.SetValue("id", " ", "v"), "blank parameter key is rejected");
            Check(!WheelPluginSettings.SetValue("id", "long", new string('x', 8193)), "overlong parameter value is rejected");
            string untouched;
            Check(!WheelPluginSettings.TryGetValue("id", "long", out untouched), "rejected overlong value is not stored");
            Check(!WheelPluginSettings.TryGetValue("", "x", out untouched), "TryGetValue rejects a blank id");

            List<WheelPluginParameter> normalized = WheelPluginSettings.NormalizeParameters(translator.GetParameters());
            Check(normalized.Count == 2 && normalized[0].Key == "baseUrl" && normalized[1].Key == "apiKey", "duplicate declaration keys are removed, preserving the first");
            Check(normalized[0].Label == "Base URL" && normalized[1].IsSecret && normalized[1].Required, "valid declaration metadata is preserved");
            List<WheelPluginParameter> edge = WheelPluginSettings.NormalizeParameters(new List<WheelPluginParameter>
            {
                null,
                new WheelPluginParameter { Key = "  ", Label = "ignored" },
                new WheelPluginParameter { Key = " token ", Label = "  ", MaxLength = -4, DefaultValue = null },
                new WheelPluginParameter { Key = "TOKEN", Label = "duplicate" },
                new WheelPluginParameter { Key = "huge", MaxLength = 999999 }
            });
            Check(edge.Count == 2 && edge[0].Key == "token" && edge[0].Label == "token" && edge[0].MaxLength == 0 && edge[0].DefaultValue == "", "normalization trims ids, supplies labels/defaults and clamps negative limits");
            Check(edge[1].MaxLength == 8192, "normalization caps excessive length at the storage limit");

            string validBackup = File.ReadAllText(file, Encoding.UTF8);
            File.WriteAllText(file, "<plugin-parameters><broken", Encoding.UTF8);
            WheelPluginSettings.ResetCache();
            Check(translator.BaseUrl == "https://api.example.com/v1", "malformed XML is ignored and declared defaults remain usable");
            Check(WheelPluginSettings.SetValue("translate-demo", "apiKey", "sk-recovered"), "saving replaces a malformed file instead of failing forever");
            WheelPluginSettings.ResetCache();
            Check(translator.ApiKey == "sk-recovered" && translator.BaseUrl == "https://api.example.com/v1", "file rewritten after corruption is readable");
            File.WriteAllText(file, validBackup, Encoding.UTF8);
            WheelPluginSettings.ResetCache();
            Check(translator.BaseUrl == "https://example.test/v1" && translator.ApiKey == "sk-updated", "valid backup restored before dialog tests");

            List<PluginParameterSection> sections = new List<PluginParameterSection>();
            sections.Add(new PluginParameterSection(translator.Id, translator.DisplayName, normalized));
            using (PluginParameterDialog dialog = new PluginParameterDialog("翻译演示", sections))
            {
                Check(dialog.EditorCount == 2, "dialog creates one editor per normalized parameter");
                Check(dialog.GetEditorValue("translate-demo", "baseUrl") == "https://example.test/v1", "dialog loads saved Base URL");
                Check(dialog.GetEditorValue("translate-demo", "apiKey") == "sk-updated", "dialog loads saved API Key");
                Check(dialog.IsEditorMasked("translate-demo", "apiKey"), "API Key editor is masked by default");
                Check(!dialog.IsEditorMasked("translate-demo", "baseUrl"), "non-secret Base URL editor is visible");
                Check(dialog.ToggleEditorMask("translate-demo", "apiKey") && !dialog.IsEditorMasked("translate-demo", "apiKey"), "reveal button temporarily unmasks the API Key");
                Check(dialog.ToggleEditorMask("translate-demo", "apiKey") && dialog.IsEditorMasked("translate-demo", "apiKey"), "reveal button can mask the API Key again");
                Check(!dialog.ToggleEditorMask("translate-demo", "baseUrl"), "non-secret fields have no reveal toggle");

                dialog.SetEditorValue("translate-demo", "baseUrl", " ");
                Check(!dialog.Submit() && !dialog.Saved && dialog.Visible == false, "blank required field rejects saving");
                Check(translator.BaseUrl == "https://example.test/v1", "rejected required edit leaves the stored Base URL unchanged");
                dialog.SetEditorValue("translate-demo", "baseUrl", "https://ui.example/v1");
                dialog.SetEditorValue("translate-demo", "apiKey", new string('k', 8193));
                Check(!dialog.Submit() && translator.ApiKey == "sk-updated", "overlong editor value is rejected without partial save");
                dialog.SetEditorValue("translate-demo", "apiKey", "sk-from-dialog");
                Check(dialog.Submit() && dialog.Saved, "valid dialog values save");
                Check(translator.BaseUrl == "https://ui.example/v1" && translator.ApiKey == "sk-from-dialog", "dialog changes are visible to the live plugin instance");
                WheelPluginSettings.ResetCache();
                TranslatorExpansion afterDialog = new TranslatorExpansion();
                Check(afterDialog.BaseUrl == "https://ui.example/v1" && afterDialog.ApiKey == "sk-from-dialog", "dialog changes survive a fresh read");
            }

            // A second section with another expansion's same-named key must not overwrite the first.
            WheelPluginSettings.SetValue("second-translator", "apiKey", "second-key");
            List<PluginParameterSection> two = new List<PluginParameterSection>();
            two.Add(new PluginParameterSection("translate-demo", "翻译演示", normalized));
            two.Add(new PluginParameterSection("second-translator", "第二个翻译", normalized));
            using (PluginParameterDialog dialog = new PluginParameterDialog("插件参数", two))
            {
                Check(dialog.EditorCount == 4, "multiple expansion sections create separate editors");
                Check(dialog.GetEditorValue("translate-demo", "apiKey") == "sk-from-dialog" && dialog.GetEditorValue("second-translator", "apiKey") == "second-key", "same-named keys in two sections load from their own expansion");
                dialog.SetEditorValue("second-translator", "apiKey", "second-new");
                dialog.SetEditorValue("translate-demo", "apiKey", "first-new");
                Check(dialog.Submit(), "multi-section dialog saves");
                Check(WheelPluginSettings.GetValue("translate-demo", "apiKey", "") == "first-new" && WheelPluginSettings.GetValue("second-translator", "apiKey", "") == "second-new", "multi-section dialog stores each field under its own expansion id");
            }

            string blockedParent = Path.Combine(root, "not-a-directory");
            File.WriteAllText(blockedParent, "x");
            string oldKey = WheelPluginSettings.GetValue("translate-demo", "apiKey", "");
            WheelPluginSettings.StoragePathOverride = Path.Combine(blockedParent, "params.xml");
            WheelPluginSettings.ResetCache();
            Check(!WheelPluginSettings.SetValue("translate-demo", "apiKey", "cannot-write"), "write failure is reported as false");
            Check(WheelPluginSettings.GetValue("translate-demo", "apiKey", "fallback") == "fallback", "failed first write does not pretend the value was persisted");
            WheelPluginSettings.StoragePathOverride = file;
            WheelPluginSettings.ResetCache();
            Check(WheelPluginSettings.GetValue("translate-demo", "apiKey", "") == oldKey, "failed write to another path leaves the real parameter file intact");
        }
        catch (Exception ex)
        {
            Check(false, "unexpected exception: " + ex);
        }
        finally
        {
            WheelPluginSettings.StoragePathOverride = oldOverride;
            WheelPluginSettings.ResetCache();
            try { Directory.Delete(root, true); } catch { }
        }
        Console.WriteLine();
        Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
