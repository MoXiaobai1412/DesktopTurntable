using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Paged, click-to-import result grid. The caller owns the dialog; this control only renders and reports.</summary>
    internal sealed class IconfontResultsBoard : Control
    {
        public event Action<IconfontIcon> IconClicked;
        private List<IconfontIcon> _items = new List<IconfontIcon>();
        private readonly Dictionary<int, Bitmap> _previews = new Dictionary<int, Bitmap>();
        private readonly HashSet<string> _imported = new HashSet<string>();
        private string _message;
        private string _detail;
        private bool _loading;
        private int _hoverIndex = -1;

        public IconfontResultsBoard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.PageBg;
            TabStop = true;
        }

        public void SetLoading(string keyword)
        {
            _items = new List<IconfontIcon>();
            ClearPreviews();
            _hoverIndex = -1;
            _loading = true;
            _message = "正在搜索「" + keyword + "」…";
            _detail = "正在连接 Iconfont，通常只需要几秒钟。";
            Invalidate();
        }

        public void SetMessage(string message, string detail)
        {
            _items = new List<IconfontIcon>();
            ClearPreviews();
            _hoverIndex = -1;
            _loading = false;
            _message = message;
            _detail = detail;
            Invalidate();
        }

        public void SetItems(List<IconfontIcon> items)
        {
            _items = items ?? new List<IconfontIcon>();
            ClearPreviews();
            _hoverIndex = -1;
            _loading = false;
            _message = null;
            _detail = null;
            Invalidate();
        }

        public void MarkImported(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _imported.Add(key);
            Invalidate();
        }

        private void ClearPreviews()
        {
            foreach (KeyValuePair<int, Bitmap> pair in _previews)
                if (pair.Value != null) { try { pair.Value.Dispose(); } catch { } }
            _previews.Clear();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) ClearPreviews();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClearPreviews();
            base.Dispose(disposing);
        }

        private int Columns { get { return Width >= PanelTheme.P(680) ? 3 : 2; } }

        public int PreferredHeightForWidth(int widthPx)
        {
            int cols = widthPx >= PanelTheme.P(680) ? 3 : 2;
            int rows = Math.Max(1, (_items.Count + cols - 1) / cols);
            return PanelTheme.P(rows * 88);
        }

        private RectangleF CardRect(int index, float s)
        {
            float w = Width / s;
            int cols = Columns;
            float gap = 10f;
            float cw = (w - gap * (cols - 1)) / cols;
            int row = index / cols;
            int col = index % cols;
            return new RectangleF(col * (cw + gap), row * 88f, cw, 78f);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s;
            if (_items.Count == 0)
            {
                RectangleF empty = new RectangleF(0.5f, 0.5f, w - 1f, 350f);
                PanelTheme.FillRound(g, empty, 8, PanelTheme.Card);
                PanelTheme.DrawRound(g, empty, 8, PanelTheme.Border, 1);
                float cx = w / 2f;
                using (Pen pen = new Pen(_loading ? PanelTheme.Accent : PanelTheme.TextSecondary, 2.5f))
                {
                    pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    g.DrawEllipse(pen, cx - 18, 92, 27, 27);
                    g.DrawLine(pen, cx + 5, 115, cx + 18, 128);
                }
                PanelTheme.DrawText(g, _message ?? "搜索 Iconfont 图标", PanelTheme.GetFont(17f, FontStyle.Bold), PanelTheme.TextPrimary,
                    24, 148, w - 48, 30, StringAlignment.Center, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, _detail ?? "输入关键词开始搜索，找到喜欢的图标后点击卡片即可导入。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                    40, 186, w - 80, 44, StringAlignment.Center, StringAlignment.Near, true);
                if (_loading)
                    PanelTheme.DrawText(g, "Iconfont 图标由阿里巴巴 iconfont 平台提供", PanelTheme.GetFont(11f), PanelTheme.TextMuted,
                        24, 286, w - 48, 20, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            RectangleF clip = new RectangleF(e.ClipRectangle.X / s, e.ClipRectangle.Y / s,
                e.ClipRectangle.Width / s, e.ClipRectangle.Height / s);
            for (int i = 0; i < _items.Count; i++)
            {
                RectangleF card = CardRect(i, s);
                if (!card.IntersectsWith(clip)) continue;
                IconfontIcon item = _items[i];
                bool hover = i == _hoverIndex;
                bool imported = _imported.Contains(item.Key);
                PanelTheme.FillRound(g, card, 6, hover ? PanelTheme.AccentSoft : PanelTheme.Card);
                PanelTheme.DrawRound(g, card, 6, hover ? PanelTheme.Accent : PanelTheme.Border, 1);
                RectangleF tile = new RectangleF(card.X + 11, card.Y + 14, 50, 50);
                Bitmap image = null;
                if (!_previews.TryGetValue(i, out image))
                {
                    string error;
                    try { image = SvgRenderer.Render(item.Svg, Math.Min(96, Math.Max(48, PanelTheme.P(40))), out error); }
                    catch { image = null; }
                    _previews[i] = image;
                }
                // Iconfont has many white monochrome designs. Give light artwork a dark tile so it stays visible.
                bool lightArtwork = image != null && IsLightArtwork(image);
                PanelTheme.FillRound(g, tile, 6, lightArtwork ? Color.FromArgb(45, 55, 72) : Color.FromArgb(235, 239, 244));
                if (image != null) g.DrawImage(image, new RectangleF(tile.X + 5, tile.Y + 5, 40, 40));
                else PanelTheme.DrawText(g, "SVG", PanelTheme.GetFont(10.5f, FontStyle.Bold), PanelTheme.TextSecondary,
                    tile.X, tile.Y, tile.Width, tile.Height, StringAlignment.Center, StringAlignment.Center);
                float tx = tile.Right + 10;
                float tw = card.Right - tx - 10;
                PanelTheme.DrawText(g, item.Name, PanelTheme.GetFont(13.5f), PanelTheme.TextPrimary,
                    tx, card.Y + 13, tw, 22, StringAlignment.Near, StringAlignment.Center, false, true);
                string dims = "";
                if (!string.IsNullOrEmpty(item.Width) && !string.IsNullOrEmpty(item.Height)) dims = item.Width + " × " + item.Height + "  ·  ";
                string hint = imported ? "✓ 已导入图标仓库" : (hover ? "点击导入图标" : dims + "点击导入");
                Color hintColor = imported ? PanelTheme.Success : (hover ? PanelTheme.Accent : PanelTheme.TextSecondary);
                PanelTheme.DrawText(g, hint, PanelTheme.GetFont(11.5f, imported ? FontStyle.Bold : FontStyle.Regular), hintColor,
                    tx, card.Y + 38, tw, 21, StringAlignment.Near, StringAlignment.Center, false, true);
            }
        }

        private static bool IsLightArtwork(Bitmap image)
        {
            if (image == null) return false;
            double weighted = 0;
            double alpha = 0;
            int step = Math.Max(1, image.Width / 24);
            for (int y = 0; y < image.Height; y += step)
            {
                for (int x = 0; x < image.Width; x += step)
                {
                    Color pixel = image.GetPixel(x, y);
                    if (pixel.A < 24) continue;
                    double luminance = 0.2126 * pixel.R + 0.7152 * pixel.G + 0.0722 * pixel.B;
                    weighted += luminance * pixel.A;
                    alpha += pixel.A;
                }
            }
            return alpha > 0 && weighted / alpha >= 185;
        }

        private int HitIndex(int x, int y)
        {
            float s = PanelTheme.UiScale;
            PointF p = new PointF(x / s, y / s);
            for (int i = 0; i < _items.Count; i++)
                if (CardRect(i, s).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitIndex(e.X, e.Y);
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1) { _hoverIndex = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitIndex(e.X, e.Y);
            if (idx >= 0 && IconClicked != null) IconClicked(_items[idx]);
        }
    }

    /// <summary>In-app Iconfont search dialog. Network work runs on a worker; results become click-to-import cards.</summary>
    internal sealed class IconfontSearchDialog : Form
    {
        private readonly TextBox _queryBox;
        private readonly PillButton _searchButton;
        private readonly PillButton _openSiteButton;
        private readonly IconfontResultsBoard _list;
        private readonly PillButton _previous;
        private readonly PillButton _next;
        private readonly Label _pageLabel;
        private readonly Label _status;
        private readonly PillButton _closeButton;
        private readonly HashSet<string> _importedKeys = new HashSet<string>();
        private int _generation;
        private string _lastKeyword = "";
        private int _lastPage = 1;
        private int _lastTotal;
        private int _lastPages = 1;
        public int ImportedCount { get; private set; }

        public IconfontSearchDialog()
        {
            Text = "Iconfont 在线搜索";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PanelTheme.PageBg;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = PanelTheme.P(820, 650);
            DoubleBuffered = true;
            KeyPreview = true;

            _queryBox = new TextBox();
            _queryBox.AutoSize = false;
            _queryBox.BorderStyle = BorderStyle.FixedSingle;
            _queryBox.Font = PanelTheme.GetFont(14f);
            _queryBox.BackColor = Color.White;
            _queryBox.ForeColor = PanelTheme.TextPrimary;
            _queryBox.MaxLength = 60;
            _queryBox.AccessibleName = "Iconfont 搜索关键词";
            _queryBox.KeyDown += delegate(object sender, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter) { ke.Handled = true; ke.SuppressKeyPress = true; BeginSearch(1); }
                else if (ke.KeyCode == Keys.Escape) { ke.Handled = true; ke.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            Controls.Add(_queryBox);

            _searchButton = new PillButton("搜索", PillButtonStyle.Primary);
            _searchButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _searchButton.Click += delegate { BeginSearch(1); };
            Controls.Add(_searchButton);

            _openSiteButton = new PillButton("打开 iconfont.cn ↗", PillButtonStyle.Secondary);
            _openSiteButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _openSiteButton.Click += OnOpenSite;
            Controls.Add(_openSiteButton);

            _status = new Label();
            _status.AutoSize = false;
            _status.BackColor = Color.Transparent;
            _status.ForeColor = PanelTheme.TextSecondary;
            _status.Font = PanelTheme.GetFont(11.5f);
            _status.Text = "输入关键词后按 Enter 或点击「搜索」。";
            Controls.Add(_status);

            _list = new IconfontResultsBoard();
            _list.IconClicked += OnIconClicked;
            _list.SetMessage("搜索 Iconfont 图标", "输入关键词开始搜索，例如：文件夹、设置、GitHub。\r\n找到喜欢的图标后，点击卡片即可导入。");
            Controls.Add(_list);

            _previous = new PillButton("上一页", PillButtonStyle.Secondary);
            _previous.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _previous.Click += delegate { if (_lastPage > 1) BeginSearch(_lastPage - 1); };
            _previous.Visible = false;
            Controls.Add(_previous);

            _next = new PillButton("下一页", PillButtonStyle.Secondary);
            _next.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _next.Click += delegate { if (_lastPage < _lastPages) BeginSearch(_lastPage + 1); };
            _next.Visible = false;
            Controls.Add(_next);

            _pageLabel = new Label();
            _pageLabel.AutoSize = false;
            _pageLabel.BackColor = Color.Transparent;
            _pageLabel.ForeColor = PanelTheme.TextSecondary;
            _pageLabel.Font = PanelTheme.GetFont(12f);
            _pageLabel.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_pageLabel);

            _closeButton = new PillButton("完成", PillButtonStyle.Secondary);
            _closeButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _closeButton.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(_closeButton);

            ApplyLayout();
        }

        private void ApplyLayout()
        {
            int w = ClientSize.Width;
            _searchButton.SetBounds(w - PanelTheme.P(32) - PanelTheme.P(92), PanelTheme.P(96), PanelTheme.P(92), PanelTheme.P(34));
            _openSiteButton.SetBounds(_searchButton.Left - PanelTheme.P(10) - PanelTheme.P(162), PanelTheme.P(96), PanelTheme.P(162), PanelTheme.P(34));
            _queryBox.SetBounds(PanelTheme.P(32), PanelTheme.P(96), _openSiteButton.Left - PanelTheme.P(12) - PanelTheme.P(32), PanelTheme.P(34));
            _status.SetBounds(PanelTheme.P(34), PanelTheme.P(137), w - PanelTheme.P(68), PanelTheme.P(22));
            _list.SetBounds(PanelTheme.P(32), PanelTheme.P(166), w - PanelTheme.P(64), PanelTheme.P(352));
            _previous.SetBounds(PanelTheme.P(32), PanelTheme.P(527), PanelTheme.P(92), PanelTheme.P(34));
            _next.SetBounds(PanelTheme.P(132), PanelTheme.P(527), PanelTheme.P(92), PanelTheme.P(34));
            _pageLabel.SetBounds(PanelTheme.P(242), PanelTheme.P(527), PanelTheme.P(280), PanelTheme.P(34));
            _closeButton.SetBounds(w - PanelTheme.P(32) - PanelTheme.P(96), PanelTheme.P(588), PanelTheme.P(96), PanelTheme.P(36));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = ClientSize.Width / PanelTheme.UiScale;
            PanelTheme.DrawText(g, "Iconfont 在线搜索", PanelTheme.GetFont(21f, FontStyle.Bold), PanelTheme.TextPrimary, 32f, 18f, w - 64f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "在软件里搜索 Iconfont 图标库，点击结果卡片即可导入为自定义图标。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary, 32f, 54f, w - 64f, 22f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "搜索由 iconfont.cn 提供；导入后的图标和其他自定义 SVG 一样保存在本机。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 32f, 77f, w - 64f, 18f, StringAlignment.Near, StringAlignment.Center);
            using (Pen sep = new Pen(PanelTheme.Border, 1f)) g.DrawLine(sep, 32f, 576f, w - 32f, 576f);
            PanelTheme.DrawText(g, "导入的图标会立即出现在「自定义图标」页，也可以绑定到桌面文件或转盘常用项。", PanelTheme.GetFont(11f), PanelTheme.TextSecondary, 32f, 590f, w - 170f, 32f, StringAlignment.Near, StringAlignment.Center, false, true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _queryBox.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _generation++;
            base.Dispose(disposing);
        }

        private void OnOpenSite(object sender, EventArgs e)
        {
            try { Process.Start(new ProcessStartInfo { FileName = IconRepository.IconfontUrl, UseShellExecute = true }); }
            catch (Exception ex)
            {
                _status.ForeColor = PanelTheme.Danger;
                _status.Text = "无法打开浏览器，请手动访问 " + IconRepository.IconfontUrl + "（" + ex.Message + "）";
            }
        }

        private void BeginSearch(int page)
        {
            string keyword = _queryBox.Text == null ? "" : _queryBox.Text.Trim();
            if (keyword.Length == 0)
            {
                _generation++;
                _lastPages = 1;
                _previous.Visible = _next.Visible = false;
                _pageLabel.Text = "";
                _status.ForeColor = PanelTheme.Danger;
                _status.Text = "请输入要搜索的图标关键词。";
                _list.SetMessage("先输入一个关键词", "例如：文件夹、设置、GitHub。\r\n也可以复制 iconfont.cn 上的 SVG 代码，回到图标页点「粘贴 SVG 代码」。");
                _queryBox.Focus();
                return;
            }
            int generation = ++_generation;
            _searchButton.Enabled = false;
            _previous.Enabled = false;
            _next.Enabled = false;
            _status.ForeColor = PanelTheme.TextSecondary;
            _status.Text = "正在搜索「" + keyword + "」，请稍候…";
            _list.SetLoading(keyword);
            ThreadPool.QueueUserWorkItem(delegate
            {
                IconfontSearchResult result = IconfontSearch.Search(keyword, page);
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || generation != _generation) return;
                        ApplyResult(keyword, result);
                    }));
                }
                catch { }
            });
        }

        private void ApplyResult(string keyword, IconfontSearchResult result)
        {
            _searchButton.Enabled = true;
            if (result == null) result = new IconfontSearchResult { Error = "Iconfont 没有返回搜索结果。" };
            if (!result.Success)
            {
                _lastPages = 1;
                _previous.Visible = _next.Visible = false;
                _pageLabel.Text = "";
                _status.ForeColor = PanelTheme.Danger;
                _status.Text = result.Error ?? "搜索 Iconfont 失败，请稍后重试。";
                _list.SetMessage("搜索没有完成", "请检查网络后重试。\r\n也可以点击右上角「打开 iconfont.cn」在浏览器搜索，再复制 SVG 代码回来自动粘贴。");
                return;
            }
            _lastKeyword = keyword;
            _lastPage = Math.Max(1, result.Page);
            _lastTotal = Math.Max(0, result.Total);
            _lastPages = Math.Min(IconfontSearch.MaxPages, Math.Max(1, (_lastTotal + IconfontSearch.DefaultPageSize - 1) / IconfontSearch.DefaultPageSize));
            _status.ForeColor = PanelTheme.TextSecondary;
            if (result.Icons.Count == 0)
            {
                _previous.Visible = _next.Visible = false;
                _pageLabel.Text = "";
                _status.Text = "没有找到「" + keyword + "」的图标，换一个关键词试试。";
                _list.SetMessage("没有找到匹配的图标", "换个更短或更常见的说法，例如「文件夹」「设置」「搜索」。\r\n也可以在浏览器打开 iconfont.cn，复制喜欢的 SVG 代码后回到图标页粘贴。");
                return;
            }
            _list.SetItems(result.Icons);
            _previous.Visible = _next.Visible = true;
            _previous.Enabled = _lastPage > 1;
            _next.Enabled = _lastPage < _lastPages;
            _pageLabel.Text = "第 " + _lastPage + " / " + _lastPages + " 页";
            _status.Text = "找到约 " + _lastTotal.ToString("N0") + " 个图标 · 点击任意卡片即可导入到自定义图标仓库。";
        }

        private void OnIconClicked(IconfontIcon icon)
        {
            if (icon == null) return;
            string error;
            string id = CustomIconLibrary.ImportSvg(icon.Svg, icon.Name, out error);
            if (string.IsNullOrEmpty(id))
            {
                _status.ForeColor = PanelTheme.Danger;
                _status.Text = "「" + icon.Name + "」导入失败：" + (error ?? "SVG 无法保存。");
                return;
            }
            if (_importedKeys.Add(icon.Key))
            {
                ImportedCount++;
                _list.MarkImported(icon.Key);
                _status.ForeColor = PanelTheme.Success;
                _status.Text = "已导入「" + icon.Name + "」到自定义图标仓库" + (ImportedCount > 1 ? "（本次共 " + ImportedCount + " 个）" : "") + "。";
            }
            else
            {
                _status.ForeColor = PanelTheme.TextSecondary;
                _status.Text = "「" + icon.Name + "」已在图标仓库中，无需重复导入。";
            }
        }
    }
}
