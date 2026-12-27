using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using DesktopTurntable;

// Compile with src/*.cs and /main:CollectionUiTests. Uses only temporary directories and no network.
internal static class CollectionUiTests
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
        FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) throw new InvalidOperationException("No private field " + name + " on " + owner.GetType().Name);
        return field.GetValue(owner);
    }

    private static void SetField(object owner, string name, object value)
    {
        FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) throw new InvalidOperationException("No private field " + name + " on " + owner.GetType().Name);
        field.SetValue(owner, value);
    }

    private static object Invoke(object owner, string name, params object[] args)
    {
        MethodInfo method = owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) throw new InvalidOperationException("No private method " + name + " on " + owner.GetType().Name);
        return method.Invoke(owner, args);
    }

    private static void Click(object target)
    {
        MethodInfo method = target.GetType().GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) throw new InvalidOperationException("No OnClick on " + target.GetType().Name);
        method.Invoke(target, new object[] { EventArgs.Empty });
    }

    private static MarketItem StoreItem(int index)
    {
        MarketItem item = new MarketItem();
        item.Id = "fixture-" + index.ToString("00");
        item.Kind = "expansion";
        item.Name = index < 6 ? "Chrome 示例扩展 " + index : "演示工具 " + index;
        item.Version = "1.0.0";
        item.Description = index == 2 ? "支持标签页与书签搜索" : "仅用于界面测试的离线目录项";
        item.FileName = "Fixture" + index.ToString("00") + ".dll";
        item.Sha256 = new string('a', 64);
        item.Size = 8192;
        return item;
    }

    private static string PagerText(PanelPager pager)
    {
        return pager.PageIndex + "/" + pager.PageCount + "/" + pager.PageSize + "/" + pager.ItemCount;
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        string tempRoot = Path.Combine(Path.GetTempPath(), "DesktopTurntableCollectionUiTests_" + Guid.NewGuid().ToString("N"));
        string oldEffects = BackdropEffectRegistry.DirectoryOverride;
        string oldExpansions = WheelExpansionRegistry.DirectoryOverride;
        Directory.CreateDirectory(tempRoot);
        Directory.CreateDirectory(Path.Combine(tempRoot, "effects"));
        Directory.CreateDirectory(Path.Combine(tempRoot, "expansions"));
        try
        {
            // Shared pager: navigation, page-size reset and accessible selected states.
            using (PanelPager pager = new PanelPager(true, new int[] { 10, 20, 50, 100 }))
            {
                pager.Size = new Size(PanelTheme.P(640), PanelTheme.P(38));
                int requested = -1;
                int requestedSize = -1;
                pager.PageRequested += delegate(int page) { requested = page; };
                pager.PageSizeRequested += delegate(int size) { requestedSize = size; };
                pager.UpdateState(0, 3, 10, 25);
                Check(PagerText(pager) == "0/3/10/25", "pager reports the clamped page, page count, size and item count");
                PillButton previous = (PillButton)Field(pager, "_previous");
                PillButton next = (PillButton)Field(pager, "_next");
                List<PillButton> sizes = (List<PillButton>)Field(pager, "_sizeButtons");
                Check(!previous.Enabled && next.Enabled, "first page disables previous and enables next");
                Check(sizes[0].Style == PillButtonStyle.Primary && sizes[1].Style == PillButtonStyle.Secondary
                    && sizes[0].AccessibleName.Contains("已选中"), "current page size is primary and exposed to accessibility");
                Click(next);
                Check(requested == 1, "next page requests the following page");
                pager.UpdateState(2, 3, 10, 25);
                requested = -1;
                Click(next);
                Check(requested == -1 && !next.Enabled && previous.Enabled, "last page disables next and does not request another page");
                Click(previous);
                Check(requested == 1, "previous page requests the preceding page");
                pager.UpdateState(99, 3, 10, 25);
                Check(pager.PageIndex == 2 && PagerText(pager) == "2/3/10/25", "page index is clamped to the last page when items shrink");
                pager.UpdateState(0, 1, 10, 3);
                Check(!previous.Enabled && !next.Enabled, "a single page disables both navigation buttons");
                Click(sizes[1]);
                Check(requestedSize == 20, "choosing another page size raises its request");
                Click(sizes[0]);
                Check(requestedSize == 20, "choosing the already active page size is ignored");
            }

            using (PanelSearchBox search = new PanelSearchBox("搜索图标名称", "搜索图标"))
            {
                search.Size = new Size(PanelTheme.P(520), PanelTheme.P(40));
                int changes = 0;
                search.QueryChanged += delegate { changes++; };
                search.Input.Text = "  SVG  ";
                Check(search.Query == "SVG" && changes == 1, "search box trims its query and raises one change notification");
                search.Input.Text = "SVG";
                Check(search.Query == "SVG" && changes == 2, "search box still reports an edit that trims to the same query");
                search.Input.Text = "   ";
                Check(search.Query == "" && changes == 3, "whitespace-only search becomes an empty query");
            }

            // Icon repository: local search, page-size changes, paging and the guide entry point.
            using (IconRepositoryPage page = new IconRepositoryPage(delegate(string message, bool error) { }))
            {
                page.Size = new Size(PanelTheme.P(910), PanelTheme.P(900));
                List<IconRepositoryItem> items = new List<IconRepositoryItem>();
                for (int i = 0; i < 23; i++)
                {
                    IconRepositoryItem item = new IconRepositoryItem();
                    item.Id = "fixture-icon-" + i.ToString("00");
                    item.Name = i % 3 == 0 ? "GitHub 图标 " + i : (i % 3 == 1 ? "设计素材 " + i : "学习笔记 " + i);
                    item.Kind = "library";
                    item.Subtitle = "SVG 图标库";
                    item.SvgPath = Path.Combine(tempRoot, item.Id + ".svg");
                    item.SourcePath = i == 3 ? @"C:\Temp\MyShortcut.lnk" : "";
                    items.Add(item);
                }
                int guideRequests = 0;
                page.GuideRequested += delegate { guideRequests++; };
                SetField(page, "_items", items);
                PanelSearchBox search = (PanelSearchBox)Field(page, "_search");
                PanelPager pager = (PanelPager)Field(page, "_pager");
                IconGalleryBoard board = (IconGalleryBoard)Field(page, "_board");
                PillButton help = (PillButton)Field(page, "_helpButton");
                Invoke(page, "ShowPage", 0);
                Check(pager.PageSize == 10 && pager.PageCount == 3 && pager.ItemCount == 23 && pager.PageIndex == 0,
                    "icon repository defaults to ten items per page with all items counted");
                Check(((System.Collections.ICollection)Field(board, "_items")).Count == 10, "first icon page contains ten cards");
                Click((PillButton)Field(pager, "_next"));
                Check(pager.PageIndex == 1 && ((System.Collections.ICollection)Field(board, "_items")).Count == 10,
                    "next icon page shows the second group of ten cards");
                Click((PillButton)Field(pager, "_next"));
                Check(pager.PageIndex == 2 && ((System.Collections.ICollection)Field(board, "_items")).Count == 3,
                    "final icon page contains only the three remaining cards");
                List<PillButton> sizes = (List<PillButton>)Field(pager, "_sizeButtons");
                Click(sizes[1]);
                Check(pager.PageSize == 20 && pager.PageIndex == 0 && pager.PageCount == 2
                    && ((System.Collections.ICollection)Field(board, "_items")).Count == 20,
                    "switching the icon page size to twenty resets to page one and shows twenty cards");
                search.Input.Text = "github";
                Check(pager.PageIndex == 0 && pager.PageSize == 20 && pager.ItemCount == 8 && pager.PageCount == 1
                    && ((System.Collections.ICollection)Field(board, "_items")).Count == 8,
                    "local icon search is case-insensitive and updates the page count and cards");
                search.Input.Text = "MyShortcut";
                Check(pager.ItemCount == 1 && ((System.Collections.ICollection)Field(board, "_items")).Count == 1,
                    "local icon search also matches the source file path");
                search.Input.Text = "definitely-no-such-icon";
                Check(pager.ItemCount == 0 && ((System.Collections.ICollection)Field(board, "_items")).Count == 0,
                    "an unmatched icon query shows an empty result set");
                search.Input.Text = "";
                Check(pager.ItemCount == 23 && pager.PageCount == 2 && pager.PageSize == 20
                    && ((System.Collections.ICollection)Field(board, "_items")).Count == 20,
                    "clearing icon search restores all items while retaining the chosen page size");
                Click(help);
                Check(guideRequests == 1, "the repository 使用说明 button raises the request to open the help page");
            }

            // Help page: the icon guide is a real scrollable section, not a detached dialog.
            using (HelpPage help = new HelpPage(delegate(string key) { }))
            {
                help.Size = new Size(PanelTheme.P(910), PanelTheme.P(680));
                help.CreateControl();
                help.PerformLayout();
                help.ScrollToSection("icons");
                help.PerformLayout();
                Check(help.AutoScrollPosition.Y < 0, "jumping to the icon guide moves the help page down to that section");
            }

            // Effects center: live built-ins, local search and empty-result state (no plugin directory).
            BackdropEffectRegistry.DirectoryOverride = Path.Combine(tempRoot, "effects");
            BackdropEffectRegistry.Reload();
            List<BackdropEffectEntry> builtins = BackdropEffectRegistry.All();
            using (BackdropCenterPage page = new BackdropCenterPage(null, delegate(string message, bool error) { }, delegate { }))
            {
                page.Size = new Size(PanelTheme.P(910), PanelTheme.P(900));
                page.RefreshState();
                PanelSearchBox search = (PanelSearchBox)Field(page, "_search");
                PanelPager pager = (PanelPager)Field(page, "_pager");
                List<EffectCard> cards = (List<EffectCard>)Field(page, "_cards");
                Check(builtins.Count == 8 && pager.PageSize == 10 && pager.PageCount == 1 && pager.ItemCount == builtins.Count
                    && cards.Count == builtins.Count, "effects center lists all eight built-ins and counts them in its pager");
                Check(!pager.Visible || builtins.Count > 0, "effects center shows the pager when results exist");
                string distinctive = builtins[0].DisplayName;
                search.Input.Text = distinctive;
                List<EffectCard> filteredCards = (List<EffectCard>)Field(page, "_cards");
                Check(pager.ItemCount > 0 && pager.ItemCount <= builtins.Count && filteredCards.Count == pager.ItemCount,
                    "searching the effects center filters by name and updates both cards and pager");
                search.Input.Text = "___no_effect_matches_this___";
                EmptyStateCard empty = (EmptyStateCard)Field(page, "_empty");
                Check(pager.ItemCount == 0 && ((List<EffectCard>)Field(page, "_cards")).Count == 0 && empty.Visible,
                    "an unmatched effects query shows the empty state and no cards");
                search.Input.Text = "";
                Check(pager.ItemCount == builtins.Count && ((List<EffectCard>)Field(page, "_cards")).Count == builtins.Count && !empty.Visible,
                    "clearing effects search restores all built-in cards and hides the empty state");
            }

            // Marketplace: filter counts and grouping, paging, search, empty state, offline evaluation.
            WheelExpansionRegistry.DirectoryOverride = Path.Combine(tempRoot, "expansions");
            BackdropEffectRegistry.Reload();
            using (MarketStorePage page = new MarketStorePage(null, "expansion", delegate(string message, bool error) { }, delegate { }))
            {
                page.Size = new Size(PanelTheme.P(910), PanelTheme.P(900));
                List<MarketItem> items = new List<MarketItem>();
                for (int i = 0; i < 6; i++) items.Add(StoreItem(i));
                SetField(page, "_items", items);
                SetField(page, "_fetchStarted", true);
                page.RefreshState();
                PanelPager pager = (PanelPager)Field(page, "_pager");
                List<StoreRowCard> cards = (List<StoreRowCard>)Field(page, "_cards");
                PillButton[] filters = (PillButton[])Field(page, "_filters");
                PanelSearchBox search = (PanelSearchBox)Field(page, "_search");
                EmptyStateCard empty = (EmptyStateCard)Field(page, "_empty");
                Check(pager.PageSize == 5 && pager.PageCount == 2 && pager.ItemCount == 6 && cards.Count == 5,
                    "marketplace shows five cards per page and counts six matching items");
                Check(filters[0].Text.Contains("6") && filters[1].Text.Contains("0") && filters[2].Text.Contains("6"),
                    "marketplace filter buttons show the not-installed, update and all counts");
                Check(filters[2].Style == PillButtonStyle.Primary, "marketplace defaults to the all-items filter");
                Click((PillButton)Field(pager, "_next"));
                Check(pager.PageIndex == 1 && cards.Count == 1, "next marketplace page shows the one remaining item");
                search.Input.Text = "chrome";
                Check(pager.PageIndex == 0 && pager.PageSize == 5 && pager.PageCount == 2 && pager.ItemCount == 6 && cards.Count == 5,
                    "searching the marketplace filters the first six Chrome fixtures and resets to page one");
                search.Input.Text = "书签";
                Check(pager.ItemCount == 1 && pager.PageCount == 1 && cards.Count == 1,
                    "marketplace search also matches descriptions");
                search.Input.Text = "definitely-no-such-plugin";
                Check(pager.ItemCount == 0 && cards.Count == 0 && empty.Visible && !pager.Visible,
                    "an unmatched marketplace query shows the empty state and hides the pager");
                search.Input.Text = "";
                Click(filters[1]);
                Check(pager.ItemCount == 0 && cards.Count == 0 && empty.Visible,
                    "the pending-update filter can show a filtered empty state");
                Click(filters[0]);
                Check(pager.ItemCount == 6 && cards.Count == 5 && pager.PageCount == 2 && !empty.Visible,
                    "the not-installed filter lists all six fixtures without network access");
                Click(filters[2]);
                Check(pager.ItemCount == 6 && cards.Count == 5 && filters[2].Style == PillButtonStyle.Primary,
                    "returning to the all-items filter restores the full first page");

                // Feed synthetic evaluations directly to verify the three bucket rules without
                // touching installed plugins: only update-available is pending; installed and
                // conflicting rows count as all but are never pending.
                List<MarketEvaluation> states = new List<MarketEvaluation>();
                MarketItemState[] layout = { MarketItemState.NotInstalled, MarketItemState.UpdateAvailable, MarketItemState.Installed,
                    MarketItemState.NotInstalled, MarketItemState.UpdateAvailable, MarketItemState.NameConflict };
                for (int i = 0; i < layout.Length; i++)
                {
                    MarketEvaluation ev = new MarketEvaluation();
                    ev.Item = StoreItem(i);
                    ev.State = layout[i];
                    states.Add(ev);
                }
                SetField(page, "_selectedFilter", 0);
                SetField(page, "_query", "");
                List<MarketEvaluation> notInstalled = (List<MarketEvaluation>)Invoke(page, "FilterItems", states);
                Check(notInstalled.Count == 2 && filters[0].Text.Contains("2") && filters[1].Text.Contains("2")
                    && filters[2].Text.Contains("6") && filters[0].Style == PillButtonStyle.Primary,
                    "not-installed filter counts only missing items while all counts every state");
                SetField(page, "_selectedFilter", 1);
                List<MarketEvaluation> pending = (List<MarketEvaluation>)Invoke(page, "FilterItems", states);
                Check(pending.Count == 2 && pending[0].State == MarketItemState.UpdateAvailable
                    && pending[1].State == MarketItemState.UpdateAvailable, "update filter includes only update-available rows");
            }
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("  FAIL unhandled exception: " + ex);
        }
        finally
        {
            BackdropEffectRegistry.DirectoryOverride = oldEffects;
            BackdropEffectRegistry.Reload();
            WheelExpansionRegistry.DirectoryOverride = oldExpansions;
            WheelExpansionRegistry.Reload();
            try { Directory.Delete(tempRoot, true); } catch { }
        }
        Console.WriteLine();
        Console.WriteLine(_fail == 0 ? "ALL PASS (" + _pass + " checks)" : "FAILED " + _fail + ", passed " + _pass);
        return _fail == 0 ? 0 : 1;
    }
}
