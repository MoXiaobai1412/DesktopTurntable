using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>外观与灰幕 · 灰幕背景: visual effect chooser, plugin manager and store entry.</summary>
    internal sealed class BackdropCenterPage : Panel
    {
        private readonly WheelController _controller;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly Action _openStore;
        private readonly PillButton _storeButton;
        private readonly PillButton _reloadButton;
        private readonly PillButton _openButton;
        private readonly SectionLabel _effectsCaption;
        private readonly SectionLabel _manageCaption;
        private readonly SectionLabel _manageEmpty;
        private readonly List<EffectCard> _cards = new List<EffectCard>();
        private readonly List<PluginCard> _manageCards = new List<PluginCard>();
        private string _builtSignature = "";
        private string _manageSignature = "";

        public BackdropCenterPage(WheelController controller, Action<string, bool> notify, Action refreshAll, Action openStore)
        {
            _controller = controller;
            _notify = notify;
            _refreshAll = refreshAll;
            _openStore = openStore;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _storeButton = new PillButton("特效商店 →", PillButtonStyle.Primary);
            _reloadButton = new PillButton("重新加载", PillButtonStyle.Secondary);
            _openButton = new PillButton("打开特效文件夹", PillButtonStyle.Secondary);
            _effectsCaption = new SectionLabel("灰幕背景特效", "", false);
            _manageCaption = new SectionLabel("已下载的灰幕特效插件", "", false);
            _manageEmpty = new SectionLabel("还没有下载任何灰幕特效插件，点击上方「特效商店」获取。", "", true);
            Controls.Add(_storeButton);
            Controls.Add(_reloadButton);
            Controls.Add(_openButton);
            Controls.Add(_effectsCaption);
            Controls.Add(_manageCaption);
            Controls.Add(_manageEmpty);
            _storeButton.Click += delegate { if (_openStore != null) _openStore(); };
            _reloadButton.Click += OnReload;
            _openButton.Click += OnOpenFolder;
        }

        public void RefreshState()
        {
            using (PanelScrollLayout.Begin(this))
            {
                List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
                List<BackdropEffectEntry> enabled = new List<BackdropEffectEntry>();
                for (int i = 0; i < all.Count; i++) if (all[i].Enabled) enabled.Add(all[i]);
                string sig = EffectSignature(enabled);
                if (sig != _builtSignature) RebuildEffectCards(enabled);
                string current = AppSettings.GetBackdropEffect();
                bool foundCurrent = false;
                for (int i = 0; i < _cards.Count; i++)
                {
                    bool sel = string.Equals(_cards[i].EffectId, current, StringComparison.OrdinalIgnoreCase);
                    _cards[i].Selected = sel;
                    if (sel) foundCurrent = true;
                }
                _effectsCaption.Trailing = "共 " + enabled.Count + " 种 · 点击卡片立即切换" + (foundCurrent ? "" : " · 当前设置不可用");
                _effectsCaption.Invalidate();

                List<ManagedPluginGroup> groups = PluginGroupPage.CollectEffectGroups();
                string manageSig = ManageSignature(groups);
                if (manageSig != _manageSignature) RebuildManageCards(groups);
                _manageCaption.Trailing = groups.Count > 0 ? "共 " + groups.Count + " 个 · 可启用、停用或删除" : "共 0 个";
                _manageCaption.Invalidate();
                _manageEmpty.Visible = groups.Count == 0;
                ArrangeAll();
            }
        }

        private static string EffectSignature(List<BackdropEffectEntry> entries)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                BackdropEffectEntry e = entries[i];
                sb.Append(e.Id).Append('|').Append(e.DisplayName).Append('|').Append(e.Animated).Append(';');
            }
            return sb.ToString();
        }

        private static string ManageSignature(List<ManagedPluginGroup> groups)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                sb.Append(g.Id).Append('|').Append(g.DisplayName).Append('|').Append(g.Meta).Append('|').Append(g.Source).Append('|').Append(g.Enabled).Append(';');
            }
            return sb.ToString();
        }

        private void RebuildEffectCards(List<BackdropEffectEntry> entries)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                EffectCard c = _cards[i];
                c.SelectedRequested -= OnSelectEffect;
                Controls.Remove(c);
                c.Dispose();
            }
            _cards.Clear();
            _builtSignature = EffectSignature(entries);
            for (int i = 0; i < entries.Count; i++)
            {
                BackdropEffectEntry e = entries[i];
                EffectCard c = new EffectCard(e, EffectCard.Describe(e.Id));
                c.SelectedRequested += OnSelectEffect;
                _cards.Add(c);
                Controls.Add(c);
            }
            ArrangeAll();
        }

        private void RebuildManageCards(List<ManagedPluginGroup> groups)
        {
            for (int i = 0; i < _manageCards.Count; i++)
            {
                PluginCard c = _manageCards[i];
                c.EnabledRequested -= OnEnabledRequested;
                c.DeleteRequested -= OnDeleteRequested;
                Controls.Remove(c);
                c.Dispose();
            }
            _manageCards.Clear();
            _manageSignature = ManageSignature(groups);
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                PluginCard c = new PluginCard(g.Id, g.DisplayName, "灰幕背景特效", g.Meta, g.Source, false, g.Enabled, true);
                c.EnabledRequested += OnEnabledRequested;
                c.DeleteRequested += OnDeleteRequested;
                _manageCards.Add(c);
                Controls.Add(c);
            }
            ArrangeAll();
        }

        private void OnSelectEffect(string id)
        {
            BackdropEffectEntry entry = BackdropEffectRegistry.Find(id);
            if (entry == null) return;
            AppSettings.SetBackdropEffect(entry.Id);
            try { _controller.SetBackdropEffect(entry.Id); } catch (Exception ex) { AppLog.Error("SetBackdropEffect from panel failed", ex); }
            if (_notify != null) _notify("灰幕背景特效已切换为：" + entry.DisplayName, true);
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

        private void OnEnabledRequested(PluginCard card, bool enabled)
        {
            bool ok = false;
            try { ok = BackdropEffectRegistry.SetEnabled(card.PluginId, enabled); }
            catch (Exception ex) { AppLog.Error("Set effect plugin state failed", ex); }
            if (!ok)
            {
                if (_notify != null) _notify("无法更新灰幕特效插件状态：" + card.DisplayName, false);
            }
            else
            {
                string changed = enabled ? null : EnsureUsableBackdrop();
                if (enabled) EnsureUsableBackdrop();
                if (_notify != null)
                {
                    string msg = (enabled ? "已启用灰幕特效插件：" : "已停用灰幕特效插件：") + card.DisplayName + "。";
                    if (changed != null) msg += " 当前灰幕已切换到：" + changed + "。";
                    _notify(msg, true);
                }
            }
            _manageSignature = "\0force";
            if (_refreshAll != null) _refreshAll();
        }

        private void OnDeleteRequested(PluginCard card)
        {
            string text = "确定要删除这个灰幕特效插件吗？\r\n\r\n" + card.DisplayName + "\r\n" + card.SourcePath +
                "\r\n\r\n插件文件将被删除，随后仍可从特效商店重新下载。";
            if (MessageBox.Show(FindForm(), text, "删除插件", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            bool deferred = false, ok = false;
            string error = null;
            try { ok = BackdropEffectRegistry.Uninstall(card.PluginId, out deferred); }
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
                changed = EnsureUsableBackdrop();
            }
            catch (Exception ex) { AppLog.Error("Reload effects after uninstall failed", ex); }
            if (_notify != null)
            {
                string msg = deferred ? "已移除灰幕特效插件：" + card.DisplayName + "。插件文件将在下次启动桌面转盘时自动删除。" : "已删除灰幕特效插件：" + card.DisplayName + "。";
                if (changed != null) msg += " 当前灰幕已切换到：" + changed + "。";
                _notify(msg, true);
            }
            _manageSignature = "\0force";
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
            _manageSignature = "\0force";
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
            if (_storeButton == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int top = PanelTheme.P(2);
                _storeButton.SetBounds(x, top, PanelTheme.P(148), PanelTheme.P(38));
                int openW = PanelTheme.P(132), reloadW = PanelTheme.P(94);
                _openButton.SetBounds(x + w - openW, top + PanelTheme.P(3), openW, PanelTheme.P(32));
                _reloadButton.SetBounds(_openButton.Left - PanelTheme.P(8) - reloadW, top + PanelTheme.P(3), reloadW, PanelTheme.P(32));
                int captionY = top + PanelTheme.P(50);
                int captionH = PanelTheme.P(20);
                _effectsCaption.SetBounds(x, captionY, w, captionH);
                int cardTop = captionY + captionH + PanelTheme.P(8);
                int gap = PanelTheme.P(10), colGap = PanelTheme.P(12);
                int colW = (w - colGap) / 2;
                int cardH = PanelTheme.P(72);
                for (int i = 0; i < _cards.Count; i++)
                {
                    int col = i % 2, row = i / 2;
                    _cards[i].SetBounds(x + col * (colW + colGap), cardTop + row * (cardH + gap), colW, cardH);
                }
                int rows = (_cards.Count + 1) / 2;
                int y = rows > 0 ? cardTop + rows * (cardH + gap) + PanelTheme.P(12) : cardTop + PanelTheme.P(20);
                _manageCaption.SetBounds(x, y, w, PanelTheme.P(22));
                y += PanelTheme.P(28);
                if (_manageCards.Count == 0)
                {
                    if (_manageEmpty != null) _manageEmpty.SetBounds(x, y, w, PanelTheme.P(24));
                    y += PanelTheme.P(34);
                }
                else
                {
                    if (_manageEmpty != null) _manageEmpty.Visible = false;
                    int manageH = PanelTheme.P(92), manageGap = PanelTheme.P(8);
                    for (int i = 0; i < _manageCards.Count; i++)
                        _manageCards[i].SetBounds(x, y + i * (manageH + manageGap), w, manageH);
                    y += _manageCards.Count * (manageH + manageGap);
                }
                AutoScrollMinSize = new Size(0, y + PanelTheme.P(18));
            }
        }
    }
}
