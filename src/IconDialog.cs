using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Themed SVG icon editor opened from the Explorer context-menu verb. Paste SVG
    /// markup or pick a .svg file, preview it live, save it for the folder/shortcut,
    /// or restore the original desktop icon.
    /// </summary>
    internal sealed class IconDialog : Form
    {
        private readonly string _targetPath;
        private readonly string _sourcePath;
        private readonly TextBox _svgBox;
        private readonly IconPreviewPanel _preview;
        private readonly Label _status;
        private readonly PillButton _saveButton;
        private readonly PillButton _restoreButton;
        private readonly PillButton _pickButton;
        private readonly PillButton _sampleButton;
        private readonly PillButton _iconfontButton;
        private readonly PillButton _cancelButton;
        private readonly System.Windows.Forms.Timer _debounce;
        private string _libraryName;

        public IconDialog(string targetPath, string sourcePath)
        {
            _targetPath = targetPath;
            _sourcePath = sourcePath;
            _libraryName = Path.GetFileNameWithoutExtension(sourcePath);

            Text = "更改图标 · " + Path.GetFileName(targetPath.TrimEnd('\\', '/'));
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ShowIcon = true;
            BackColor = PanelTheme.PageBg;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            float dpiScale = 1f;
            try
            {
                using (Graphics g = CreateGraphics()) dpiScale = Math.Max(1f, g.DpiX / 96f);
                Rectangle work = Screen.FromControl(this).WorkingArea;
                float fit = Math.Min((work.Width - 24f) / 780f, (work.Height - 36f) / 664f);
                PanelTheme.UiScale = Math.Min(dpiScale, Math.Max(0.7f, fit));
            }
            catch { dpiScale = Math.Max(1f, PanelTheme.UiScale); }
            ClientSize = PanelTheme.P(780, 664);

            _svgBox = new TextBox();
            _svgBox.Multiline = true;
            _svgBox.BorderStyle = BorderStyle.None;
            _svgBox.ScrollBars = ScrollBars.Both;
            _svgBox.WordWrap = false;
            _svgBox.AcceptsTab = true;
            _svgBox.Font = new Font("Consolas", PanelTheme.P(14f), GraphicsUnit.Pixel);
            _svgBox.BackColor = Color.White;
            _svgBox.ForeColor = PanelTheme.TextPrimary;
            _svgBox.GotFocus += delegate { Invalidate(); };
            _svgBox.LostFocus += delegate { Invalidate(); };
            _svgBox.TextChanged += delegate { SchedulePreview(); };
            Controls.Add(_svgBox);

            _preview = new IconPreviewPanel();
            _preview.SetBadgeText("");
            Controls.Add(_preview);

            _status = new Label();
            _status.AutoSize = false;
            _status.BackColor = Color.Transparent;
            _status.ForeColor = PanelTheme.TextSecondary;
            _status.Font = PanelTheme.GetFont(PanelTheme.P(12.5f));
            _status.Text = "";
            Controls.Add(_status);

            _pickButton = new PillButton("选择 SVG 文件…", PillButtonStyle.Secondary);
            _pickButton.Font = PanelTheme.GetFont(13.5f);
            _pickButton.Click += OnPickFile;
            Controls.Add(_pickButton);

            _sampleButton = new PillButton("填入示例图标", PillButtonStyle.Secondary);
            _sampleButton.Font = PanelTheme.GetFont(13.5f);
            _sampleButton.Click += OnSample;
            Controls.Add(_sampleButton);

            _iconfontButton = new PillButton("从 Iconfont 选择…", PillButtonStyle.Secondary);
            _iconfontButton.Font = PanelTheme.GetFont(13.5f);
            _iconfontButton.Click += OnPickIconfont;
            Controls.Add(_iconfontButton);

            _restoreButton = new PillButton("恢复默认图标", PillButtonStyle.Danger);
            _restoreButton.Font = PanelTheme.GetFont(13.5f);
            _restoreButton.Click += OnRestoreDefault;
            Controls.Add(_restoreButton);

            _cancelButton = new PillButton("取消", PillButtonStyle.Secondary);
            _cancelButton.Font = PanelTheme.GetFont(13.5f);
            _cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancelButton);

            _saveButton = new PillButton("保存并应用", PillButtonStyle.Primary);
            _saveButton.Font = PanelTheme.GetFont(13.5f);
            _saveButton.Click += OnSave;
            Controls.Add(_saveButton);

            _debounce = new System.Windows.Forms.Timer();
            _debounce.Interval = 220;
            _debounce.Tick += delegate
            {
                _debounce.Stop();
                UpdatePreview();
            };

            ApplyLayout();
            string existing = CustomIcons.ReadSvg(_sourcePath);
            if (!string.IsNullOrEmpty(existing)) _svgBox.Text = existing;
            _restoreButton.Enabled = DesktopIconApplier.CanRestore(_sourcePath);
            _debounce.Stop();
            UpdatePreview();
        }

        private void ApplyLayout()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            _svgBox.SetBounds(PanelTheme.P(46), PanelTheme.P(168), PanelTheme.P(440), PanelTheme.P(324));
            _preview.SetBounds(PanelTheme.P(524), PanelTheme.P(154), PanelTheme.P(224), PanelTheme.P(216));
            _status.SetBounds(PanelTheme.P(526), PanelTheme.P(374), PanelTheme.P(222), PanelTheme.P(72));
            _pickButton.SetBounds(PanelTheme.P(524), PanelTheme.P(450), PanelTheme.P(224), PanelTheme.P(36));
            _sampleButton.SetBounds(PanelTheme.P(524), PanelTheme.P(494), PanelTheme.P(224), PanelTheme.P(34));
            _iconfontButton.SetBounds(PanelTheme.P(524), PanelTheme.P(534), PanelTheme.P(224), PanelTheme.P(36));
            _restoreButton.SetBounds(PanelTheme.P(32), PanelTheme.P(604), PanelTheme.P(150), PanelTheme.P(36));
            _saveButton.SetBounds(w - PanelTheme.P(32) - PanelTheme.P(128), PanelTheme.P(604), PanelTheme.P(128), PanelTheme.P(36));
            _cancelButton.SetBounds(_saveButton.Left - PanelTheme.P(10) - PanelTheme.P(92), PanelTheme.P(604), PanelTheme.P(92), PanelTheme.P(36));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = ClientSize.Width / s, h = ClientSize.Height / s;
            PanelTheme.DrawText(g, "更改图标", PanelTheme.GetFont(25, FontStyle.Bold), PanelTheme.TextPrimary,
                32, 22, w - 64, 36, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, _sourcePath, PanelTheme.GetFont(13), PanelTheme.TextSecondary,
                32, 64, w - 64, 24, StringAlignment.Near, StringAlignment.Center, false, true);
            PanelTheme.DrawText(g, "SVG 代码", PanelTheme.GetFont(14, FontStyle.Bold), PanelTheme.TextPrimary,
                32, 116, 200, 28, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "图标预览", PanelTheme.GetFont(14, FontStyle.Bold), PanelTheme.TextPrimary,
                524, 116, 200, 28, StringAlignment.Near, StringAlignment.Center);

            RectangleF editor = new RectangleF(32f, 154f, 470f, 352f);
            PanelTheme.FillRound(g, editor, 5f, PanelTheme.Card);
            PanelTheme.DrawRound(g, editor, 5f, PanelTheme.Border, 1f);
            using (Pen edge = new Pen(_svgBox.Focused ? PanelTheme.Accent : PanelTheme.BorderStrong, _svgBox.Focused ? 2 : 1))
                g.DrawLine(edge, editor.Left + 3, editor.Bottom, editor.Right - 3, editor.Bottom);
            PanelTheme.DrawText(g, "支持路径、圆形、渐变与常见 SVG 形状；上限约 800 KB。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 34f, 518f, w - 70f, 18f, StringAlignment.Near, StringAlignment.Center);
            using (Pen sep = new Pen(PanelTheme.Border, 1f)) g.DrawLine(sep, 32f, 590f, w - 32f, 590f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _svgBox.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == (Keys.Control | Keys.S)) { OnSave(this, EventArgs.Empty); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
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
            bool isFolder = Directory.Exists(sourcePath);
            string extension = File.Exists(sourcePath) ? Path.GetExtension(sourcePath) : "";
            bool isShortcut = string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".url", StringComparison.OrdinalIgnoreCase);
            if (!isFolder && !isShortcut)
            {
                if (File.Exists(sourcePath))
                {
                    MessageBox.Show("Windows 不支持直接给这类普通文件设置独立图标。\r\n请打开桌面转盘「自定义图标」页，选择图标并点击「绑定」，即可为该文件创建一个带所选图标的桌面快捷方式。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show("找不到要更改图标的文件或快捷方式。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }
            using (IconDialog dlg = new IconDialog(sourcePath, sourcePath))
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
            }
            base.Dispose(disposing);
        }

        private void SchedulePreview()
        {
            _debounce.Stop();
            _debounce.Start();
        }

        private void SetStatus(string text, bool error)
        {
            _status.ForeColor = error ? PanelTheme.Danger : PanelTheme.TextSecondary;
            _status.Text = text;
        }

        private void UpdatePreview()
        {
            string text = _svgBox.Text;
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                _preview.ClearImage();
                SetStatus("在左侧粘贴 SVG 代码，或点击「选择 SVG 文件…」载入图标；预览会实时更新。", false);
                return;
            }
            string error;
            Bitmap bmp = SvgRenderer.Render(text, 256, out error);
            if (bmp == null)
            {
                _preview.ClearImage();
                SetStatus("SVG 无法解析：" + (error ?? "格式不受支持"), true);
                return;
            }
            _preview.SetImage(bmp, true);
            SetStatus("预览已更新。保存后会加入自定义图标仓库，并同步应用到桌面与转盘。", false);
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
                    if (fi.Length > CustomIconLibrary.MaxSvgBytes)
                    {
                        SetStatus("SVG 文件过大（上限约 800 KB），请换一个更小的文件。", true);
                        return;
                    }
                    string text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                    string error;
                    Bitmap test = SvgRenderer.Render(text, 128, out error);
                    if (test == null)
                    {
                        SetStatus("该 SVG 文件无法解析：" + (error ?? "格式不受支持"), true);
                        return;
                    }
                    test.Dispose();
                    _svgBox.Text = text;
                    _libraryName = Path.GetFileNameWithoutExtension(dlg.FileName);
                    UpdatePreview();
                    SetStatus("已载入「" + fi.Name + "」。确认预览后点击「保存并应用」。", false);
                }
                catch (Exception ex)
                {
                    SetStatus("读取 SVG 文件失败：" + ex.Message, true);
                }
            }
        }

        private void OnSample(object sender, EventArgs e)
        {
            _libraryName = Path.GetFileNameWithoutExtension(_sourcePath);
            _svgBox.Text = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 100\">\r\n  <defs><linearGradient id=\"g\" x1=\"0\" y1=\"0\" x2=\"1\" y2=\"1\"><stop offset=\"0\" stop-color=\"#ffd166\"/><stop offset=\"1\" stop-color=\"#ef476f\"/></linearGradient></defs>\r\n  <circle cx=\"50\" cy=\"50\" r=\"44\" fill=\"url(#g)\"/>\r\n  <path d=\"M30 50 L46 66 L72 36\" fill=\"none\" stroke=\"#ffffff\" stroke-width=\"8\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>\r\n</svg>";
            UpdatePreview();
        }

        private void OnPickIconfont(object sender, EventArgs e)
        {
            using (IconfontSearchDialog picker = new IconfontSearchDialog(true))
            {
                if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedIcon == null) return;
                ApplyIconfontIcon(picker.SelectedIcon);
            }
        }

        private void ApplyIconfontIcon(IconfontIcon icon)
        {
            if (icon == null) return;
            _libraryName = string.IsNullOrEmpty(icon.Name) ? "iconfont 图标" : icon.Name;
            _svgBox.Text = icon.Svg;
            _debounce.Stop();
            UpdatePreview();
            SetStatus("已选用 Iconfont 的「" + _libraryName + "」。确认预览后点击「保存并应用」。", false);
        }

        private void OnSave(object sender, EventArgs e)
        {
            string text = _svgBox.Text;
            string error;
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                SetStatus("请先输入 SVG 代码或选择一个 SVG 文件。", true);
                _svgBox.Focus();
                return;
            }
            Bitmap test = SvgRenderer.Render(text, 128, out error);
            if (test == null)
            {
                SetStatus("SVG 无法解析：" + (error ?? "格式不受支持"), true);
                return;
            }
            test.Dispose();
            if (!DesktopIconApplier.Apply(_sourcePath, text, out error))
            {
                SetStatus(error ?? "保存失败。", true);
                MessageBox.Show(this, error ?? "保存失败。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            // Also collect the uploaded markup in the reusable icon library so it is
            // visible on the control panel's custom icon page.
            string libraryError;
            string libraryName = string.IsNullOrEmpty(_libraryName) ? Path.GetFileNameWithoutExtension(_sourcePath) : _libraryName;
            CustomIconLibrary.ImportSvg(text, libraryName, out libraryError);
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
                SetStatus("当前没有自定义图标。", false);
                return;
            }
            if (MessageBox.Show(this, "要恢复此文件夹或快捷方式的默认图标吗？\r\n桌面上显示的图标和转盘里的图标都会恢复。", "桌面转盘 · 更改图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            string error;
            if (!DesktopIconApplier.Restore(_sourcePath, out error))
            {
                SetStatus(error ?? "恢复默认图标失败。", true);
                MessageBox.Show(this, error ?? "恢复默认图标失败。", "桌面转盘 · 更改图标", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            PromptExplorerRefresh();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
