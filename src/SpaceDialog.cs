using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Editor for the up-to-6 items pinned on the first ring of the wheel space.</summary>
    internal sealed class SpaceDialog : Form
    {
        private readonly ListBox _list;
        private readonly List<string> _paths = new List<string>();
        private readonly Label _count;
        private readonly Button _remove;
        private readonly Button _up;
        private readonly Button _down;

        public SpaceDialog()
        {
            Text = "转盘空间 · 常用项";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ShowIcon = true;
            ClientSize = new Size(620, 440);
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.FromArgb(250, 250, 252);

            Label header = new Label();
            header.Text = "最多绑定 6 个常用文件夹（含文件夹快捷方式）或应用。在桌面空白处长按 0.5 秒打开“转盘空间”（圆心在鼠标位置），它们显示在第一层；把鼠标停在文件夹上 0.5 秒可继续展开。第二层显示当前打开的应用窗口，可用滚轮翻页。\r\n也可以直接在桌面图标上右键“固定到转盘”，或把文件夹、程序、快捷方式拖到下面的列表里。";
            header.SetBounds(16, 10, 588, 58);
            Controls.Add(header);

            _list = new ListBox();
            _list.SetBounds(16, 76, 500, 302);
            _list.IntegralHeight = false;
            _list.AllowDrop = true;
            _list.DragEnter += OnDragEnter;
            _list.DragDrop += OnDragDrop;
            _list.SelectedIndexChanged += OnSelectionChanged;
            Controls.Add(_list);

            _count = new Label();
            _count.SetBounds(16, 386, 260, 20);
            _count.ForeColor = Color.FromArgb(90, 94, 102);
            Controls.Add(_count);

            int bx = 530;
            Button addFolder = new Button();
            addFolder.Text = "添加文件夹…";
            addFolder.SetBounds(bx, 76, 78, 30);
            addFolder.Click += OnAddFolder;
            Controls.Add(addFolder);

            Button addApp = new Button();
            addApp.Text = "添加应用…";
            addApp.SetBounds(bx, 112, 78, 30);
            addApp.Click += OnAddApp;
            Controls.Add(addApp);

            _remove = new Button();
            _remove.Text = "移除";
            _remove.SetBounds(bx, 148, 78, 30);
            _remove.Click += OnRemove;
            Controls.Add(_remove);

            _up = new Button();
            _up.Text = "上移";
            _up.SetBounds(bx, 184, 78, 30);
            _up.Click += OnUp;
            Controls.Add(_up);

            _down = new Button();
            _down.Text = "下移";
            _down.SetBounds(bx, 220, 78, 30);
            _down.Click += OnDown;
            Controls.Add(_down);

            Button ok = new Button();
            ok.Text = "保存";
            ok.SetBounds(430, 398, 80, 30);
            ok.Click += OnSave;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(520, 398, 86, 30);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;

            _paths.AddRange(SpacePins.Normalize(SpacePins.Load()));
            RefreshList(-1);
        }

        private static string Describe(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    return "[文件夹] " + Path.GetFileName(path.TrimEnd('\\', '/')) + "    " + path;
                if (File.Exists(path))
                {
                    string ext = Path.GetExtension(path);
                    return "[应用/快捷方式] " + Path.GetFileNameWithoutExtension(path) + "    " + path;
                }
            }
            catch { }
            return "[已不存在] " + path;
        }

        private void RefreshList(int select)
        {
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                for (int i = 0; i < _paths.Count; i++) _list.Items.Add(Describe(_paths[i]));
                if (select >= 0 && select < _list.Items.Count) _list.SelectedIndex = select;
            }
            finally { _list.EndUpdate(); }
            _count.Text = "已绑定 " + _paths.Count + " / " + SpacePins.MaxPins;
            bool hasSel = _list.SelectedIndex >= 0;
            _remove.Enabled = hasSel;
            _up.Enabled = hasSel && _list.SelectedIndex > 0;
            _down.Enabled = hasSel && _list.SelectedIndex < _paths.Count - 1;
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            bool hasSel = _list.SelectedIndex >= 0;
            _remove.Enabled = hasSel;
            _up.Enabled = hasSel && _list.SelectedIndex > 0;
            _down.Enabled = hasSel && _list.SelectedIndex < _paths.Count - 1;
        }

        private void AddPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { path = Path.GetFullPath(path.Trim().Trim('"')); }
            catch { return; }
            if (!Directory.Exists(path) && !File.Exists(path)) return;
            for (int i = 0; i < _paths.Count; i++)
                if (string.Equals(_paths[i], path, StringComparison.OrdinalIgnoreCase)) return;
            if (_paths.Count >= SpacePins.MaxPins)
            {
                MessageBox.Show(this, "最多只能绑定 " + SpacePins.MaxPins + " 个常用项，请先移除一项再加。", "转盘空间", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _paths.Add(path);
        }

        private void OnAddFolder(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog())
            {
                fb.Description = "选择要绑定的文件夹（如果要从桌面快捷方式添加，请用“添加应用…”选择 .lnk）";
                fb.ShowNewFolderButton = false;
                try { fb.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); }
                catch { }
                if (fb.ShowDialog(this) != DialogResult.OK) return;
                AddPath(fb.SelectedPath);
                RefreshList(_paths.Count - 1);
            }
        }

        private void OnAddApp(object sender, EventArgs e)
        {
            using (OpenFileDialog od = new OpenFileDialog())
            {
                od.Title = "选择应用或快捷方式（文件夹快捷方式 .lnk 也可以）";
                od.Filter = "程序与快捷方式|*.exe;*.lnk;*.url;*.bat;*.cmd;*.com|所有文件|*.*";
                od.CheckFileExists = true;
                od.Multiselect = true;
                try { od.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); }
                catch { }
                if (od.ShowDialog(this) != DialogResult.OK) return;
                for (int i = 0; i < od.FileNames.Length; i++) AddPath(od.FileNames[i]);
                RefreshList(_paths.Count - 1);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Link;
            else e.Effect = DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            for (int i = 0; i < files.Length; i++) AddPath(files[i]);
            RefreshList(_paths.Count - 1);
        }

        private void OnRemove(object sender, EventArgs e)
        {
            int idx = _list.SelectedIndex;
            if (idx < 0 || idx >= _paths.Count) return;
            _paths.RemoveAt(idx);
            RefreshList(Math.Min(idx, _paths.Count - 1));
        }

        private void OnUp(object sender, EventArgs e)
        {
            int idx = _list.SelectedIndex;
            if (idx <= 0 || idx >= _paths.Count) return;
            string tmp = _paths[idx - 1];
            _paths[idx - 1] = _paths[idx];
            _paths[idx] = tmp;
            RefreshList(idx - 1);
        }

        private void OnDown(object sender, EventArgs e)
        {
            int idx = _list.SelectedIndex;
            if (idx < 0 || idx >= _paths.Count - 1) return;
            string tmp = _paths[idx + 1];
            _paths[idx + 1] = _paths[idx];
            _paths[idx] = tmp;
            RefreshList(idx + 1);
        }

        private void OnSave(object sender, EventArgs e)
        {
            if (!SpacePins.Save(_paths))
            {
                MessageBox.Show(this, "保存失败，请检查 " + SpacePins.DataFile + " 是否可写。", "转盘空间", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
