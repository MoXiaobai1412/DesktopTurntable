using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Small SVG icon editor launched from the Explorer context-menu verb. The user can paste
    /// SVG markup or pick a .svg file, preview it, save it per folder/shortcut, or restore the
    /// default icon.
    /// </summary>
    internal sealed class IconDialog : Form
    {
        private readonly string _targetPath;
        private readonly string _sourcePath;
        private readonly TextBox _svgBox;
        private readonly PictureBox _preview;
        private readonly Label _status;
        private readonly Button _saveButton;
        private readonly Button _defaultButton;
        private readonly System.Windows.Forms.Timer _debounce;

        public IconDialog(string targetPath, string sourcePath)
        {
            _targetPath = targetPath;
            _sourcePath = sourcePath;

            Text = "更改图标 · " + Path.GetFileName(targetPath.TrimEnd('\\', '/'));
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ShowIcon = true;
            ClientSize = new Size(640, 520);
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.FromArgb(250, 250, 252);

            Label header = new Label();
            header.Text = "输入或粘贴 SVG 代码，或选择一个 .svg 图片文件。保存后会同时替换它在桌面上显示的图标和转盘里的图标。";
            header.SetBounds(16, 12, 608, 40);
            Controls.Add(header);

            Label pathLabel = new Label();
            pathLabel.Text = "目标：" + sourcePath;
            pathLabel.ForeColor = Color.FromArgb(90, 94, 102);
            pathLabel.AutoEllipsis = true;
            pathLabel.SetBounds(16, 52, 608, 20);
            Controls.Add(pathLabel);

            _svgBox = new TextBox();
            _svgBox.Multiline = true;
            _svgBox.ScrollBars = ScrollBars.Both;
            _svgBox.WordWrap = false;
            _svgBox.Font = new Font("Consolas", 9f);
            _svgBox.SetBounds(16, 78, 440, 330);
            _svgBox.TextChanged += delegate { SchedulePreview(); };
            Controls.Add(_svgBox);

            _preview = new PictureBox();
            _preview.BorderStyle = BorderStyle.FixedSingle;
            _preview.BackColor = Color.FromArgb(32, 34, 40);
            _preview.SizeMode = PictureBoxSizeMode.CenterImage;
            _preview.SetBounds(472, 78, 152, 152);
            Controls.Add(_preview);

            _status = new Label();
            _status.ForeColor = Color.FromArgb(90, 94, 102);
            _status.SetBounds(472, 236, 152, 90);
            Controls.Add(_status);

            Button pick = new Button();
            pick.Text = "选择 SVG 文件…";
            pick.SetBounds(472, 334, 152, 32);
            pick.Click += OnPickFile;
            Controls.Add(pick);

            Button sample = new Button();
            sample.Text = "填入示例";
            sample.SetBounds(472, 372, 152, 32);
            sample.Click += OnSample;
            Controls.Add(sample);

            _defaultButton = new Button();
            _defaultButton.Text = "恢复默认图标";
            _defaultButton.SetBounds(16, 474, 120, 32);
            _defaultButton.Click += OnRestoreDefault;
            Controls.Add(_defaultButton);

            _saveButton = new Button();
            _saveButton.Text = "保存";
            _saveButton.SetBounds(424, 474, 96, 32);
            _saveButton.Click += OnSave;
            Controls.Add(_saveButton);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(528, 474, 96, 32);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;
            AcceptButton = _saveButton;

            _debounce = new System.Windows.Forms.Timer();
            _debounce.Interval = 220;
            _debounce.Tick += delegate
            {
                _debounce.Stop();
                UpdatePreview();
            };

            string existing = CustomIcons.ReadSvg(_sourcePath);
            if (!string.IsNullOrEmpty(existing)) _svgBox.Text = existing;
            _defaultButton.Enabled = DesktopIconApplier.CanRestore(_sourcePath);
            UpdatePreview();
        }

        /// <summary>Entry point for the Explorer context-menu verb (--change-icon "path").</summary>
        public static void ShowForPath(string argument)
        {
            string sourcePath;
            try { sourcePath = Path.GetFullPath(argument); }
            catch
            {
                MessageBox.Show("无效的路径。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string folderPath = null;
            if (Directory.Exists(sourcePath)) folderPath = sourcePath;
            else if (string.Equals(Path.GetExtension(sourcePath), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                try { folderPath = ShortcutResolver.ResolveFolder(sourcePath); } catch { }
            }
            if (string.IsNullOrEmpty(folderPath))
            {
                MessageBox.Show("仅支持文件夹，或目标为文件夹的快捷方式（.lnk）。\r\n指向文件或程序的快捷方式不能设置文件夹图标。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (IconDialog dlg = new IconDialog(folderPath, sourcePath))
            {
                dlg.Shown += delegate
                {
                    try
                    {
                        dlg.WindowState = FormWindowState.Normal;
                        dlg.Activate();
                        dlg.BringToFront();
                        Native.SetForegroundWindow(dlg.Handle);
                    }
                    catch { }
                };
                dlg.ShowDialog();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_debounce != null) _debounce.Dispose();
                Image old = _preview.Image;
                _preview.Image = null;
                if (old != null) old.Dispose();
            }
            base.Dispose(disposing);
        }

        private void SchedulePreview()
        {
            _debounce.Stop();
            _debounce.Start();
        }

        private void UpdatePreview()
        {
            string text = _svgBox.Text;
            Image old = _preview.Image;
            _preview.Image = null;
            if (old != null) old.Dispose();
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                _status.Text = "预览区\r\n输入 SVG 后显示。";
                return;
            }
            string error;
            Bitmap bmp = SvgRenderer.Render(text, 128, out error);
            if (bmp == null)
            {
                _status.Text = "SVG 无法解析：" + (error ?? "格式不受支持");
                _status.ForeColor = Color.FromArgb(190, 60, 60);
                return;
            }
            _status.ForeColor = Color.FromArgb(90, 94, 102);
            _status.Text = "预览（128 × 128）";
            _preview.Image = bmp;
        }

        private void OnPickFile(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 SVG 图片";
                dlg.Filter = "SVG 图片 (*.svg)|*.svg|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    FileInfo fi = new FileInfo(dlg.FileName);
                    if (fi.Length > 800000)
                    {
                        MessageBox.Show(this, "SVG 文件过大（上限约 800 KB）。", "桌面转盘", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    string text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                    string error;
                    Bitmap test = SvgRenderer.Render(text, 128, out error);
                    if (test == null)
                    {
                        MessageBox.Show(this, "该 SVG 文件无法解析：" + (error ?? "格式不受支持"), "桌面转盘", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    test.Dispose();
                    _svgBox.Text = text;
                    UpdatePreview();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "读取 SVG 文件失败：" + ex.Message, "桌面转盘", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void OnSample(object sender, EventArgs e)
        {
            _svgBox.Text = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 100\">\r\n  <defs><linearGradient id=\"g\" x1=\"0\" y1=\"0\" x2=\"1\" y2=\"1\"><stop offset=\"0\" stop-color=\"#ffd166\"/><stop offset=\"1\" stop-color=\"#ef476f\"/></linearGradient></defs>\r\n  <circle cx=\"50\" cy=\"50\" r=\"44\" fill=\"url(#g)\"/>\r\n  <path d=\"M30 50 L46 66 L72 36\" fill=\"none\" stroke=\"#ffffff\" stroke-width=\"8\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>\r\n</svg>";
            UpdatePreview();
        }

        private void OnSave(object sender, EventArgs e)
        {
            string text = _svgBox.Text;
            string error;
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                MessageBox.Show(this, "请先输入 SVG 代码或选择 SVG 文件。", "桌面转盘", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Bitmap test = SvgRenderer.Render(text, 128, out error);
            if (test == null)
            {
                MessageBox.Show(this, "SVG 无法解析：" + (error ?? "格式不受支持"), "桌面转盘", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            test.Dispose();
            if (!DesktopIconApplier.Apply(_sourcePath, text, out error))
            {
                MessageBox.Show(this, error ?? "保存失败。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            PromptExplorerRefresh();
            DialogResult = DialogResult.OK;
            Close();
        }

        private void PromptExplorerRefresh()
        {
            if (!DesktopIconApplier.IsFolderTarget(_sourcePath)) return;
            DialogResult answer = MessageBox.Show(this,
                "图标已保存。\r\nWindows 不会主动刷新文件夹的桌面图标，需要重启“资源管理器”才能立即显示新图标。\r\n是否现在重启资源管理器？（会关闭已打开的文件资源管理器窗口）",
                "桌面转盘 · 更改图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            string restartError;
            if (!DesktopIconApplier.RestartExplorer(out restartError))
            {
                MessageBox.Show(this, restartError ?? "重启资源管理器失败。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnRestoreDefault(object sender, EventArgs e)
        {
            if (!DesktopIconApplier.CanRestore(_sourcePath))
            {
                _status.Text = "当前没有自定义图标。";
                return;
            }
            if (MessageBox.Show(this, "要恢复此文件夹或快捷方式的默认图标吗？\r\n桌面上显示的图标和转盘里的图标都会恢复。", "桌面转盘 · 更改图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            string error;
            if (!DesktopIconApplier.Restore(_sourcePath, out error))
            {
                MessageBox.Show(this, error ?? "恢复默认图标失败。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            PromptExplorerRefresh();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
