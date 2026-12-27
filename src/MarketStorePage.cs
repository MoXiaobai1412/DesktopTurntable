using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Single-purpose plugin store (only wheel expansions or only backdrop effects).</summary>
    internal sealed class MarketStorePage : Panel
    {
        private readonly WheelController _controller;
        private readonly bool _effect;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly PillButton[] _filters = new PillButton[3];
        private static readonly string[] FilterNames = { "未下载", "待更新", "全部" };
        private int _selectedFilter = 2;
        private readonly PillButton _reloadButton;
        private readonly SectionLabel _hint;
        private readonly EmptyStateCard _empty;
        private readonly PanelSearchBox _search;
        private readonly PanelPager _pager;
        private readonly List<StoreRowCard> _cards = new List<StoreRowCard>();
        private List<MarketItem> _items = new List<MarketItem>();
        private string _signature = "";
        private string _message;
        private bool _loading;
        private bool _fetchStarted;
        private bool _autoQueued;
        private string _busyId;
        private const int PageSize = 5;
        private int _pageIndex;
        private string _query = "";

        public MarketStorePage(WheelController controller, string kind, Action<string, bool> notify, Action refreshAll)
        {
            _controller = controller;
            _effect = string.Equals(kind, "effect", StringComparison.OrdinalIgnoreCase);
            _notify = notify;
            _refreshAll = refreshAll;
            _message = _effect ? "正在准备特效商店…" : "正在准备插件商店…";
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            for (int i = 0; i < _filters.Length; i++)
            {
                int index = i;
                PillButton button = new PillButton(FilterNames[i], PillButtonStyle.Secondary);
                button.Click += delegate
                {
                    if (_selectedFilter == index) return;
                    _selectedFilter = index;
                    PanelScrollLayout.ResetToTop(this);
                    RefreshState();
                };
                _filters[i] = button;
                Controls.Add(button);
            }
            _reloadButton = new PillButton("刷新目录", PillButtonStyle.Secondary);
            _search = new PanelSearchBox(_effect ? "搜索灰幕特效名称…" : "搜索插件名称…", _effect ? "搜索灰幕特效" : "搜索转盘插件");
            _search.QueryChanged += delegate
            {
                string query = _search.Query;
                if (string.Equals(query, _query, StringComparison.Ordinal)) return;
                _query = query;
                _pageIndex = 0;
                PanelScrollLayout.ResetToTop(this);
                RefreshState();
            };
            _pager = new PanelPager();
            _pager.Visible = false;
            _pager.PageRequested += delegate(int page)
            {
                _pageIndex = page;
                PanelScrollLayout.ResetToTop(this);
                RefreshState();
            };
            _hint = new SectionLabel(_message, "", true);
            _hint.HintAlignment = StringAlignment.Near;
            _empty = new EmptyStateCard("商店暂时是空的", "点击右上角「刷新目录」再试一次，或检查网络连接。");
            Controls.Add(_reloadButton);
            Controls.Add(_search);
            Controls.Add(_pager);
            Controls.Add(_hint);
            Controls.Add(_empty);
            _reloadButton.Click += delegate { FetchStore(); };
            _empty.Visible = false;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !_fetchStarted && IsHandleCreated && !_autoQueued)
            {
                try { BeginInvoke(new Action(FetchStore)); _autoQueued = true; } catch { }
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeAll(); }

        private void PostUi(Action action) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); } catch { } }

        private List<MarketEvaluation> EvaluateStore()
        {
            return MarketService.Evaluate(_items, MarketService.InstalledPlugins());
        }

        private List<MarketEvaluation> FilterItems(List<MarketEvaluation> all)
        {
            int[] counts = { 0, 0, 0 };
            List<MarketEvaluation> result = new List<MarketEvaluation>();
            foreach (MarketEvaluation item in all)
            {
                if (item == null || item.Item == null || !MatchesQuery(item.Item, _query)) continue;
                counts[2]++;
                int category = item.State == MarketItemState.NotInstalled ? 0 :
                    item.State == MarketItemState.UpdateAvailable ? 1 : 2;
                if (category < 2) counts[category]++;
                if (_selectedFilter == 2 || category == _selectedFilter) result.Add(item);
            }
            for (int i = 0; i < _filters.Length; i++)
            {
                _filters[i].Style = i == _selectedFilter ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
                _filters[i].Text = FilterNames[i] + "  " + counts[i];
                _filters[i].AccessibleName = _filters[i].Text + (i == _selectedFilter ? "，已选中" : "");
            }
            return result;
        }

        private static bool ContainsQuery(string value, string query)
        {
            return !string.IsNullOrEmpty(value) && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool MatchesQuery(MarketItem item, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            if (ContainsQuery(item.Name, query) || ContainsQuery(item.Id, query) || ContainsQuery(item.Description, query)) return true;
            if (ContainsQuery(item.Resident ? "常驻插件" : "转盘空间拓展", query)) return true;
            return false;
        }

        public void RefreshState()
        {
            using (PanelScrollLayout.Begin(this))
            {
                List<MarketEvaluation> matching = FilterItems(EvaluateStore());
                int pageCount = Math.Max(1, (matching.Count + PageSize - 1) / PageSize);
                _pageIndex = Math.Max(0, Math.Min(pageCount - 1, _pageIndex));
                int start = _pageIndex * PageSize;
                int take = Math.Max(0, Math.Min(PageSize, matching.Count - start));
                List<MarketEvaluation> evals = matching.GetRange(start, take);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < evals.Count; i++)
                {
                    MarketEvaluation ev = evals[i];
                    bool enabled = IsEnabled(ev.Item);
                    sb.Append(ev.Item.Id).Append('|').Append(ev.State).Append('|').Append(ev.Item.Name).Append('|')
                      .Append(ev.Item.Version).Append('|').Append(ev.Reason).Append('|').Append(enabled).Append('|')
                      .Append(_busyId == ev.Item.Id ? '1' : '0').Append(';');
                }
                sb.Append("|busy=").Append(_busyId ?? "").Append("|loading=").Append(_loading).Append("|msg=").Append(_message);
                sb.Append("|filter=").Append(_selectedFilter).Append("|query=").Append(_query)
                  .Append("|page=").Append(_pageIndex).Append('/').Append(pageCount).Append("|size=").Append(PageSize);
                string sig = sb.ToString();
                if (sig != _signature)
                {
                    RebuildCards(evals);
                    _signature = sig;
                }
                _hint.Title = _message;
                _hint.Visible = _message.Length > 0;
                bool filtered = _items.Count > 0 && _selectedFilter != 2;
                if (_query.Length > 0)
                {
                    _empty.Title = _effect ? "没有找到匹配的灰幕特效" : "没有找到匹配的插件";
                    _empty.Subtitle = "请尝试其他关键词，或清空搜索后查看完整目录。";
                }
                else
                {
                    _empty.Title = filtered ? (_selectedFilter == 0 ? "暂无未下载的项目" : "暂无待更新的项目") :
                        (_message.Length > 0 ? "暂无可用目录" : "商店暂时是空的");
                    _empty.Subtitle = filtered ? "选择“全部”查看完整目录。" : "点击右上角“刷新目录”重试。";
                }
                _empty.Invalidate();
                _hint.Invalidate();
                _empty.Visible = matching.Count == 0 && !_loading && _fetchStarted;
                _pager.Visible = matching.Count > 0;
                _pager.UpdateState(_pageIndex, pageCount, PageSize, matching.Count);
                _reloadButton.Enabled = !_loading && _busyId == null;
                _reloadButton.Text = _loading ? "正在拉取…" : "刷新目录";
                ArrangeAll();
            }
        }

        private bool IsEnabled(MarketItem item)
        {
            try
            {
                string path = Path.GetFullPath(item.InstallPath);
                if (_effect)
                {
                    bool found = false, enabled = true;
                    List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
                    for (int i = 0; i < all.Count; i++)
                    {
                        BackdropEffectEntry e = all[i];
                        if (e == null || e.BuiltIn || string.IsNullOrEmpty(e.Source)) continue;
                        if (!string.Equals(Path.GetFullPath(e.Source), path, StringComparison.OrdinalIgnoreCase)) continue;
                        found = true;
                        if (!e.Enabled) enabled = false;
                    }
                    return found && enabled;
                }
                else
                {
                    bool found = false, enabled = true;
                    List<WheelExpansionEntry> all = WheelExpansionRegistry.All();
                    for (int i = 0; i < all.Count; i++)
                    {
                        WheelExpansionEntry e = all[i];
                        if (e == null || e.BuiltIn || string.IsNullOrEmpty(e.Source) || e.Source == "<test>") continue;
                        if (!string.Equals(Path.GetFullPath(e.Source), path, StringComparison.OrdinalIgnoreCase)) continue;
                        found = true;
                        if (!e.Enabled) enabled = false;
                    }
                    return found && enabled;
                }
            }
            catch { return false; }
        }

        private void RebuildCards(List<MarketEvaluation> evals)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                StoreRowCard c = _cards[i];
                Controls.Remove(c);
                c.Dispose();
            }
            _cards.Clear();
            for (int i = 0; i < evals.Count; i++)
            {
                MarketEvaluation ev = evals[i];
                StoreRowCard card = new StoreRowCard(ev, _effect, IsEnabled(ev.Item), _busyId != null, _busyId == ev.Item.Id);
                card.PrimaryRequested += delegate { BeginInstall(ev); };
                card.ToggleRequested += delegate { ToggleEnabled(ev.Item); };
                card.DeleteRequested += delegate { DeletePlugin(ev.Item); };
                _cards.Add(card);
                Controls.Add(card);
            }
            ArrangeAll();
        }

        private void FetchStore()
        {
            if (_loading || _busyId != null) return;
            _loading = true;
            _fetchStarted = true;
            _message = _effect ? "正在从 GitHub 拉取灰幕特效目录…" : "正在从 GitHub 拉取转盘拓展目录…";
            RefreshState();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<MarketItem> items = null;
                string error = null;
                try { items = MarketService.Fetch(); }
                catch (Exception ex) { error = ex.Message; }
                PostUi(delegate
                {
                    _loading = false;
                    if (error != null)
                    {
                        _message = (_effect ? "特效商店" : "插件商店") + "目录拉取失败：" + error;
                        if (_notify != null) _notify(_message, false);
                    }
                    else
                    {
                        List<MarketItem> keep = new List<MarketItem>();
                        if (items != null)
                        {
                            for (int i = 0; i < items.Count; i++)
                            {
                                MarketItem it = items[i];
                                if (it == null) continue;
                                if (it.IsEffect != _effect) continue;
                                keep.Add(it);
                            }
                        }
                        _items = keep;
                        _message = "";
                    }
                    _signature = "\0force";
                    RefreshState();
                });
            });
        }

        private void ReloadRegistryAfterChange()
        {
            if (_effect)
            {
                BackdropEffectRegistry.Reload();
                BackdropEffectEntry effective = BackdropEffectRegistry.Find(AppSettings.GetBackdropEffect());
                if (effective != null)
                {
                    if (!string.Equals(effective.Id, AppSettings.GetBackdropEffect(), StringComparison.OrdinalIgnoreCase))
                        AppSettings.SetBackdropEffect(effective.Id);
                    try { _controller.SetBackdropEffect(effective.Id); } catch (Exception ex) { AppLog.Error("Refresh backdrop after store change failed", ex); }
                }
            }
            else WheelExpansionRegistry.Reload();
        }

        private void BeginInstall(MarketEvaluation ev)
        {
            if (ev == null || ev.Item == null || _busyId != null || _loading || ev.Conflict) return;
            MarketItem item = ev.Item;
            bool wasUpdate = ev.State == MarketItemState.UpdateAvailable;
            _busyId = item.Id;
            RefreshState();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                try { error = MarketService.Install(item); }
                catch (Exception ex) { error = ex.Message; }
                PostUi(delegate
                {
                    bool ok = string.IsNullOrEmpty(error);
                    if (ok)
                    {
                        try { ReloadRegistryAfterChange(); }
                        catch (Exception ex) { AppLog.Error("Reload plugin registry after install failed", ex); }
                        string installedKind = _effect ? "灰幕特效：" : (item.Resident ? "常驻插件：" : "转盘空间拓展：");
                        if (_notify != null) _notify((wasUpdate ? "已更新" : "已下载") + installedKind + item.Name + "。", true);
                    }
                    else if (_notify != null) _notify((wasUpdate ? "更新" : "下载") + "失败：" + error, false);
                    _busyId = null;
                    _signature = "\0force";
                    RefreshState();
                    if (_refreshAll != null) _refreshAll();
                });
            });
        }

        private void ToggleEnabled(MarketItem item)
        {
            if (item == null || _busyId != null) return;
            bool enabled = IsEnabled(item);
            bool ok = false;
            try { ok = _effect ? BackdropEffectRegistry.SetEnabled(item.Id, !enabled) : WheelExpansionRegistry.SetEnabled(item.Id, !enabled); }
            catch (Exception ex) { AppLog.Error("Set plugin state in store failed", ex); }
            if (!ok)
            {
                if (_notify != null) _notify("无法更新插件状态：" + item.Name, false);
            }
            else
            {
                if (_effect)
                {
                    BackdropEffectEntry effective = BackdropEffectRegistry.Find(AppSettings.GetBackdropEffect());
                    if (effective != null)
                    {
                        if (!string.Equals(effective.Id, AppSettings.GetBackdropEffect(), StringComparison.OrdinalIgnoreCase)) AppSettings.SetBackdropEffect(effective.Id);
                        try { _controller.SetBackdropEffect(effective.Id); } catch { }
                    }
                }
                if (_notify != null) _notify((!enabled ? "已启用：" : "已禁用：") + (item.Resident ? "常驻插件 " : "") + item.Name + "。", true);
            }
            _signature = "\0force";
            if (_refreshAll != null) _refreshAll(); else RefreshState();
        }

        private void DeletePlugin(MarketItem item)
        {
            if (item == null || _busyId != null) return;
            string kind = _effect ? "灰幕特效" : (item.Resident ? "常驻插件" : "转盘空间拓展");
            string text = "确定要删除这个" + kind + "插件吗？\r\n\r\n" + item.Name + "\r\n" + item.InstallPath +
                "\r\n\r\n插件文件将被删除，随后仍可从商店重新下载。";
            if (MessageBox.Show(FindForm(), text, "删除插件", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            bool deferred = false, ok = false;
            string error = null;
            try { ok = _effect ? BackdropEffectRegistry.Uninstall(item.Id, out deferred) : WheelExpansionRegistry.Uninstall(item.Id, out deferred); }
            catch (Exception ex) { error = ex.Message; AppLog.Error("Uninstall from store failed", ex); }
            if (!ok)
            {
                if (_notify != null) _notify("无法删除插件：" + item.Name + (error == null ? "" : "（" + error + "）"), false);
                return;
            }
            try { ReloadRegistryAfterChange(); }
            catch (Exception ex) { AppLog.Error("Reload registry after delete failed", ex); }
            if (_notify != null) _notify((deferred ? "已移除" : "已删除") + kind + "插件：" + item.Name + "。" + (deferred ? "文件将在下次启动时清理。" : ""), true);
            _signature = "\0force";
            if (_refreshAll != null) _refreshAll(); else RefreshState();
        }

        private void ArrangeAll()
        {
            if (_reloadButton == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int top = PanelTheme.P(2);
                int reloadW = PanelTheme.P(104);
                int btnH = PanelTheme.P(34);
                _reloadButton.SetBounds(x + w - reloadW, top, reloadW, btnH);
                for (int i = 0; i < _filters.Length; i++)
                    _filters[i].SetBounds(x + i * PanelTheme.P(112), top, PanelTheme.P(104), btnH);
                int searchX = x + PanelTheme.P(340);
                int searchW = Math.Max(PanelTheme.P(120), x + w - reloadW - PanelTheme.P(12) - searchX);
                _search.SetBounds(searchX, top, searchW, PanelTheme.P(36));
                _hint.SetBounds(x, top + PanelTheme.P(36) + PanelTheme.P(2), w, PanelTheme.P(24));
                int cardsY = top + PanelTheme.P(36) + PanelTheme.P(_message.Length > 0 ? 34 : 10);
                int cardH = PanelTheme.P(86), gap = PanelTheme.P(8);
                for (int i = 0; i < _cards.Count; i++) _cards[i].SetBounds(x, cardsY + i * (cardH + gap), w, cardH);
                if (_empty != null) _empty.SetBounds(x, cardsY, w, PanelTheme.P(170));
                int pagerY = cardsY + _cards.Count * (cardH + gap) + PanelTheme.P(2);
                _pager.SetBounds(x, pagerY, w, PanelTheme.P(34));
                int bottom = _cards.Count > 0 ? pagerY + PanelTheme.P(34) + PanelTheme.P(12) : cardsY + PanelTheme.P(190);
                AutoScrollMinSize = new Size(0, bottom);
            }
        }
    }

    /// <summary>Compact store row with a primary download/update action, optional enable toggle and delete button.</summary>
    internal sealed class StoreRowCard : Control
    {
        public readonly MarketEvaluation Evaluation;
        private readonly bool _effect;
        private readonly bool _enabled;
        private readonly bool _busyHere;
        private readonly bool _locked;
        private readonly PillButton _primary;
        private readonly PillButton _toggle;
        private readonly PillButton _delete;
        private bool _hover;
        private readonly HoverAnimator _glow;
        public event Action PrimaryRequested;
        public event Action ToggleRequested;
        public event Action DeleteRequested;

        public StoreRowCard(MarketEvaluation ev, bool effect, bool enabled, bool locked, bool busyHere)
        {
            Evaluation = ev;
            _effect = effect;
            _enabled = enabled;
            _locked = locked;
            _busyHere = busyHere;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _glow = new HoverAnimator(this);
            BackColor = PanelTheme.PageBg;
            bool installed = ev.State == MarketItemState.Installed || ev.State == MarketItemState.UpdateAvailable;
            bool conflict = ev.State == MarketItemState.NameConflict;
            _primary = new PillButton("下载", PillButtonStyle.Primary);
            _primary.Font = PanelTheme.GetFont(12.3f, FontStyle.Bold);
            if (conflict) { _primary.Text = "重名跳过"; _primary.Enabled = false; }
            else if (ev.State == MarketItemState.Installed) { _primary.Text = "已安装"; _primary.Enabled = false; }
            else if (ev.State == MarketItemState.UpdateAvailable)
            {
                _primary.Text = busyHere ? "更新中…" : "更新";
                _primary.Enabled = !locked;
            }
            else
            {
                _primary.Text = busyHere ? "下载中…" : "下载";
                _primary.Enabled = !locked;
            }
            _toggle = new PillButton(enabled ? "禁用" : "启用", PillButtonStyle.Secondary);
            _toggle.Font = PanelTheme.GetFont(12.0f, FontStyle.Bold);
            _toggle.Visible = !_effect && installed && !conflict;
            _toggle.Enabled = !locked;
            _delete = new PillButton("删除", PillButtonStyle.Danger);
            _delete.Font = PanelTheme.GetFont(12.0f, FontStyle.Bold);
            _delete.Visible = installed && !conflict;
            _delete.Enabled = !locked;
            Controls.Add(_primary);
            Controls.Add(_toggle);
            Controls.Add(_delete);
            _primary.Click += delegate { if (PrimaryRequested != null) PrimaryRequested(); };
            _toggle.Click += delegate { if (ToggleRequested != null) ToggleRequested(); };
            _delete.Click += delegate { if (DeleteRequested != null) DeleteRequested(); };
            AccessibleName = ev.Item == null ? "插件" : ev.Item.Name;
        }

        private int ArrangeButtons()
        {
            int s = (int)Math.Round(PanelTheme.UiScale);
            int right = Width - PanelTheme.P(16);
            int h = PanelTheme.P(32);
            int y = (Height - h) / 2;
            if (_delete.Visible)
            {
                int w = PanelTheme.P(68);
                _delete.SetBounds(right - w, y, w, h);
                right -= w + PanelTheme.P(8);
            }
            if (_toggle.Visible)
            {
                int w = PanelTheme.P(70);
                _toggle.SetBounds(right - w, y, w, h);
                right -= w + PanelTheme.P(8);
            }
            int pw = PanelTheme.P(90);
            _primary.SetBounds(right - pw, y, pw, h);
            return right - pw;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeButtons(); }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF card = new RectangleF(1f, 1f, w - 2f, h - 2f);
            PanelTheme.FillRound(g, card, 6f, PanelTheme.Card);
            Color border = Evaluation.UpdateAvailable ? Color.FromArgb(253, 186, 116) : (_hover ? Color.FromArgb(191, 219, 254) : PanelTheme.Border);
            PanelTheme.DrawRound(g, card, 6f, border, 1f);
            int contentRight = (int)Math.Round(ArrangeButtons() / s);
            float textW = Math.Max(80f, contentRight - 32f);
            MarketItem item = Evaluation.Item;
            string title = item.Name;
            PanelTheme.DrawText(g, title, PanelTheme.GetFont(14.8f, FontStyle.Bold), PanelTheme.TextPrimary, 20f, 9f, textW, 24f, StringAlignment.Near, StringAlignment.Center, false, true);
            string kind = _effect ? "灰幕特效" : (item.Resident ? "常驻插件" : "转盘空间拓展");
            string meta = "v" + item.Version + "  ·  " + kind;
            if (_effect ? (Evaluation.Installed || Evaluation.UpdateAvailable) : (Evaluation.Installed || Evaluation.UpdateAvailable))
                meta += "  ·  " + (_enabled ? "已启用" : "已停用");
            meta += "  ·  " + (int)Math.Round(item.Size / 1024.0) + " KB";
            PanelTheme.DrawText(g, meta, PanelTheme.GetFont(11.2f), PanelTheme.TextSecondary, 20f, 34f, textW, 17f, StringAlignment.Near, StringAlignment.Center);
            string desc = Evaluation.Conflict ? Evaluation.Reason : item.Description;
            Color descColor = Evaluation.Conflict ? Color.FromArgb(190, 24, 93) : PanelTheme.TextSecondary;
            PanelTheme.DrawText(g, desc, PanelTheme.GetFont(11.6f), descColor, 20f, 55f, textW, 18f, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawHoverGlow(g, card, 6f, _glow.Amount);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    }
}
