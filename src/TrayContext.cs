using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Tray icon, menu and user-facing messages. Runs on the main UI thread.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        private static volatile TrayContext _instance;

        private readonly WheelController _controller;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _enableItem;
        private readonly ToolStripMenuItem _startupItem;
        private readonly ToolStripMenuItem _effectMenu;
        private readonly Form _invoker;
        private readonly Icon _icon;
        private bool _exiting;

        public TrayContext(WheelController controller)
        {
            _controller = controller;
            _instance = this;

            // Hidden window used as a marshalling target for errors from other threads and to
            // receive WM_COPYDATA from the shell "固定到转盘" command.
            _invoker = new HiddenWindow(OnSpacePinFromShell);
            _invoker.ShowInTaskbar = false;
            _invoker.FormBorderStyle = FormBorderStyle.None;
            _invoker.StartPosition = FormStartPosition.Manual;
            _invoker.Location = new Point(-32000, -32000);
            _invoker.Size = new Size(1, 1);
            _invoker.Opacity = 0;
            IntPtr unused = _invoker.Handle;

            _icon = LoadAppIcon();
            _menu = new ContextMenuStrip();

            ToolStripMenuItem title = new ToolStripMenuItem("桌面转盘");
            title.Enabled = false;
            title.Font = new Font(title.Font, FontStyle.Bold);
            _menu.Items.Add(title);
            ToolStripMenuItem subtitle = new ToolStripMenuItem("长按桌面文件夹 / 空白处 0.5 秒，展开转盘");
            subtitle.Enabled = false;
            _menu.Items.Add(subtitle);
            _menu.Items.Add(new ToolStripSeparator());

            _enableItem = new ToolStripMenuItem("启用长按转盘");
            _enableItem.CheckOnClick = false;
            _enableItem.Click += OnToggleEnabled;
            _menu.Items.Add(_enableItem);

            _startupItem = new ToolStripMenuItem("开机自动启动");
            _startupItem.CheckOnClick = false;
            _startupItem.Click += OnToggleStartup;
            _menu.Items.Add(_startupItem);

            _effectMenu = new ToolStripMenuItem("灰幕背景特效");
            _menu.Items.Add(_effectMenu);
            BuildEffectMenu();

            ToolStripMenuItem spaceItem = new ToolStripMenuItem("转盘空间常用项…");
            spaceItem.Click += OnSpacePins;
            _menu.Items.Add(spaceItem);

            ToolStripMenuItem help = new ToolStripMenuItem("使用说明");
            help.Click += OnHelp;
            _menu.Items.Add(help);
            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exit = new ToolStripMenuItem("退出");
            exit.Click += OnExit;
            _menu.Items.Add(exit);

            _tray = new NotifyIcon();
            _tray.Icon = _icon;
            _tray.Text = "桌面转盘";
            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += OnHelp;
            _tray.Visible = true;

            RefreshMenuState();
            _tray.ShowBalloonTip(4000, "桌面转盘", "长按桌面文件夹 0.5 秒，拖动到图标上松开即可启动。", ToolTipIcon.Info);
            AppLog.Debug("Tray started, enabled=" + _enableItem.Checked);
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch { }
            return (Icon)SystemIcons.Application.Clone();
        }

        private void OnSpacePinFromShell(string path)
        {
            string message;
            SpacePins.TryAdd(path, out message);
            try
            {
                if (_tray != null) _tray.ShowBalloonTip(3200, "桌面转盘", message, ToolTipIcon.Info);
            }
            catch { }
        }

        /// <summary>Top-level hidden window with a fixed title so --pin-space can find it.</summary>
        private sealed class HiddenWindow : Form
        {
            private readonly Action<string> _onPin;

            public HiddenWindow(Action<string> onPin)
            {
                _onPin = onPin;
                Text = SpacePinCommand.HiddenWindowTitle;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Native.WM_COPYDATA)
                {
                    string path = SpacePinCommand.DecodeCopyData(m.LParam);
                    if (path != null)
                    {
                        try { if (_onPin != null) _onPin(path); }
                        catch { }
                        m.Result = new IntPtr(1);
                        return;
                    }
                }
                base.WndProc(ref m);
            }
        }

        public static void ReportError(string message)
        {
            TrayContext tray = _instance;
            if (tray == null || tray._exiting)
            {
                AppLog.Error("Controller error: " + message, null);
                return;
            }
            tray.PostToUi(delegate
            {
                if (tray._exiting) return;
                try
                {
                    tray._tray.ShowBalloonTip(6000, "桌面转盘", message, ToolTipIcon.Warning);
                }
                catch { }
            });
        }

        private void PostToUi(Action action)
        {
            try
            {
                if (_invoker != null && _invoker.IsHandleCreated && !_invoker.IsDisposed)
                    _invoker.BeginInvoke(action);
            }
            catch (Exception ex) { AppLog.Error("PostToUi failed", ex); }
        }

        private void RefreshMenuState()
        {
            _enableItem.Checked = AppSettings.IsEnabled();
            _startupItem.Checked = AppSettings.IsAutoStart();
        }

        private void OnToggleEnabled(object sender, EventArgs e)
        {
            bool next = !_enableItem.Checked;
            AppSettings.SetEnabled(next);
            _enableItem.Checked = next;
            _controller.SetEnabled(next);
            if (!next) _controller.SetEnabled(false);
            _tray.ShowBalloonTip(2500, "桌面转盘", next ? "已启用长按转盘。" : "已暂停长按转盘，托盘图标仍保留。", ToolTipIcon.Info);
        }

        private void OnToggleStartup(object sender, EventArgs e)
        {
            bool next = !_startupItem.Checked;
            AppSettings.SetAutoStart(next);
            _startupItem.Checked = AppSettings.IsAutoStart();
            _tray.ShowBalloonTip(2500, "桌面转盘", _startupItem.Checked ? "已设置为开机自动启动。" : "已取消开机自动启动。", ToolTipIcon.Info);
        }

        private void BuildEffectMenu()
        {
            _effectMenu.DropDownItems.Clear();
            string current = AppSettings.GetBackdropEffect();
            List<BackdropEffectEntry> all = BackdropEffectRegistry.All();
            bool anyChecked = false;
            for (int i = 0; i < all.Count; i++)
            {
                BackdropEffectEntry entry = all[i];
                ToolStripMenuItem item = new ToolStripMenuItem(entry.DisplayName + (entry.Animated ? "（动态）" : "") + (entry.BuiltIn ? "" : "  ［插件］"));
                item.Tag = entry.Id;
                item.Checked = string.Equals(entry.Id, current, StringComparison.OrdinalIgnoreCase);
                if (item.Checked) anyChecked = true;
                item.Click += OnPickEffect;
                _effectMenu.DropDownItems.Add(item);
            }
            if (!anyChecked && all.Count > 0)
            {
                string def = BackdropEffectRegistry.DefaultId;
                for (int i = 0; i < _effectMenu.DropDownItems.Count; i++)
                {
                    ToolStripMenuItem mi = _effectMenu.DropDownItems[i] as ToolStripMenuItem;
                    if (mi != null && string.Equals(mi.Tag as string, def, StringComparison.OrdinalIgnoreCase)) mi.Checked = true;
                }
            }
            _effectMenu.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem reload = new ToolStripMenuItem("重新加载特效插件");
            reload.Click += OnReloadEffects;
            _effectMenu.DropDownItems.Add(reload);
            ToolStripMenuItem openDir = new ToolStripMenuItem("打开特效文件夹…");
            openDir.Click += OnOpenEffectsFolder;
            _effectMenu.DropDownItems.Add(openDir);
        }

        private void OnPickEffect(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;
            if (item == null) return;
            string id = item.Tag as string;
            if (string.IsNullOrEmpty(id)) return;
            AppSettings.SetBackdropEffect(id);
            _controller.SetBackdropEffect(id);
            BuildEffectMenu();
            BackdropEffectEntry entry = BackdropEffectRegistry.Find(id);
            _tray.ShowBalloonTip(2200, "桌面转盘", "灰幕背景特效：" + (entry != null ? entry.DisplayName : id), ToolTipIcon.Info);
        }

        private void OnReloadEffects(object sender, EventArgs e)
        {
            BackdropEffectRegistry.Reload();
            BuildEffectMenu();
            int total = BackdropEffectRegistry.All().Count;
            _tray.ShowBalloonTip(3000, "桌面转盘", "已重新加载特效：共 " + total + " 个（其中插件 " + BackdropEffectRegistry.PluginCount + " 个）。", ToolTipIcon.Info);
        }

        private void OnOpenEffectsFolder(object sender, EventArgs e)
        {
            try
            {
                string dir = BackdropEffectRegistry.EffectsDirectory;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex) { ReportError("无法打开特效文件夹：" + ex.Message); }
        }

        private void OnSpacePins(object sender, EventArgs e)
        {
            using (SpaceDialog dlg = new SpaceDialog())
            {
                dlg.ShowDialog();
            }
        }

        private void OnHelp(object sender, EventArgs e)
        {
            string text =
                "使用方法：\r\n" +
                "1. 在桌面文件夹图标上按住鼠标左键约 0.5 秒，不要移动，即可展开转盘。\r\n" +
                "   桌面快捷方式（.lnk）仅在目标本身是文件夹时生效：长按展开该文件夹；指向文件/程序的快捷方式不会触发。\r\n" +
                "2. 按住不放并拖动到某个图标上松开，即可启动该项目；移动时图标会高亮。\r\n" +
                "3. 在空白处或原地松开鼠标会关闭转盘；按 Esc 或点右键也会立即关闭。\r\n" +
                "4. 转盘圆心在桌面图标所在位置，最多 3 层圆环；一页放不下时用滚轮、PageUp / PageDown 翻页。\r\n" +
                "5. 多层展开：鼠标停在某个子文件夹或文件夹快捷方式上约 0.5 秒，会在当前鼠标位置展开该文件夹（层数不限），上一层自动退到灰幕之下。\r\n" +
                "   鼠标停在空白位置约 1 秒，退回上一层文件夹。每层都可以独立翻页。\r\n" +
                "6. 转盘空间：在桌面空白处按住鼠标左键约 0.5 秒进入，圆心就在按下的鼠标位置。第一层（内环）是最多 6 个常用文件夹（含文件夹快捷方式）或应用，可在托盘右键“转盘空间常用项…”，或在桌面图标上右键“固定到转盘”添加；停在文件夹上 0.5 秒可继续多层展开，拖到应用上松开即启动。\r\n" +
                "   第二层（外环）显示当前已打开的应用窗口（类似圆形任务栏），拖到窗口图标上松开即可切换到该窗口。鼠标停在窗口图标上时左上角会出现小叉号，拖到叉号上松开即可关闭该应用。\r\n" +
                "   对于 Edge、Chrome 等浏览器窗口，在图标上停留 0.5 秒会展开该浏览器的所有标签页（包括同一浏览器其他窗口及最小化窗口里的标签），拖到某个标签上松开即可直接切换到该页面。窗口多时用滚轮 / PageUp / PageDown 翻页，翻页只切换第二层，第一层的常用项保持不变；靠近屏幕边缘时会自动避开放不下的位置。\r\n" +
                "7. 灰幕背景与动态特效：托盘右键“灰幕背景特效”可选择经典灰幕、深空渐变以及极光、星尘、水波、网格、夜雨、光斑等动态特效。\r\n" +
                "   扩展：把实现 DesktopTurntable.BackdropEffect 的 .dll 放进 %LOCALAPPDATA%\\DesktopTurntable\\effects，再点“重新加载特效插件”（详见 README）。\r\n" +
                "8. 右键桌面上的文件夹、快捷方式或应用可选择“固定到转盘”，快速加入转盘空间第一层（最多 6 个）。\r\n" +
                "   右键桌面文件夹（或目标为文件夹的快捷方式）选择“更改图标”，可粘贴 SVG 代码或选择 .svg 文件设置自定义图标；保存后桌面图标和转盘图标会一起替换，“恢复默认图标”会同时还原桌面图标。\r\n" +
                "   文件夹的桌面图标由 Windows 资源管理器缓存，保存/恢复后程序会询问是否重启资源管理器以立即刷新（会关闭已打开的文件夹窗口）；快捷方式图标会立即更新。\r\n" +
                "9. 列表中的名称不再显示 .lnk / .url 等扩展名；.url 快捷方式会读取其中的图标设置。\r\n" +
                "10. 右键托盘图标可以启用/暂停、设置开机启动或退出。\r\n\r\n" +
                "（“更改图标”“固定到转盘”属于经典菜单项，在 Windows 11 中可能位于“显示更多选项”里。）\r\n" +
                "转盘不会修改或移动任何文件，也不联网。";
            MessageBox.Show(text, "桌面转盘 · 使用说明", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnExit(object sender, EventArgs e)
        {
            if (_exiting) return;
            _exiting = true;
            _instance = null;
            try
            {
                _controller.SetEnabled(false);
                _controller.Dispose();
            }
            catch (Exception ex) { AppLog.Error("Controller shutdown failed", ex); }
            try
            {
                _tray.Visible = false;
                _tray.Dispose();
                _menu.Dispose();
                _icon.Dispose();
                _invoker.Dispose();
            }
            catch { }
            ExitThread();
        }
    }
}
