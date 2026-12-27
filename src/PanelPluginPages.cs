using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    internal sealed class ManagedPluginGroup
    {
        public string Id = "";
        public string DisplayName = "";
        public string Meta = "";
        public string Source = "";
        public bool Enabled = true;
        public bool Resident;
        public readonly List<string> Ids = new List<string>();
        public readonly List<WheelExpansionEntry> Expansions = new List<WheelExpansionEntry>();
    }

    /// <summary>已安装插件管理：转盘空间-插件拓展或灰幕特效页共用。</summary>
    internal sealed class PluginGroupPage : Panel
    {
        private readonly WheelController _controller;
        private readonly bool _isEffect;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly SectionLabel _caption;
        private readonly PillButton _reloadButton;
        private readonly PillButton _openButton;
        private readonly EmptyStateCard _empty;
        private readonly PanelSearchBox _search;
        private readonly PanelPager _pager;
        private readonly PillButton[] _statusFilters = new PillButton[3];
        private readonly PillButton[] _kindFilters = new PillButton[3];
        private static readonly string[] StatusNames = { "全部", "已开启", "未开启" };
        private static readonly string[] KindNames = { "全部类型", "应用拓展", "常驻插件" };
        private readonly List<PluginCard> _cards = new List<PluginCard>();
        private readonly string _emptyTitle;
        private readonly string _emptySubtitle;
        private const int PageSize = 4;
        private int _statusFilter;
        private int _kindFilter;
        private int _pageIndex;
        private string _query = "";
        private string _signature = "";

        public PluginGroupPage(WheelController controller, bool isEffect, Action<string, bool> notify, Action refreshAll)
        {
            _controller = controller;
            _isEffect = isEffect;
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _caption = new SectionLabel(isEffect ? "已下载的灰幕特效插件" : "已安装的转盘拓展插件", "", false);
            _reloadButton = new PillButton("重新加载", PillButtonStyle.Secondary);
            _openButton = new PillButton(isEffect ? "打开特效文件夹" : "打开拓展文件夹", PillButtonStyle.Secondary);
            _emptyTitle = isEffect ? "还没有下载灰幕特效插件" : "还没有安装转盘拓展插件";
            _emptySubtitle = isEffect ? "点击左侧「特效商店」下载；下载后即可在这里启用、停用或删除。" : "点击左侧「插件商店」下载；安装后即可在这里启用、停用或删除。";
            _empty = new EmptyStateCard(_emptyTitle, _emptySubtitle);
            _search = new PanelSearchBox(isEffect ? "搜索已安装的灰幕特效…" : "搜索已安装的插件名称…", isEffect ? "搜索灰幕特效插件" : "搜索已安装的转盘拓展插件");
            _search.QueryChanged += delegate
            {
                string query = _search.Query;
                if (string.Equals(query, _query, StringComparison.Ordinal)) return;
                _query = query;
                _pageIndex = 0;
                PanelScrollLayout.ResetToTop(this);
                RefreshState();
            };
            for (int i = 0; i < _statusFilters.Length; i++)
            {
                int index = i;
                PillButton button = new PillButton(StatusNames[i], PillButtonStyle.Secondary);
                button.Click += delegate
                {
                    if (_statusFilter == index) return;
                    _statusFilter = index;
                    _pageIndex = 0;
                    PanelScrollLayout.ResetToTop(this);
                    RefreshState();
                };
                _statusFilters[i] = button;
                Controls.Add(button);
            }
            if (!_isEffect)
            {
                for (int i = 0; i < _kindFilters.Length; i++)
                {
                    int index = i;
                    PillButton button = new PillButton(KindNames[i], PillButtonStyle.Secondary);
                    button.Click += delegate
                    {
                        if (_kindFilter == index) return;
                        _kindFilter = index;
                        _pageIndex = 0;
                        PanelScrollLayout.ResetToTop(this);
                        RefreshState();
                    };
                    _kindFilters[i] = button;
                    Controls.Add(button);
                }
            }
            _pager = new PanelPager();
            _pager.Visible = false;
            _pager.PageRequested += delegate(int page)
            {
                _pageIndex = page;
                PanelScrollLayout.ResetToTop(this);
                RefreshState();
            };
            Controls.Add(_caption);
            Controls.Add(_reloadButton);
            Controls.Add(_openButton);
            Controls.Add(_search);
            Controls.Add(_pager);
            Controls.Add(_empty);
            _reloadButton.Click += delegate { ReloadRegistry(true); };
            _openButton.Click += delegate { OpenFolder(); };
        }

        private static List<ManagedPluginGroup> CollectGroups(WheelExpansionRegistryMarker marker) { return null; }

        // overload-free helper kept separate for C# 5 compatibility
        private sealed class WheelExpansionRegistryMarker { }

        private List<ManagedPluginGroup> CollectExpansions()
        {
            List<ManagedPluginGroup> groups = new List<ManagedPluginGroup>();
            Dictionary<string, ManagedPluginGroup> bySource = new Dictionary<string, ManagedPluginGroup>(StringComparer.OrdinalIgnoreCase);
            List<WheelExpansionEntry> all = WheelExpansionRegistry.All();
            for (int i = 0; i < all.Count; i++)
            {
                WheelExpansionEntry e = all[i];
                if (e == null || e.BuiltIn) continue;
                string source = e.Source ?? "";
                string key = source.Length > 0 ? source : "id:" + e.Id;
                ManagedPluginGroup g;
                if (!bySource.TryGetValue(key, out g))
                {
                    g = new ManagedPluginGroup();
                    g.Id = e.Id;
                    g.DisplayName = string.IsNullOrEmpty(e.DisplayName) ? e.Id : e.DisplayName;
                    g.Source = source;
                    g.Enabled = true;
                    bySource[key] = g;
                    groups.Add(g);
                }
                g.Ids.Add(e.Id);
                g.Expansions.Add(e);
                if (!e.Enabled) g.Enabled = false;
                if (e.Resident) g.Resident = true;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                string ids = string.Join("、", g.Ids.ToArray());
                if (g.Ids.Count > 1) g.DisplayName += " 等 " + g.Ids.Count + " 个拓展";
                g.Meta = "标识 " + ids;
            }
            return groups;
        }

        public static List<ManagedPluginGroup> CollectEffectGroups()
        {
            List<ManagedPluginGroup> groups = new List<ManagedPluginGroup>();
            Dictionary<string, ManagedPluginGroup> bySource = new Dictionary<string, ManagedPluginGroup>(StringComparer.OrdinalIgnoreCase);
            List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
            for (int i = 0; i < all.Count; i++)
            {
                BackdropEffectEntry e = all[i];
                if (e == null || e.BuiltIn) continue;
                string source = e.Source ?? "";
                string key = source.Length > 0 ? source : "id:" + e.Id;
                ManagedPluginGroup g;
                if (!bySource.TryGetValue(key, out g))
                {
                    g = new ManagedPluginGroup();
                    g.Id = e.Id;
                    g.DisplayName = string.IsNullOrEmpty(e.DisplayName) ? e.Id : e.DisplayName;
                    g.Source = source;
                    g.Enabled = true;
                    bySource[key] = g;
                    groups.Add(g);
                }
                g.Ids.Add(e.Id);
                if (!e.Enabled) g.Enabled = false;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                string ids = string.Join("、", g.Ids.ToArray());
                if (g.Ids.Count > 1) g.DisplayName += " 等 " + g.Ids.Count + " 个特效";
                g.Meta = "标识 " + ids;
            }
            return groups;
        }

        private static string SignatureOf(List<ManagedPluginGroup> groups)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                sb.Append(g.Id).Append('|').Append(g.DisplayName).Append('|').Append(g.Meta).Append('|')
                  .Append(g.Source).Append('|').Append(g.Enabled).Append('|').Append(g.Resident).Append(';');
            }
            return sb.ToString();
        }

        public void RefreshState()
        {
            using (PanelScrollLayout.Begin(this))
            {
                List<ManagedPluginGroup> groups = _isEffect ? CollectEffectGroups() : CollectExpansions();
                string sourceSig = SignatureOf(groups);
                List<ManagedPluginGroup> matching = FilterGroups(groups);
                int pageCount = Math.Max(1, (matching.Count + PageSize - 1) / PageSize);
                _pageIndex = Math.Max(0, Math.Min(pageCount - 1, _pageIndex));
                int start = _pageIndex * PageSize;
                int take = Math.Max(0, Math.Min(PageSize, matching.Count - start));
                List<ManagedPluginGroup> pageItems = matching.GetRange(start, take);
                StringBuilder sigBuilder = new StringBuilder(sourceSig);
                sigBuilder.Append("|status=").Append(_statusFilter).Append("|kind=").Append(_kindFilter)
                    .Append("|query=").Append(_query).Append("|page=").Append(_pageIndex).Append('/').Append(pageCount)
                    .Append("|size=").Append(PageSize);
                string sig = sigBuilder.ToString();
                if (sig != _signature) RebuildCards(pageItems, sig);
                _caption.Trailing = groups.Count > 0
                    ? (matching.Count == groups.Count ? "共 " : "显示 " + matching.Count + " / 共 ") + groups.Count + " 个 · 已启用 " + EnabledGroups(groups) + " 个"
                    : "共 0 个";
                _caption.Invalidate();
                if (groups.Count == 0)
                {
                    _empty.Title = _emptyTitle;
                    _empty.Subtitle = _emptySubtitle;
                }
                else if (matching.Count == 0)
                {
                    _empty.Title = "没有找到匹配的" + (_isEffect ? "灰幕特效" : "插件");
                    _empty.Subtitle = "请尝试其他关键词，或调整上方分类条件。";
                }
                _empty.Invalidate();
                _empty.Visible = matching.Count == 0;
                _pager.Visible = matching.Count > 0;
                _pager.UpdateState(_pageIndex, pageCount, PageSize, matching.Count);
                for (int i = 0; i < _statusFilters.Length; i++)
                {
                    _statusFilters[i].Style = i == _statusFilter ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
                    _statusFilters[i].AccessibleName = StatusNames[i] + "，状态筛选" + (i == _statusFilter ? "，已选中" : "");
                }
                for (int i = 0; i < _kindFilters.Length; i++)
                {
                    if (_kindFilters[i] == null) continue;
                    _kindFilters[i].Style = i == _kindFilter ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
                    _kindFilters[i].AccessibleName = KindNames[i] + "，类型筛选" + (i == _kindFilter ? "，已选中" : "");
                }
                ArrangeAll();
            }
        }

        private static bool ContainsQuery(string value, string query)
        {
            return !string.IsNullOrEmpty(value) && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool MatchesQuery(ManagedPluginGroup group, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            if (ContainsQuery(group.Id, query) || ContainsQuery(group.DisplayName, query) ||
                ContainsQuery(group.Meta, query) || ContainsQuery(group.Source, query)) return true;
            for (int i = 0; i < group.Ids.Count; i++)
                if (ContainsQuery(group.Ids[i], query)) return true;
            return false;
        }

        private List<ManagedPluginGroup> FilterGroups(List<ManagedPluginGroup> groups)
        {
            List<ManagedPluginGroup> matching = new List<ManagedPluginGroup>();
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                bool statusOk = _statusFilter == 0 || (_statusFilter == 1 ? g.Enabled : !g.Enabled);
                if (!statusOk) continue;
                if (!_isEffect)
                {
                    bool kindOk = _kindFilter == 0 || (_kindFilter == 1 ? !g.Resident : g.Resident);
                    if (!kindOk) continue;
                }
                if (!MatchesQuery(g, _query)) continue;
                matching.Add(g);
            }
            return matching;
        }

        private static int EnabledGroups(List<ManagedPluginGroup> groups)
        {
            int n = 0;
            for (int i = 0; i < groups.Count; i++) if (groups[i].Enabled) n++;
            return n;
        }

        private void RebuildCards(List<ManagedPluginGroup> groups, string viewSignature)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                PluginCard card = _cards[i];
                card.EnabledRequested -= OnEnabledRequested;
                card.DeleteRequested -= OnDeleteRequested;
                card.SettingsRequested -= OnSettingsRequested;
                Controls.Remove(card);
                card.Dispose();
            }
            _cards.Clear();
            _signature = viewSignature;
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                string kind = _isEffect ? "灰幕特效" : (g.Resident ? "常驻插件" : "转盘空间拓展");
                List<PluginParameterSection> sections = _isEffect ? new List<PluginParameterSection>() : CollectParameterSections(g);
                PluginCard card = new PluginCard(g.Id, g.DisplayName, kind,
                    g.Meta, g.Source, false, g.Enabled, _isEffect, g.Resident, sections);
                card.EnabledRequested += OnEnabledRequested;
                card.DeleteRequested += OnDeleteRequested;
                card.SettingsRequested += OnSettingsRequested;
                _cards.Add(card);
                Controls.Add(card);
            }
            ArrangeAll();
        }

        private static List<PluginParameterSection> CollectParameterSections(ManagedPluginGroup group)
        {
            List<PluginParameterSection> sections = new List<PluginParameterSection>();
            if (group == null) return sections;
            for (int i = 0; i < group.Expansions.Count; i++)
            {
                WheelExpansionEntry entry = group.Expansions[i];
                if (entry == null || entry.Expansion == null) continue;
                try
                {
                    List<WheelPluginParameter> parameters = WheelPluginSettings.NormalizeParameters(entry.Expansion.GetParameters());
                    if (parameters.Count == 0) continue;
                    string name = string.IsNullOrEmpty(entry.DisplayName) ? entry.Id : entry.DisplayName;
                    sections.Add(new PluginParameterSection(entry.Id, name, parameters));
                }
                catch (Exception ex)
                {
                    AppLog.Error("Read plugin parameter declarations failed: " + entry.Id, ex);
                }
            }
            return sections;
        }

        private void OnSettingsRequested(PluginCard card)
        {
            if (card == null || !card.HasParameterSettings) return;
            try
            {
                using (PluginParameterDialog dialog = new PluginParameterDialog(card.DisplayName, card.ParameterSections))
                {
                    if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                    foreach (var section in card.ParameterSections)
                    {
                        var entry = WheelExpansionRegistry.Find(section.PluginId);
                        var resident = entry == null ? null : entry.Expansion as WheelResidentPlugin;
                        if (resident != null) resident.ParametersChanged();
                    }
                    if (_notify != null) _notify("已保存" + card.DisplayName + "的参数，重新展开或重启后仍会沿用。", true);
                    if (_refreshAll != null) _refreshAll();
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Open plugin parameter editor failed", ex);
                if (_notify != null) _notify("无法打开插件参数设置：" + ex.Message, false);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeAll(); }

        private void ArrangeAll()
        {
            if (_reloadButton == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int top = PanelTheme.P(2);
                int reloadW = PanelTheme.P(94), openW = PanelTheme.P(126);
                int buttonTop = top + PanelTheme.P(2);
                int buttonH = PanelTheme.P(32);
                _openButton.SetBounds(x + w - openW, buttonTop, openW, buttonH);
                _reloadButton.SetBounds(_openButton.Left - PanelTheme.P(8) - reloadW, buttonTop, reloadW, buttonH);
                int searchW = Math.Max(PanelTheme.P(160), w - openW - reloadW - PanelTheme.P(16));
                _search.SetBounds(x, top, searchW, PanelTheme.P(36));
                int capY = top + PanelTheme.P(44);
                _caption.SetBounds(x, capY, w, PanelTheme.P(24));
                int filterY = top + PanelTheme.P(72);
                int[] statusWidths = { 62, 78, 78 };
                int fx = x;
                for (int i = 0; i < _statusFilters.Length; i++)
                {
                    _statusFilters[i].SetBounds(fx, filterY, PanelTheme.P(statusWidths[i]), PanelTheme.P(30));
                    fx += PanelTheme.P(statusWidths[i]) + PanelTheme.P(6);
                }
                if (!_isEffect)
                {
                    fx += PanelTheme.P(8);
                    int[] kindWidths = { 88, 88, 88 };
                    for (int i = 0; i < _kindFilters.Length; i++)
                    {
                        _kindFilters[i].SetBounds(fx, filterY, PanelTheme.P(kindWidths[i]), PanelTheme.P(30));
                        fx += PanelTheme.P(kindWidths[i]) + PanelTheme.P(6);
                    }
                }
                int cardsY = top + PanelTheme.P(110);
                int cardH = PanelTheme.P(92), gap = PanelTheme.P(8);
                for (int i = 0; i < _cards.Count; i++) _cards[i].SetBounds(x, cardsY + i * (cardH + gap), w, cardH);
                if (_empty != null)
                {
                    _empty.SetBounds(x, cardsY, w, PanelTheme.P(150));
                    _empty.BringToFront();
                }
                int pagerY = cardsY + _cards.Count * (cardH + gap) + PanelTheme.P(2);
                _pager.SetBounds(x, pagerY, w, PanelTheme.P(34));
                int bottom = _cards.Count > 0 ? pagerY + PanelTheme.P(34) + PanelTheme.P(12) : cardsY + PanelTheme.P(174);
                AutoScrollMinSize = new Size(0, bottom);
            }
        }

        private void OnEnabledRequested(PluginCard card, bool enabled)
        {
            bool ok = false;
            try { ok = _isEffect ? BackdropEffectRegistry.SetEnabled(card.PluginId, enabled) : WheelExpansionRegistry.SetEnabled(card.PluginId, enabled); }
            catch (Exception ex) { AppLog.Error("Set plugin enabled from panel failed", ex); }
            string name = card.DisplayName;
            if (!ok)
            {
                if (_notify != null) _notify("无法更新" + (_isEffect ? "灰幕特效" : "转盘拓展") + "插件状态：" + name, false);
            }
            else
            {
                string changed = null;
                if (_isEffect)
                {
                    if (!enabled) changed = EnsureUsableBackdrop();
                    BackdropEffectEntry effective = BackdropEffectRegistry.Find(AppSettings.GetBackdropEffect());
                    if (effective != null) { try { _controller.SetBackdropEffect(effective.Id); } catch { } }
                }
                if (_notify != null)
                {
                    string message = enabled ? "已启用" : "已停用";
                    message += _isEffect ? "灰幕特效插件：" : "转盘拓展插件：";
                    message += name + "。";
                    if (changed != null) message += " 当前灰幕已切换到：" + changed + "。";
                    _notify(message, true);
                }
            }
            if (_refreshAll != null) _refreshAll();
        }

        private string EnsureUsableBackdrop()
        {
            string current = AppSettings.GetBackdropEffect();
            BackdropEffectEntry effective = BackdropEffectRegistry.Find(current);
            if (effective == null) return null;
            if (string.Equals(current, effective.Id, StringComparison.OrdinalIgnoreCase)) return null;
            AppSettings.SetBackdropEffect(effective.Id);
            try { if (_controller != null) _controller.SetBackdropEffect(effective.Id); } catch (Exception ex) { AppLog.Error("Fallback backdrop failed", ex); }
            return string.IsNullOrEmpty(effective.DisplayName) ? effective.Id : effective.DisplayName;
        }

        private void OnDeleteRequested(PluginCard card)
        {
            string kind = _isEffect ? "灰幕特效" : "转盘空间拓展";
            string name = card.DisplayName;
            string messageText = "确定要删除这个" + kind + "插件吗？\r\n\r\n" + name + "\r\n" + card.SourcePath +
                "\r\n\r\n插件文件将被删除，随后仍可从商店重新下载。";
            if (MessageBox.Show(FindForm(), messageText, "删除插件", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            bool deferred = false, ok = false;
            string error = null;
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                ok = _isEffect ? BackdropEffectRegistry.Uninstall(card.PluginId, out deferred) : WheelExpansionRegistry.Uninstall(card.PluginId, out deferred);
            }
            catch (Exception ex) { error = ex.Message; AppLog.Error("Uninstall plugin failed", ex); }
            finally { Cursor = previous; }
            if (!ok)
            {
                if (_notify != null) _notify("无法删除" + kind + "插件：" + name + (error == null ? "" : "（" + error + "）"), false);
                return;
            }
            string changed = null;
            try
            {
                if (_isEffect) { BackdropEffectRegistry.Reload(); changed = EnsureUsableBackdrop(); }
                else WheelExpansionRegistry.Reload();
                // A silent reload also clears any stale disabled id from the removed DLL.
                if (_isEffect)
                {
                    BackdropEffectEntry effective = BackdropEffectRegistry.Find(AppSettings.GetBackdropEffect());
                    if (effective != null) _controller.SetBackdropEffect(effective.Id);
                }
            }
            catch (Exception ex) { AppLog.Error("Reload after uninstall failed", ex); }
            if (_notify != null)
            {
                string message = deferred ? "已移除" + kind + "插件：" + name + "。插件文件将在下次启动桌面转盘时自动删除。" : "已删除" + kind + "插件：" + name + "。";
                if (changed != null) message += " 当前灰幕已切换到：" + changed + "。";
                _notify(message, true);
            }
            _signature = "\0force";
            if (_refreshAll != null) _refreshAll();
        }

        private void ReloadRegistry(bool announce)
        {
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                if (_isEffect)
                {
                    BackdropEffectRegistry.Reload();
                    string changed = EnsureUsableBackdrop();
                    BackdropEffectEntry effective = BackdropEffectRegistry.Find(AppSettings.GetBackdropEffect());
                    if (effective != null) _controller.SetBackdropEffect(effective.Id);
                    if (announce && _notify != null) _notify("已重新加载灰幕特效：共 " + BackdropEffectRegistry.All().Count + " 种，其中插件 " + BackdropEffectRegistry.PluginCount + " 个。" + (changed != null ? " 当前灰幕已切换到：" + changed + "。" : ""), true);
                }
                else
                {
                    WheelExpansionRegistry.Reload();
                    if (announce && _notify != null) _notify("已重新加载转盘拓展：共 " + WheelExpansionRegistry.All().Count + " 项。", true);
                }
            }
            catch (Exception ex) { AppLog.Error("Reload registry failed", ex); }
            finally { Cursor = previous; }
            _signature = "\0force";
            if (_refreshAll != null) _refreshAll();
        }

        private void OpenFolder()
        {
            try
            {
                string dir = _isEffect ? BackdropEffectRegistry.EffectsDirectory : WheelExpansionRegistry.ExpansionsDirectory;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex) { if (_notify != null) _notify("无法打开插件文件夹：" + ex.Message, false); }
        }
    }
}
