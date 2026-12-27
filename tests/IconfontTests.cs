using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using DesktopTurntable;

// Compile with src/*.cs and /main:IconfontTests (see README). Keeps all writes in a temp directory.
internal static class IconfontTests
{
    private static int _pass;
    private static int _fail;

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }

    private static object Field(object owner, string name)
    {
        return owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
    }

    private static object Invoke(object owner, string name, params object[] args)
    {
        return owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, args);
    }

    private const string SearchJson = "{\"code\":200,\"data\":{\"count\":321,\"icons\":["
        + "{\"id\":4942659,\"name\":\"设置 &amp; 工具\",\"show_svg\":\"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect width='64' height='64' rx='12' fill='#3366ff'/></svg>\",\"svg_hash\":\"abc123\",\"width\":\"1024\",\"height\":\"1024\"},"
        + "{\"id\":\"102\",\"name\":\"   \",\"show_svg\":\"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><circle cx='16' cy='16' r='10' fill='#ff8800'/></svg>\",\"svg_hash\":\"def456\",\"width\":64,\"height\":64},"
        + "{\"id\":103,\"name\":\"没有代码的条目\",\"svg_hash\":\"none\"}"
        + "]}}";

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        string tempRoot = Path.Combine(Path.GetTempPath(), "DesktopTurntableIconfontTests_" + Guid.NewGuid().ToString("N"));
        string oldIcons = CustomIcons.RootOverride;
        try
        {
            IconfontSearchResult parsed = IconfontSearch.Parse(SearchJson);
            Check(parsed.Success && parsed.Total == 321 && parsed.Icons.Count == 2, "valid search envelope maps 321 total and skips entries without SVG");
            IconfontIcon first = parsed.Icons[0];
            Check(first.Id == "4942659" && first.Name == "设置 & 工具" && first.Width == "1024" && first.Height == "1024",
                "result keeps id, decoded HTML name and dimensions");
            Check(first.SvgHash == "abc123" && first.Key == "4942659|abc123" && first.Svg.IndexOf("<svg", StringComparison.OrdinalIgnoreCase) == 0,
                "result keeps SVG markup, hash and composite key");
            IconfontIcon second = parsed.Icons[1];
            Check(second.Id == "102" && second.Name == "iconfont 102" && second.Width == "64",
                "blank name gets a friendly fallback and numeric fields are converted");

            IconfontSearchResult blankResult = IconfontSearch.Parse("{\"code\":200,\"data\":{\"count\":0,\"icons\":[]}}");
            Check(blankResult.Success && blankResult.Total == 0 && blankResult.Icons.Count == 0, "zero-result response is a successful empty result");

            IconfontSearchResult noToken = IconfontSearch.Parse("{\"code\":401,\"message\":\"no token\"}");
            Check(!noToken.Success && noToken.Error != null && noToken.Error.Contains("401"), "API error code becomes a visible error");
            IconfontSearchResult malformed = IconfontSearch.Parse("not json {");
            Check(!malformed.Success && malformed.Error != null && malformed.Error.Contains("解析"), "malformed JSON becomes a readable parse error");
            Check(!IconfontSearch.Parse("").Success && !IconfontSearch.Parse("{}").Success, "empty response and missing data are rejected");
            IconfontSearchResult noKeyword = IconfontSearch.Search("   ", 1);
            Check(!noKeyword.Success && noKeyword.Error != null && noKeyword.Error.Contains("关键词"), "empty keyword returns a validation message before networking");
            Check(IconfontSearch.HomeUrl == "https://www.iconfont.cn/" && IconfontSearch.SearchEndpoint == "https://www.iconfont.cn/api/icon/search.json"
                && IconfontSearch.DefaultPageSize == 12 && IconfontSearch.MaxPages == 100, "search constants match the public Iconfont API and UI page size");

            // Native child controls do not inherit the custom Graphics scale transform. At 150% DPI
            // the edit font must still be 15.5 logical pixels and its own preferred height must be
            // centered inside the field (the old fixed-height box drew the text near its top edge).
            float oldScale = PanelTheme.UiScale;
            PanelTheme.UiScale = 1.5f;
            try
            {
                using (IconfontSearchField field = new IconfontSearchField("搜索图标名称"))
                {
                    field.Size = new Size(PanelTheme.P(468), PanelTheme.P(44));
                    field.CreateControl();
                    field.PerformLayout();
                    TextBox input = field.Input;
                    Check(Math.Abs(input.Font.Size - 15.5f * PanelTheme.UiScale) < 0.01f,
                        "search input font follows the high-DPI UI scale instead of rendering at its unscaled size");
                    int topGap = input.Top;
                    int bottomGap = field.ClientSize.Height - input.Bottom;
                    Check(input.AutoSize && input.Height == input.PreferredHeight && topGap >= 0 && Math.Abs(topGap - bottomGap) <= 1,
                        "search input uses its preferred native height and is vertically centered in the rounded field");
                }
            }
            finally
            {
                PanelTheme.UiScale = oldScale;
            }

            // Realistic iconfont markup: class/style/currentColor, numeric attributes and trailing newline.
            string iconfontSvg = "<svg class=\"icon\" style=\"width: 1em;height: 1em;vertical-align: middle;fill: currentColor;overflow: hidden;\" viewBox=\"0 0 1024 1024\" version=\"1.1\" xmlns=\"http://www.w3.org/2000/svg\">\r\n"
                + "  <path d=\"M512 64a448 448 0 1 0 0 896 448 448 0 0 0 0-896zm0 128a320 320 0 1 1 0 640 320 320 0 0 1 0-640zm0 192a128 128 0 1 0 0 256 128 128 0 0 0 0-256z\" fill=\"currentColor\"/>\r\n"
                + "</svg>\r\n";
            string error;
            Bitmap preview = SvgRenderer.Render(iconfontSvg, 128, out error);
            bool hasOpaquePixel = false;
            if (preview != null)
            {
                for (int y = 0; y < preview.Height && !hasOpaquePixel; y++)
                    for (int x = 0; x < preview.Width; x++)
                        if (preview.GetPixel(x, y).A > 0) { hasOpaquePixel = true; break; }
                preview.Dispose();
            }
            Check(hasOpaquePixel, "an Iconfont SVG copied from the browser renders to a visible bitmap");

            Directory.CreateDirectory(tempRoot);
            CustomIcons.RootOverride = Path.Combine(tempRoot, "icons");
            string id = CustomIconLibrary.ImportSvg(iconfontSvg, "设置", out error);
            Check(!string.IsNullOrEmpty(id) && CustomIconLibrary.IsValidId(id) && File.Exists(CustomIconLibrary.FileForId(id)),
                "click-to-import path stores a real Iconfont SVG in the content-addressed library");
            List<CustomIconEntry> entries = CustomIconLibrary.ListEntries();
            Check(entries.Count == 1 && entries[0].Name == "设置" && entries[0].Id == id, "imported icon appears with its Iconfont name");
            string repeated = CustomIconLibrary.ImportSvg(iconfontSvg, "另一个名字", out error);
            entries = CustomIconLibrary.ListEntries();
            Check(repeated == id && CustomIconLibrary.ListEntries().Count == 1 && IconRepositoryIconfontName(id) == "设置",
                "importing the same result again is de-duplicated and keeps the original friendly name");
            using (Bitmap saved = CustomIconLibrary.Render(id, 64))
                Check(saved != null && saved.Width == 64 && saved.Height == 64, "imported Iconfont SVG is renderable by the library");

            using (SvgCodeDialog editor = new SvgCodeDialog())
            {
                TextBox code = (TextBox)Field(editor, "_codeBox");
                TextBox name = (TextBox)Field(editor, "_nameBox");
                Label status = (Label)Field(editor, "_status");
                PillButton save = (PillButton)Field(editor, "_saveButton");
                Check(!save.Enabled && code.Text == "", "paste-SVG editor starts with an empty code area and save disabled");
                code.Text = "<svg><rect width='10'></svg>";
                Invoke(editor, "UpdatePreview");
                Check(!save.Enabled && status.Text.Contains("无法解析") && editor.ResultSvg == null,
                    "malformed SVG keeps the save button disabled and explains the problem");
                code.Text = iconfontSvg;
                Invoke(editor, "UpdatePreview");
                Check(save.Enabled && status.Text.Contains("预览正常"), "valid pasted SVG enables save and reports a successful preview");
                name.Text = "  火箭  ";
                Invoke(editor, "SaveCode");
                Check(editor.ResultSvg == iconfontSvg.Trim() && editor.ResultName == "火箭",
                    "saving the pasted code returns trimmed SVG and the friendly name");
            }
            using (SvgCodeDialog defaults = new SvgCodeDialog(iconfontSvg))
            {
                TextBox name = (TextBox)Field(defaults, "_nameBox");
                name.Text = "   ";
                Invoke(defaults, "SaveCode");
                Check(defaults.ResultName == "iconfont 图标", "a blank friendly name falls back to a readable default");
            }

            // The Iconfont search is its own focused dialog, not a page embedded in the main
            // control panel. A navigation sidebar here wastes horizontal space and looks out of
            // place; its search row and result gallery should instead span the whole window.
            using (IconfontSearchDialog standalone = new IconfontSearchDialog())
            {
                bool hasSidebar = false;
                foreach (Control child in standalone.Controls)
                    if (child is PanelSidebar) hasSidebar = true;
                IconfontSearchField field = (IconfontSearchField)Field(standalone, "_searchField");
                IconfontResultsBoard board = (IconfontResultsBoard)Field(standalone, "_list");
                int margin = PanelTheme.P(32);
                Check(!hasSidebar, "Iconfont search is a standalone dialog with no control-panel navigation sidebar");
                Check(field.Left == margin && board.Left == margin && standalone.ClientSize.Width - board.Right == margin,
                    "Iconfont search controls start at symmetric page margins and the result gallery spans the full width");
            }

            using (IconfontSearchDialog results = new IconfontSearchDialog())
            {
                Invoke(results, "ApplyResult", "设置", parsed);
                Label status = (Label)Field(results, "_status");
                Label page = (Label)Field(results, "_pageLabel");
                PillButton previous = (PillButton)Field(results, "_previous");
                PillButton next = (PillButton)Field(results, "_next");
                Check(status.Text.Contains("321") && page.Text == "第 1 / 27 页", "search result panel shows total count and page count");
                Check(!previous.Enabled && next.Enabled && results.ImportedCount == 0, "first page offers Next only and starts with zero imports");
                Invoke(results, "OnIconClicked", parsed.Icons[0]);
                int afterFirst = CustomIconLibrary.ListEntries().Count;
                Check(results.ImportedCount == 1 && afterFirst == 2 && status.Text.Contains("已导入「设置 & 工具」"),
                    "clicking a result imports its SVG and reports the imported icon name");
                Invoke(results, "OnIconClicked", parsed.Icons[0]);
                Check(results.ImportedCount == 1 && CustomIconLibrary.ListEntries().Count == afterFirst && status.Text.Contains("已在图标仓库中"),
                    "clicking the same result again does not double-count or duplicate the file");
            }
            using (IconfontSearchDialog empty = new IconfontSearchDialog())
            {
                IconfontSearchResult failure = IconfontSearch.Parse("{\"code\":500,\"message\":\"busy\"}");
                Invoke(empty, "ApplyResult", "设置", failure);
                Label status = (Label)Field(empty, "_status");
                Check(empty.ImportedCount == 0 && status.Text.Contains("500"), "a failed search leaves the dialog usable and shows the API error");
            }
            int beforePicks = CustomIconLibrary.ListEntries().Count;
            using (IconfontSearchDialog picker = new IconfontSearchDialog(true))
            {
                Invoke(picker, "ApplyResult", "设置", parsed);
                Invoke(picker, "OnIconClicked", parsed.Icons[0]);
                Check(picker.SelectedIcon == parsed.Icons[0] && picker.DialogResult == DialogResult.OK,
                    "pick mode returns the clicked Iconfont result instead of importing it immediately");
                Check(picker.ImportedCount == 0 && CustomIconLibrary.ListEntries().Count == beforePicks,
                    "choosing an Iconfont result in pick mode leaves the local library unchanged");
            }
            using (IconDialog editor = new IconDialog(Path.Combine(tempRoot, "学习资料"), Path.Combine(tempRoot, "sample.svg")))
            {
                PillButton entry = (PillButton)Field(editor, "_iconfontButton");
                Check(entry != null && entry.Text.Contains("Iconfont"), "change-icon editor offers a direct Iconfont entry");
                Invoke(editor, "ApplyIconfontIcon", parsed.Icons[0]);
                TextBox code = (TextBox)Field(editor, "_svgBox");
                Check(code.Text == parsed.Icons[0].Svg && (string)Field(editor, "_libraryName") == parsed.Icons[0].Name,
                    "selected Iconfont markup and name populate the change-icon editor preview");
                Label status = (Label)Field(editor, "_status");
                Check(status.Text.Contains("已选用 Iconfont") && CustomIconLibrary.ListEntries().Count == beforePicks,
                    "change-icon editor reports the selection and only saves it when the user confirms");
            }
            using (PinEditDialog pinEditor = new PinEditDialog(Path.Combine(tempRoot, "学习笔记")))
            {
                PillButton entry = (PillButton)Field(pinEditor, "_iconfontButton");
                Check(entry != null && entry.Text.Contains("Iconfont"), "favorite-item editor offers a direct Iconfont entry");
                Invoke(pinEditor, "ApplyIconfontIcon", parsed.Icons[0]);
                Check((string)Field(pinEditor, "_pendingSvg") == parsed.Icons[0].Svg
                    && (string)Field(pinEditor, "_suggestedName") == parsed.Icons[0].Name
                    && (string)Field(pinEditor, "_pendingIconId") == "",
                    "selected Iconfont becomes a pending favorite-item icon rather than an existing library id");
                Label status = (Label)Field(pinEditor, "_status");
                Check(status.Text.Contains("已从 Iconfont 选择") && CustomIconLibrary.ListEntries().Count == beforePicks,
                    "favorite-item editor reports the selection and leaves the library unchanged until save");
            }
            return _fail == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine("  FAIL unexpected exception: " + ex);
            return 1;
        }
        finally
        {
            CustomIcons.RootOverride = oldIcons;
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            Console.WriteLine("IconfontTests: " + _pass + " passed, " + _fail + " failed");
        }
    }

    private static string IconRepositoryIconfontName(string id)
    {
        foreach (CustomIconEntry entry in CustomIconLibrary.ListEntries())
            if (entry.Id == id) return entry.Name;
        return null;
    }
}
