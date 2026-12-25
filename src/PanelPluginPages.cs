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

    /// <summary>已安装插件管理：转盘空间-插件拓展或灰幕背景页共用。</summary>
    internal sealed class PluginGroupPage : Panel
    {
        private readonly WheelController _controller;
        private readonly bool _isEffect;
        private readonly Action<string, bool> _notify;
        private readonly Action _refreshAll;
        private readonly Action _openStore;
        private readonly PillButton _storeButton;
        private readonly SectionLabel _storeHint;
        private readonly SectionLabel _caption;
        private readonly PillButton _reloadButton;
        private readonly PillButton _openButton;
        private readonly EmptyStateCard _empty;
        private readonly List<PluginCard> _cards = new List<PluginCard>();
        private string _signature = "";

        public PluginGroupPage(WheelController controller, bool isEffect, Action<string, bool> notify, Action refreshAll, Action openStore)
        {
            _controller = controller;
            _isEffect = isEffect;
            _notify = notify;
            _refreshAll = refreshAll;
            _openStore = openStore;
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _storeButton = new PillButton(isEffect ? "特效商店 →" : "插件商店 →", PillButtonStyle.Primary);
            _storeHint = new SectionLabel(isEffect ? "想要更多灰幕特效？到特效商店下载、更新，自动检测重名。" : "想要更多转盘拓展？到插件商店下载、更新，自动检测重名。", "", true);
            _storeHint.HintAlignment = StringAlignment.Near;
            _storeHint.Trailing = "";
            _caption = new SectionLabel(isEffect ? "已下载的灰幕特效插件" : "已安装的转盘拓展插件", "", false);
            _reloadButton = new PillButton("重新加载", PillButtonStyle.Secondary);
            _openButton = new PillButton(isEffect ? "打开特效文件夹" : "打开拓展文件夹", PillButtonStyle.Secondary);
            _empty = new EmptyStateCard(isEffect ? "还没有下载灰幕特效插件" : "还没有安装转盘拓展插件",
                isEffect ? "点击上方「特效商店」下载；下载后即可在这里启用、停用或删除。" : "点击上方「插件商店」下载；安装后即可在这里启用、停用或删除。");
            Controls.Add(_storeButton);
            Controls.Add(_storeHint);
            Controls.Add(_caption);
            Controls.Add(_reloadButton);
            Controls.Add(_openButton);
            Controls.Add(_empty);
            _storeButton.Click += delegate { if (_openStore != null) _openStore(); };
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
                string sig = SignatureOf(groups);
                if (sig != _signature) RebuildCards(groups);
                _caption.Trailing = groups.Count > 0
                    ? "共 " + groups.Count + " 个 · 已启用 " + EnabledGroups(groups) + " 个"
                    : "共 0 个";
                _caption.Invalidate();
                _empty.Visible = groups.Count == 0;
                ArrangeAll();
            }
        }

        private static int EnabledGroups(List<ManagedPluginGroup> groups)
        {
            int n = 0;
            for (int i = 0; i < groups.Count; i++) if (groups[i].Enabled) n++;
            return n;
        }

        private void RebuildCards(List<ManagedPluginGroup> groups)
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
            _signature = SignatureOf(groups);
            for (int i = 0; i < groups.Count; i++)
            {
                ManagedPluginGroup g = groups[i];
                string kind = _isEffect ? "灰幕背景特效" : (g.Resident ? "常驻插件" : "转盘空间拓展");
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
            if (_storeButton == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int x = PanelTheme.P(24);
                int w = Math.Max(PanelTheme.P(240), ClientSize.Width - PanelTheme.P(48));
                int top = PanelTheme.P(2);
                int storeW = PanelTheme.P(148);
                _storeButton.SetBounds(x, top, storeW, PanelTheme.P(38));
                _storeHint.SetBounds(x + storeW + PanelTheme.P(12), top + PanelTheme.P(4), w - storeW - PanelTheme.P(12), PanelTheme.P(30));
                int capY = top + PanelTheme.P(48);
                _caption.SetBounds(x, capY, Math.Max(PanelTheme.P(120), w - PanelTheme.P(260)), PanelTheme.P(22));
                int reloadW = PanelTheme.P(94), openW = PanelTheme.P(126);
                _openButton.SetBounds(x + w - openW, capY - PanelTheme.P(4), openW, PanelTheme.P(30));
                _reloadButton.SetBounds(_openButton.Left - PanelTheme.P(8) - reloadW, capY - PanelTheme.P(4), reloadW, PanelTheme.P(30));
                int cardsY = capY + PanelTheme.P(30);
                int cardH = PanelTheme.P(92), gap = PanelTheme.P(8);
                for (int i = 0; i < _cards.Count; i++) _cards[i].SetBounds(x, cardsY + i * (cardH + gap), w, cardH);
                if (_empty != null)
                {
                    _empty.SetBounds(x, cardsY, w, PanelTheme.P(150));
                    _empty.BringToFront();
                }
                int bottom = _cards.Count > 0 ? cardsY + _cards.Count * (cardH + gap) + PanelTheme.P(16) : cardsY + PanelTheme.P(174);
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
