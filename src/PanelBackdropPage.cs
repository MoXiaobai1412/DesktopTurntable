using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>外观与灰幕 · 灰幕特效: visual effect chooser (with inline plugin removal).</summary>
    internal sealed class BackdropCenterPage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly PillButton _reloadButton;
        private readonly PillButton _openButton;
        private readonly SectionLabel _effectsCaption;
        private readonly PanelSearchBox _search;
        private readonly PanelPager _pager;
        private readonly EmptyStateCard _empty;
        private readonly List<EffectCard> _cards = new List<EffectCard>();
        private const int PageSize = 10;
        private int _pageIndex;
        private string _query = "";
        private string _builtSignature = "";

        public BackdropCenterPage(WheelController controller, Action<string, bool> notify, Action refreshAll)
        {
            _controller = controller;
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _reloadButton = new PillButton("重新加载", PillButtonStyle.Secondary);
            _openButton = new PillButton("打开特效文件夹", PillButtonStyle.Secondary);
            _effectsCaption = new SectionLabel("已安装的灰幕特效", "", false);
            _search = new PanelSearchBox("搜索灰幕特效名称或风格…", "搜索已安装的灰幕特效");
            _search.QueryChanged += delegate
            {
                string query = _search.Query;
                if (string.Equals(query, _query, StringComparison.Ordinal)) return;
                _query = query;
                _pageIndex = 0;
                PanelScrollLayout.ResetToTop(this);
                RefreshState();
            };
            _empty = new EmptyStateCard("还没有可用的灰幕特效", "点击右上角「重新加载」试试，或检查特效插件是否已安装。");
            _pager = new PanelPager();
            _pager.Visible = false;
            _pager.PageRequested += delegate(int page)
            {
                _pageIndex = page;
                PanelScrollLayout.ResetToTop(this);
                RefreshState();
            };
            Controls.Add(_reloadButton);
            Controls.Add(_openButton);
            Controls.Add(_effectsCaption);
            Controls.Add(_search);
            Controls.Add(_pager);
            Controls.Add(_empty);
            _empty.Visible = false;
            _reloadButton.Click += OnReload;
            _openButton.Click += OnOpenFolder;
        }

        public void RefreshState()
        {
            using (PanelScrollLayout.Begin(this))
            {
                // The grid is the single place to manage effects: every installed built-in or
                // plugin effect is listed, and plugin cards carry their own 删除 button.
                List<BackdropEffectEntry> entries = BackdropEffectRegistry.All();
                List<BackdropEffectEntry> matching = FilterEntries(entries);
                int pageCount = Math.Max(1, (matching.Count + PageSize - 1) / PageSize);
                _pageIndex = Math.Max(0, Math.Min(pageCount - 1, _pageIndex));
                int start = _pageIndex * PageSize;
                int take = Math.Max(0, Math.Min(PageSize, matching.Count - start));
                List<BackdropEffectEntry> pageItems = matching.GetRange(start, take);
                string sig = EffectSignature(entries) + "|query=" + _query + "|page=" + _pageIndex + "/" + pageCount + "|size=" + PageSize;
                if (sig != _builtSignature) RebuildEffectCards(pageItems, sig);
                string current = AppSettings.GetBackdropEffect();
                BackdropEffectEntry active = BackdropEffectRegistry.Find(current);
                bool currentAvailable = active != null && string.Equals(active.Id, current, StringComparison.OrdinalIgnoreCase);
                for (int i = 0; i < _cards.Count; i++)
                {
                    bool sel = currentAvailable && string.Equals(_cards[i].EffectId, current, StringComparison.OrdinalIgnoreCase);
                    _cards[i].Selected = sel;
                }
                _effectsCaption.Trailing = (matching.Count == entries.Count ? "共 " + entries.Count : "显示 " + matching.Count + " / 共 " + entries.Count) + " 种" +
                    (currentAvailable ? "" : " · 当前设置不可用");
                _effectsCaption.Invalidate();
                if (entries.Count == 0)
                {
                    _empty.Title = "还没有可用的灰幕特效";
                    _empty.Subtitle = "点击右上角「重新加载」试试，或检查特效插件是否已安装。";
                }
                else if (matching.Count == 0)
                {
                    _empty.Title = "没有找到匹配的灰幕特效";
                    _empty.Subtitle = "请尝试其他关键词，或清空搜索后查看全部特效。";
                }
                _empty.Invalidate();
                _empty.Visible = matching.Count == 0;
                _pager.Visible = matching.Count > 0;
                _pager.UpdateState(_pageIndex, pageCount, PageSize, matching.Count);
                ArrangeAll();
            }
        }

        private static bool ContainsQuery(string value, string query)
        {
            return !string.IsNullOrEmpty(value) && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool MatchesQuery(BackdropEffectEntry entry, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            if (ContainsQuery(entry.Id, query) || ContainsQuery(entry.DisplayName, query) ||
                ContainsQuery(entry.Source, query) || ContainsQuery(EffectCard.Describe(entry.Id), query)) return true;
            if (ContainsQuery(entry.BuiltIn ? "内置" : "插件", query) || (entry.Animated && ContainsQuery("动态", query))) return true;
            return false;
        }

        private List<BackdropEffectEntry> FilterEntries(List<BackdropEffectEntry> entries)
        {
            List<BackdropEffectEntry> matching = new List<BackdropEffectEntry>();
            for (int i = 0; i < entries.Count; i++)
                if (entries[i] != null && MatchesQuery(entries[i], _query)) matching.Add(entries[i]);
            return matching;
        }

        private static string EffectSignature(List<BackdropEffectEntry> entries)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                BackdropEffectEntry e = entries[i];
                sb.Append(e.Id).Append('|').Append(e.DisplayName).Append('|').Append(e.Animated).Append('|')
                  .Append(e.BuiltIn).Append('|').Append(e.Source ?? "").Append(';');
            }
            return sb.ToString();
        }

        private void RebuildEffectCards(List<BackdropEffectEntry> entries, string viewSignature)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                EffectCard c = _cards[i];
                c.SelectedRequested -= OnSelectEffect;
                c.DeleteRequested -= OnDeleteRequested;
                Controls.Remove(c);
                c.Dispose();
            }
            _cards.Clear();
            _builtSignature = viewSignature;
            for (int i = 0; i < entries.Count; i++)
            {
                BackdropEffectEntry e = entries[i];
                EffectCard c = new EffectCard(e, EffectCard.Describe(e.Id));
                c.SelectedRequested += OnSelectEffect;
                c.DeleteRequested += OnDeleteRequested;
                _cards.Add(c);
                Controls.Add(c);
            }
            ArrangeAll();
        }

        private void OnSelectEffect(string id)
        {
            BackdropEffectEntry entry = null;
            List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Id, id, StringComparison.OrdinalIgnoreCase)) { entry = all[i]; break; }
            }
            if (entry == null) return;
            if (!entry.Enabled)
            {
                // Effects are always active once installed; the grid no longer exposes a
                // separate enable/disable switch. A legacy disabled plugin is re-enabled on use.
                bool ok = false;
                try { ok = BackdropEffectRegistry.SetEnabled(entry.Id, true); }
                catch (Exception ex) { AppLog.Error("Enable effect plugin from card failed", ex); }
                if (!ok)
                {
                    if (_notify != null) _notify("无法启用灰幕特效：" + entry.DisplayName, false);
                    return;
                }
                entry = BackdropEffectRegistry.Find(entry.Id);
                if (entry == null) return;
            }
            AppSettings.SetBackdropEffect(entry.Id);
            try { _controller.SetBackdropEffect(entry.Id); } catch (Exception ex) { AppLog.Error("SetBackdropEffect from panel failed", ex); }
            if (_notify != null) _notify("灰幕特效已切换为：" + entry.DisplayName, true);
            if (_refreshAll != null) _refreshAll();
        }

        private string EnsureUsableBackdrop()
        {
            string current = AppSettings.GetBackdropEffect();
            BackdropEffectEntry effective = BackdropEffectRegistry.Find(current);
            if (effective == null) return null;
            bool changed = !string.Equals(current, effective.Id, StringComparison.OrdinalIgnoreCase);
            if (changed) AppSettings.SetBackdropEffect(effective.Id);
            try { _controller.SetBackdropEffect(effective.Id); } catch (Exception ex) { AppLog.Error("Fallback backdrop failed", ex); }
            return changed ? (string.IsNullOrEmpty(effective.DisplayName) ? effective.Id : effective.DisplayName) : null;
        }

        private void OnDeleteRequested(EffectCard card)
        {
            if (card == null || card.BuiltIn) return;
            string text = "确定要删除这个灰幕特效插件吗？\r\n\r\n" + card.DisplayName + "\r\n" + card.SourcePath +
                "\r\n\r\n插件文件将被删除，随后仍可从特效商店重新下载。";
            if (MessageBox.Show(FindForm(), text, "删除插件", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string selectedId = AppSettings.GetBackdropEffect();
            BackdropEffectEntry before = BackdropEffectRegistry.Find(selectedId);
            bool selectedWasLoaded = before != null && string.Equals(before.Id, selectedId, StringComparison.OrdinalIgnoreCase);
            bool deferred = false, ok = false;
            string error = null;
            try { ok = BackdropEffectRegistry.Uninstall(card.EffectId, out deferred); }
            catch (Exception ex) { error = ex.Message; AppLog.Error("Uninstall effect plugin failed", ex); }
            if (!ok)
            {
                if (_notify != null) _notify("无法删除灰幕特效插件：" + card.DisplayName + (error == null ? "" : "（" + error + "）"), false);
                return;
            }
            string changed = null;
            try
            {
                BackdropEffectRegistry.Reload();
                // A temporarily unavailable selection must survive removal of an unrelated plugin.
                if (selectedWasLoaded || string.Equals(card.EffectId, selectedId, StringComparison.OrdinalIgnoreCase))
                    changed = EnsureUsableBackdrop();
            }
            catch (Exception ex) { AppLog.Error("Reload effects after uninstall failed", ex); }
            if (_notify != null)
            {
                string msg = deferred ? "已移除灰幕特效插件：" + card.DisplayName + "。插件文件将在下次启动桌面转盘时自动删除。" : "已删除灰幕特效插件：" + card.DisplayName + "。";
                if (changed != null) msg += " 当前灰幕已切换到：" + changed + "。";
                _notify(msg, true);
            }
            _builtSignature = "\0force";
            if (_refreshAll != null) _refreshAll();
        }

        private void OnReload(object sender, EventArgs e)
        {
            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                BackdropEffectRegistry.Reload();
                string changed = EnsureUsableBackdrop();
                if (_notify != null)
                    _notify("已重新加载灰幕特效：共 " + BackdropEffectRegistry.All().Count + " 种，其中插件 " + BackdropEffectRegistry.PluginCount + " 个。" + (changed != null ? " 当前灰幕已切换到：" + changed + "。" : ""), true);
            }
            catch (Exception ex) { AppLog.Error("Reload effects failed", ex); }
            finally { Cursor = previous; }
            _builtSignature = "\0force";
            if (_refreshAll != null) _refreshAll();
        }

        private void OnOpenFolder(object sender, EventArgs e)
        {
            try
            {
                string dir = BackdropEffectRegistry.EffectsDirectory;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex) { if (_notify != null) _notify("无法打开特效文件夹：" + ex.Message, false); }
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
                int openW = PanelTheme.P(132), reloadW = PanelTheme.P(94);
                _openButton.SetBounds(x + w - openW, top + PanelTheme.P(3), openW, PanelTheme.P(32));
                _reloadButton.SetBounds(_openButton.Left - PanelTheme.P(8) - reloadW, top + PanelTheme.P(3), reloadW, PanelTheme.P(32));
                int captionY = top + PanelTheme.P(8);
                int captionH = PanelTheme.P(20);
                _effectsCaption.SetBounds(x, captionY, w - openW - reloadW - PanelTheme.P(24), captionH);
                _search.SetBounds(x, top + PanelTheme.P(40), w, PanelTheme.P(36));
                int cardTop = top + PanelTheme.P(86);
                int gap = PanelTheme.P(10), colGap = PanelTheme.P(12);
                int colW = (w - colGap) / 2;
                int cardH = PanelTheme.P(72);
                for (int i = 0; i < _cards.Count; i++)
                {
                    int col = i % 2, row = i / 2;
                    _cards[i].SetBounds(x + col * (colW + colGap), cardTop + row * (cardH + gap), colW, cardH);
                }
                int rows = (_cards.Count + 1) / 2;
                int pagerY = cardTop + rows * (cardH + gap) + PanelTheme.P(4);
                _pager.SetBounds(x, pagerY, w, PanelTheme.P(34));
                if (_empty != null)
                {
                    _empty.SetBounds(x, cardTop, w, PanelTheme.P(150));
                    if (_empty.Visible) _empty.BringToFront();
                }
                int bottom = _cards.Count > 0 ? pagerY + PanelTheme.P(34) + PanelTheme.P(12) : cardTop + PanelTheme.P(174);
                AutoScrollMinSize = new Size(0, bottom);
            }
        }
    }
}
