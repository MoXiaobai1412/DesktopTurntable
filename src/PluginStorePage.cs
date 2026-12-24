using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Standalone GitHub plugin store. Effect plugins (灰幕特效插件) and wheel expansions (转盘拓展插件)
    /// live in two separate, compact sections; duplicate-named plugins stay visible but can never be
    /// selected or downloaded.
    /// </summary>
    internal sealed class PluginStorePage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;

        private readonly PillButton _installButton;
        private readonly PillButton _reloadButton;
        private readonly SectionLabel _hint;
        private readonly SectionLabel _effectCaption;
        private readonly SectionLabel _expCaption;
        private readonly List<MarketItemCard> _effectCards = new List<MarketItemCard>();
        private readonly List<MarketItemCard> _expCards = new List<MarketItemCard>();
        private List<MarketItem> _items = new List<MarketItem>();
        private string _signature = "";
        private string _message = "连接 GitHub 读取插件商店目录…";
        private bool _loading;
        private bool _installing;
        private bool _autoLoadQueued;

        public PluginStorePage(WheelController controller, Action<string, bool> notify, Action refreshAll)
        {
            _controller = controller;
            _notify = notify;
            _refreshAll = refreshAll;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;

            _installButton = new PillButton("安装所选", PillButtonStyle.Primary);
            _reloadButton = new PillButton("重新拉取", PillButtonStyle.Secondary);
            _hint = new SectionLabel(_message, "", true);
            _hint.HintAlignment = StringAlignment.Near;
            _effectCaption = new SectionLabel("灰幕特效插件", "", false);
            _expCaption = new SectionLabel("转盘拓展插件", "", false);

            Controls.Add(_hint);
            Controls.Add(_installButton);
            Controls.Add(_reloadButton);
            Controls.Add(_effectCaption);
            Controls.Add(_expCaption);

            _installButton.Click += delegate { InstallSelected(); };
            _reloadButton.Click += delegate { FetchStore(); };
            UpdateButtons();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !_autoLoadQueued && IsHandleCreated)
            {
                try { BeginInvoke(new Action(FetchStore)); _autoLoadQueued = true; } catch { }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ArrangeAll();
        }

        /// <summary>Called whenever settings/plugins change: re-evaluates every store row and redraws.</summary>
        public void RefreshState()
        {
            RefreshCards();
        }

        private void PostUi(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); } catch { }
        }

        private List<MarketEvaluation> EvaluateStore()
        {
            return MarketService.Evaluate(_items, MarketService.InstalledPlugins());
        }

        private static string StoreSignature(List<MarketEvaluation> evals)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < evals.Count; i++)
            {
                MarketEvaluation ev = evals[i];
                sb.Append(ev.Item.Id).Append('|').Append(ev.State).Append('|').Append(ev.Item.Name).Append('|')
                  .Append(ev.Item.Version).Append('|').Append(ev.Reason).Append(';');
            }
            return sb.ToString();
        }

        private void RefreshCards()
        {
            List<MarketEvaluation> evals = EvaluateStore();
            if (StoreSignature(evals) != _signature) RebuildCards(evals);
            UpdateCaptions(evals);
            UpdateButtons();
        }

        private static List<MarketEvaluation> Section(List<MarketEvaluation> evals, bool effect)
        {
            List<MarketEvaluation> list = new List<MarketEvaluation>();
            for (int i = 0; i < evals.Count; i++)
                if (evals[i].Item.IsEffect == effect) list.Add(evals[i]);
            return list;
        }

        private void UpdateCaptions(List<MarketEvaluation> evals)
        {
            _effectCaption.Trailing = SectionSummary(Section(evals, true));
            _expCaption.Trailing = SectionSummary(Section(evals, false));
            _effectCaption.Invalidate();
            _expCaption.Invalidate();
        }

        private static string SectionSummary(List<MarketEvaluation> evals)
        {
            int installed = 0, updates = 0, conflicts = 0;
            for (int i = 0; i < evals.Count; i++)
            {
                if (evals[i].State == MarketItemState.Installed) installed++;
                else if (evals[i].State == MarketItemState.UpdateAvailable) updates++;
                else if (evals[i].State == MarketItemState.NameConflict) conflicts++;
            }
            string text = "共 " + evals.Count + " 个";
            if (evals.Count > 0)
            {
                text += " · 已安装 " + installed + " · 可更新 " + updates;
                if (conflicts > 0) text += " · 重名跳过 " + conflicts;
            }
            return text;
        }

        private int SelectedCount()
        {
            int count = 0;
            for (int i = 0; i < _effectCards.Count; i++) if (_effectCards[i].Selected && !_effectCards[i].Conflict) count++;
            for (int i = 0; i < _expCards.Count; i++) if (_expCards[i].Selected && !_expCards[i].Conflict) count++;
            return count;
        }

        private void UpdateButtons()
        {
            if (_installButton == null) return;
            bool busy = _loading || _installing;
            _reloadButton.Enabled = !busy;
            _reloadButton.Text = _loading ? "正在拉取…" : "重新拉取";
            _installButton.Text = _installing ? "正在安装…" : "安装所选";
            _installButton.Enabled = !busy && SelectedCount() > 0;
        }

        private void OnSelectionChanged()
        {
            UpdateButtons();
        }

        private void RebuildCards(List<MarketEvaluation> evals)
        {
            List<MarketItemCard> old = new List<MarketItemCard>(_effectCards);
            old.AddRange(_expCards);
            for (int i = 0; i < old.Count; i++)
            {
                MarketItemCard card = old[i];
                card.SelectionChanged -= OnSelectionChanged;
                Controls.Remove(card);
                card.Dispose();
            }
            _effectCards.Clear();
            _expCards.Clear();
            _signature = StoreSignature(evals);
            for (int i = 0; i < evals.Count; i++)
            {
                MarketEvaluation ev = evals[i];
                MarketItemCard card = new MarketItemCard(ev);
                card.SelectionChanged += OnSelectionChanged;
                if (ev.Item.IsEffect) _effectCards.Add(card); else _expCards.Add(card);
                Controls.Add(card);
            }
            ArrangeAll();
        }

        private void FetchStore()
        {
            if (_loading || _installing) return;
            _loading = true;
            _message = "正在从 GitHub 拉取插件商店目录…";
            ShowMessage();
            UpdateButtons();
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
                        _message = "插件商店目录拉取失败：" + error;
                        if (_notify != null) _notify("插件商店拉取失败：" + error, false);
                    }
                    else
                    {
                        _items = items ?? new List<MarketItem>();
                        _message = _items.Count == 0
                            ? "插件商店目录暂时为空。"
                            : "共 " + _items.Count + " 个插件与特效 · SHA-256 校验 · 重名插件不下载";
                        _signature = "";
                    }
                    ShowMessage();
                    RefreshCards();
                });
            });
        }

        private void InstallSelected()
        {
            if (_installing || _loading) return;
            List<MarketItem> selected = new List<MarketItem>();
            for (int i = 0; i < _effectCards.Count; i++)
                if (_effectCards[i].Selected && !_effectCards[i].Conflict) selected.Add(_effectCards[i].Item);
            for (int i = 0; i < _expCards.Count; i++)
                if (_expCards[i].Selected && !_expCards[i].Conflict) selected.Add(_expCards[i].Item);
            if (selected.Count == 0) return;
            _installing = true;
            _message = "正在下载并校验 " + selected.Count + " 个插件，请稍候…";
            ShowMessage();
            UpdateButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                int ok = 0, skipped = 0, upToDate = 0;
                string error = null;
                for (int i = 0; i < selected.Count; i++)
                {
                    MarketItem item = selected[i];
                    try
                    {
                        // Re-evaluate right before downloading: never download a duplicate-name plugin.
                        List<MarketEvaluation> evals = MarketService.Evaluate(_items, MarketService.InstalledPlugins());
                        MarketEvaluation ev = null;
                        for (int k = 0; k < evals.Count; k++) if (evals[k].Item == item) { ev = evals[k]; break; }
                        if (ev != null && ev.Conflict) { skipped++; continue; }
                        if (ev != null && ev.State == MarketItemState.Installed) { upToDate++; continue; }
                        string last = MarketService.Install(item);
                        if (!string.IsNullOrEmpty(last)) { error = item.Name + "：" + last; break; }
                        ok++;
                    }
                    catch (Exception ex) { error = item.Name + "：" + ex.Message; break; }
                }
                PostUi(delegate
                {
                    _installing = false;
                    try
                    {
                        WheelExpansionRegistry.Reload();
                        BackdropEffectRegistry.Reload();
                    }
                    catch (Exception ex) { AppLog.Error("Reload after marketplace install failed", ex); }
                    if (_refreshAll != null) _refreshAll();
                    List<MarketEvaluation> evals = EvaluateStore();
                    string sig = StoreSignature(evals);
                    if (sig != _signature) RebuildCards(evals);
                    UpdateCaptions(evals);
                    string msg = ok > 0 ? "已安装或更新 " + ok + " 个插件。" : "未安装任何插件。";
                    if (skipped > 0) msg += " 已跳过 " + skipped + " 个重名插件（不下载）。";
                    if (upToDate > 0) msg += " " + upToDate + " 个已是最新，无需重复下载。";
                    if (error != null) msg += " 失败：" + error;
                    _message = msg;
                    ShowMessage();
                    if (_notify != null) _notify(error == null ? msg : "安装未全部成功：" + msg, error == null);
                    UpdateButtons();
                });
            });
        }

        private void ShowMessage()
        {
            _hint.Title = _message;
            _hint.Invalidate();
        }

        private void ArrangeAll()
        {
            if (_effectCaption == null) return;
            int x = PanelTheme.P(24);
            int w = Math.Max(PanelTheme.P(200), ClientSize.Width - PanelTheme.P(48));
            int top = PanelTheme.P(8);
            int buttonH = PanelTheme.P(34);
            int reloadW = PanelTheme.P(108), installW = PanelTheme.P(116);
            _reloadButton.SetBounds(x + w - reloadW, top, reloadW, buttonH);
            _installButton.SetBounds(_reloadButton.Left - PanelTheme.P(8) - installW, top, installW, buttonH);
            int hintW = Math.Max(PanelTheme.P(120), w - reloadW - installW - PanelTheme.P(28));
            _hint.SetBounds(x, top, hintW, buttonH);

            int captionH = PanelTheme.P(24);
            int cardH = PanelTheme.P(62);
            int gap = PanelTheme.P(8);
            int y = top + buttonH + PanelTheme.P(10);
            _effectCaption.SetBounds(x, y, w, captionH);
            int effectTop = y + captionH + PanelTheme.P(4);
            for (int i = 0; i < _effectCards.Count; i++)
                _effectCards[i].SetBounds(x, effectTop + i * (cardH + gap), w, cardH);
            y = effectTop + _effectCards.Count * (cardH + gap) + PanelTheme.P(10);
            _expCaption.SetBounds(x, y, w, captionH);
            int expTop = y + captionH + PanelTheme.P(4);
            for (int i = 0; i < _expCards.Count; i++)
                _expCards[i].SetBounds(x, expTop + i * (cardH + gap), w, cardH);
            int bottom = expTop + _expCards.Count * (cardH + gap) + PanelTheme.P(8);
            AutoScrollMinSize = new Size(0, bottom);
        }
    }

    /// <summary>
    /// Clean selectable row in the Plugin Store: one checkbox, a title with a small description
    /// underneath and a state pill on the right. Duplicate-name rows are greyed out and cannot be
    /// selected. Drawing happens in logical pixels after PanelTheme.SetQuality applies the UI scale.
    /// </summary>
    internal sealed class MarketItemCard : Control
    {
        public readonly MarketItem Item;
        public readonly MarketEvaluation Evaluation;
        private bool _hover;
        private bool _selected;
        public event Action SelectionChanged;

        public bool Selected { get { return _selected; } }
        public bool Installed { get { return Evaluation.Installed; } }
        public bool UpdateAvailable { get { return Evaluation.UpdateAvailable; } }
        public bool Conflict { get { return Evaluation.Conflict; } }

        public MarketItemCard(MarketEvaluation evaluation)
        {
            Evaluation = evaluation;
            Item = evaluation.Item;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.PageBg;
            Cursor = Conflict ? Cursors.Default : Cursors.Hand;
            TabStop = !Conflict;
            AccessibleName = Item.Name;
            AccessibleDescription = Evaluation.Reason;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = Width / PanelTheme.UiScale, h = Height / PanelTheme.UiScale;
            RectangleF card = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            Color border = _selected ? PanelTheme.Accent : (_hover && !Conflict ? PanelTheme.BorderStrong : PanelTheme.Border);
            Color fill = _selected ? PanelTheme.AccentSoft : (Conflict || _hover ? Color.FromArgb(248, 250, 252) : Color.White);
            PanelTheme.FillRound(g, card, 12f, fill);
            PanelTheme.DrawRound(g, card, 12f, border, _selected ? 1.6f : 1f);

            // Checkbox.
            float boxSize = 19f;
            RectangleF box = new RectangleF(18f, (h - boxSize) / 2f, boxSize, boxSize);
            if (_selected)
            {
                PanelTheme.FillRound(g, box, 5f, PanelTheme.Accent);
                using (Pen check = new Pen(Color.White, 1.8f))
                {
                    check.StartCap = LineCap.Round; check.EndCap = LineCap.Round; check.LineJoin = LineJoin.Round;
                    g.DrawLines(check, new PointF[] { new PointF(box.X + 4.2f, box.Y + 9.6f), new PointF(box.X + 8f, box.Y + 13.4f), new PointF(box.X + 14.8f, box.Y + 5.8f) });
                }
            }
            else if (Conflict)
            {
                PanelTheme.FillRound(g, box, 5f, Color.FromArgb(241, 245, 249));
                PanelTheme.DrawRound(g, box, 5f, Color.FromArgb(203, 213, 225), 1.4f);
                using (Pen dash = new Pen(Color.FromArgb(148, 163, 184), 1.5f))
                    g.DrawLine(dash, box.X + 5.2f, box.Y + 9.5f, box.X + 13.8f, box.Y + 9.5f);
            }
            else PanelTheme.DrawRound(g, box, 5f, Color.FromArgb(148, 163, 184), 1.4f);

            // Right side: state pill. Compute first so the text can be trimmed to the remaining width.
            string state;
            Color stateColor;
            Color stateBg;
            if (Conflict) { state = "重名 · 不下载"; stateColor = Color.FromArgb(185, 28, 28); stateBg = Color.FromArgb(254, 226, 226); }
            else if (UpdateAvailable) { state = "可更新"; stateColor = Color.FromArgb(180, 83, 9); stateBg = Color.FromArgb(254, 243, 199); }
            else if (Installed) { state = "已安装"; stateColor = Color.FromArgb(4, 120, 87); stateBg = Color.FromArgb(209, 250, 229); }
            else { state = "未安装"; stateColor = PanelTheme.TextMuted; stateBg = Color.FromArgb(241, 245, 249); }
            Font stateFont = PanelTheme.GetFont(10.5f, FontStyle.Bold);
            float sw = g.MeasureString(state, stateFont).Width + 20f;
            RectangleF sr = new RectangleF(w - sw - 18f, (h - 24f) / 2f, sw, 24f);
            PanelTheme.FillRound(g, sr, 12f, stateBg);
            PanelTheme.DrawText(g, state, stateFont, stateColor, sr.X, sr.Y, sr.Width, sr.Height, StringAlignment.Center, StringAlignment.Center);

            // Title and description.
            float titleX = 49f;
            float textW = Math.Max(60f, sr.X - titleX - 16f);
            Color titleColor = Conflict ? PanelTheme.TextMuted : PanelTheme.TextPrimary;
            float titleY = h / 2f - 20f;
            PanelTheme.DrawText(g, Item.Name, PanelTheme.GetFont(14f, FontStyle.Bold), titleColor, titleX, titleY, textW, 20f, StringAlignment.Near, StringAlignment.Center, false, true);
            string sub = Item.Description;
            if (Conflict) sub = Evaluation.Reason;
            else if (string.IsNullOrEmpty(sub)) sub = Item.Id + " · v" + Item.Version;
            else sub = "v" + Item.Version + " · " + sub;
            PanelTheme.DrawText(g, sub, PanelTheme.GetFont(11.5f), Conflict ? PanelTheme.TextMuted : PanelTheme.TextSecondary, titleX, titleY + 21f, textW, 18f, StringAlignment.Near, StringAlignment.Center, false, true);
        }

        private void Toggle()
        {
            if (Conflict) return;
            _selected = !_selected;
            Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }
        protected override void OnClick(EventArgs e) { Toggle(); base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; Toggle(); return; } base.OnKeyDown(e); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    }
}
