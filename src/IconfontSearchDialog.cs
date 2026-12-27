using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// Paged, click-to-import result grid. The caller owns the dialog; this control only renders
    /// and reports. The layout mirrors a Windows 11 settings gallery: a calm four-column grid
    /// with generous spacing, rounded cards and a small amount of accent colour.
    /// </summary>
    internal sealed class IconfontResultsBoard : Control
    {
        public event Action<IconfontIcon> IconClicked;
        private List<IconfontIcon> _items = new List<IconfontIcon>();
        private readonly Dictionary<int, Bitmap> _previews = new Dictionary<int, Bitmap>();
        private readonly HashSet<string> _imported = new HashSet<string>();
        private string _message;
        private string _detail;
        private string _actionHint = "点击导入";
        private bool _loading;
        private int _hoverIndex = -1;
        private const float CardGap = 12f;
        private const float CardHeight = 102f;
        private const float RowPitch = 114f;

        public IconfontResultsBoard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = PanelTheme.PageBg;
            TabStop = true;
        }

        /// <summary>Verb shown on a hovered card ("点击导入" in the import page, "点击选用" in an editor).</summary>
        public string ActionHint
        {
            get { return _actionHint; }
            set { _actionHint = string.IsNullOrEmpty(value) ? "点击导入" : value; Invalidate(); }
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

        private int Columns { get { return Width >= PanelTheme.P(640) ? 4 : 3; } }

        public int PreferredHeightForWidth(int widthPx)
        {
            int cols = widthPx >= PanelTheme.P(640) ? 4 : 3;
            int rows = Math.Max(1, (_items.Count + cols - 1) / cols);
            return PanelTheme.P(rows * RowPitch - (RowPitch - CardHeight));
        }

        private RectangleF CardRect(int index)
        {
            float s = PanelTheme.UiScale;
            float w = Width / s;
            int cols = Columns;
            float cw = (w - CardGap * (cols - 1)) / cols;
            int row = index / cols;
            int col = index % cols;
            return new RectangleF(col * (cw + CardGap), row * RowPitch, cw, CardHeight);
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
            float h = Height / s;

            if (_items.Count == 0)
            {
                // A single large surface keeps the empty/loading state quiet and intentional.
                RectangleF empty = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                PanelTheme.FillRound(g, empty, 12f, PanelTheme.Card);
                PanelTheme.DrawRound(g, empty, 12f, PanelTheme.Border, 1f);

                float cx = w / 2f;
                Color accent = _loading ? PanelTheme.Accent : PanelTheme.TextSecondary;
                using (SolidBrush halo = new SolidBrush(PanelTheme.AccentSoft))
                    g.FillEllipse(halo, cx - 50f, 60f, 100f, 100f);
                using (Pen pen = new Pen(accent, 3f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawEllipse(pen, cx - 22f, 87f, 34f, 34f);
                    g.DrawLine(pen, cx + 7f, 115f, cx + 27f, 136f);
                }
                if (_loading)
                {
                    // The original search worker still owns the real state; these dots simply
                    // make the short network wait visibly alive without a second timer.
                    for (int i = 0; i < 3; i++)
                    {
                        using (SolidBrush dot = new SolidBrush(PanelTheme.Alpha(PanelTheme.Accent, 220 - i * 60)))
                            g.FillEllipse(dot, cx - 20f + i * 15f, 132f, 7f + i * 2f, 7f + i * 2f);
                    }
                }

                PanelTheme.DrawText(g, _message ?? "搜索 Iconfont 图标", PanelTheme.GetFont(17f, FontStyle.Bold), PanelTheme.TextPrimary,
                    24f, 174f, w - 48f, 30f, StringAlignment.Center, StringAlignment.Center, false, true);
                PanelTheme.DrawText(g, _detail ?? "输入关键词开始搜索，找到喜欢的图标后点击卡片即可导入。", PanelTheme.GetFont(12.5f), PanelTheme.TextSecondary,
                    48f, 212f, w - 96f, 50f, StringAlignment.Center, StringAlignment.Near, true);
                if (_loading)
                    PanelTheme.DrawText(g, "Iconfont 图标由阿里巴巴 iconfont 平台提供", PanelTheme.GetFont(11f), PanelTheme.TextMuted,
                        24f, 284f, w - 48f, 20f, StringAlignment.Center, StringAlignment.Center);
                return;
            }

            RectangleF clip = new RectangleF(e.ClipRectangle.X / s, e.ClipRectangle.Y / s,
                e.ClipRectangle.Width / s, e.ClipRectangle.Height / s);
            for (int i = 0; i < _items.Count; i++)
            {
                RectangleF card = CardRect(i);
                if (!card.IntersectsWith(clip)) continue;
                IconfontIcon item = _items[i];
                bool hover = i == _hoverIndex;
                bool imported = _imported.Contains(item.Key);

                Color fill = imported ? Color.FromArgb(244, 253, 249) : PanelTheme.Card;
                Color border = imported ? Color.FromArgb(163, 230, 204) : PanelTheme.Border;
                if (hover)
                {
                    fill = imported ? Color.FromArgb(235, 252, 245) : Color.FromArgb(244, 249, 255);
                    border = imported ? PanelTheme.Success : PanelTheme.Accent;
                }
                PanelTheme.FillRound(g, card, 12f, fill);
                PanelTheme.DrawRound(g, card, 12f, border, hover ? 1.6f : 1f);

                RectangleF tile = new RectangleF(card.X + 14f, card.Y + 20f, 52f, 52f);
                Bitmap image = null;
                if (!_previews.TryGetValue(i, out image))
                {
                    string error;
                    try { image = SvgRenderer.Render(item.Svg, Math.Max(72, PanelTheme.P(40)), out error); }
                    catch { image = null; }
                    _previews[i] = image;
                }
                // Iconfont has many white monochrome designs. Give light artwork a dark tile so it stays visible.
                bool lightArtwork = image != null && IsLightArtwork(image);
                PanelTheme.FillRound(g, tile, 11f, lightArtwork ? Color.FromArgb(45, 55, 72) : Color.FromArgb(238, 243, 248));
                if (image != null) g.DrawImage(image, new RectangleF(tile.X + 8f, tile.Y + 8f, 36f, 36f));
                else PanelTheme.DrawText(g, "SVG", PanelTheme.GetFont(10.5f, FontStyle.Bold), PanelTheme.TextSecondary,
                    tile.X, tile.Y, tile.Width, tile.Height, StringAlignment.Center, StringAlignment.Center);

                float tx = tile.Right + 12f;
                float tw = card.Right - tx - 10f;
                PanelTheme.DrawText(g, item.Name, PanelTheme.GetFont(13.5f, FontStyle.Bold), PanelTheme.TextPrimary,
                    tx, card.Y + 21f, tw, 22f, StringAlignment.Near, StringAlignment.Center, false, true);
                if (imported)
                {
                    using (SolidBrush dot = new SolidBrush(PanelTheme.Success))
                        g.FillEllipse(dot, tx + 1f, card.Y + 56f, 7f, 7f);
                    PanelTheme.DrawText(g, "已导入", PanelTheme.GetFont(11.5f, FontStyle.Bold), PanelTheme.Success,
                        tx + 13f, card.Y + 47f, tw - 13f, 24f, StringAlignment.Near, StringAlignment.Center, false, true);
                }
                else
                {
                    string dims = "";
                    if (!string.IsNullOrEmpty(item.Width) && !string.IsNullOrEmpty(item.Height)) dims = item.Width + " × " + item.Height;
                    string hint = hover || dims.Length == 0 ? _actionHint : dims;
                    PanelTheme.DrawText(g, hint, PanelTheme.GetFont(11.5f, hover ? FontStyle.Bold : FontStyle.Regular),
                        hover ? PanelTheme.Accent : PanelTheme.TextSecondary,
                        tx, card.Y + 47f, tw, 24f, StringAlignment.Near, StringAlignment.Center, false, true);
                }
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
                if (CardRect(i).Contains(p)) return i;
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

    /// <summary>Rounded, borderless search field with a drawn magnifier and placeholder text.</summary>
    internal sealed class IconfontSearchField : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, string lParam);

        private const int EmSetCueBanner = 0x1501;
        private readonly TextBox _input;
        private readonly string _placeholder;
        private bool _hover;

        public TextBox Input { get { return _input; } }

        public IconfontSearchField(string placeholder)
        {
            _placeholder = placeholder ?? "";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            TabStop = false;

            _input = new TextBox();
            _input.AutoSize = true;
            _input.BorderStyle = BorderStyle.None;
            // This native child is painted by Windows rather than by PanelTheme's scaled Graphics,
            // so its font has to include UiScale explicitly or it looks undersized at high DPI.
            _input.Font = PanelTheme.GetFont(15.5f * PanelTheme.UiScale);
            _input.BackColor = PanelTheme.Card;
            _input.ForeColor = PanelTheme.TextPrimary;
            _input.AccessibleName = "Iconfont 搜索关键词";
            // Draw the placeholder inside the native edit control so it shares the input's
            // high-DPI font, baseline and padding instead of sitting underneath the child window.
            _input.HandleCreated += delegate
            {
                SendMessage(_input.Handle, EmSetCueBanner, new IntPtr(1), _placeholder);
            };
            _input.GotFocus += delegate { Invalidate(); };
            _input.LostFocus += delegate { Invalidate(); };
            _input.TextChanged += delegate { Invalidate(); };
            Controls.Add(_input);
            Cursor = Cursors.IBeam;
        }

        public void FocusInput() { _input.Focus(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = _input.PreferredHeight;
            _input.SetBounds(PanelTheme.P(42), Math.Max(0, (Height - h) / 2), Math.Max(10, Width - PanelTheme.P(42) - PanelTheme.P(14)), h);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) FocusInput(); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF box = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            bool focused = _input.Focused;
            PanelTheme.FillRound(g, box, 12f, PanelTheme.Card);
            PanelTheme.DrawRound(g, box, 12f, focused ? PanelTheme.Accent : (_hover ? PanelTheme.BorderStrong : PanelTheme.Border), focused ? 1.6f : 1f);

            Color icon = focused ? PanelTheme.Accent : PanelTheme.TextSecondary;
            using (Pen pen = new Pen(icon, 1.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float cy = h / 2f;
                g.DrawEllipse(pen, 15f, cy - 7.5f, 12f, 12f);
                g.DrawLine(pen, 24.5f, cy + 2.3f, 29.5f, cy + 7.3f);
            }
        }
    }

    /// <summary>
    /// In-app Iconfont search, styled as a settings sub-page of the control panel. Network work
    /// runs on a worker; the default mode imports clicked cards, while pick mode returns the
    /// chosen SVG to an editor so the caller can commit it together with its own Save button.
    /// </summary>
    internal sealed class IconfontSearchDialog : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private readonly PanelSidebar _sidebar;
        private readonly WindowIconButton _windowClose;
        private readonly IconfontSearchField _searchField;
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
        private readonly bool _pickMode;
        private int _generation;
        private string _lastKeyword = "";
        private int _lastPage = 1;
        private int _lastTotal;
        private int _lastPages = 1;
        private bool _dragging;
        private Point _dragStart;
        private Point _dragOrigin;
        public int ImportedCount { get; private set; }
        public IconfontIcon SelectedIcon { get; private set; }

        public IconfontSearchDialog() : this(false) { }

        public IconfontSearchDialog(bool pickForEditing)
        {
            _pickMode = pickForEditing;
            Text = _pickMode ? "从 Iconfont 选择图标" : "Iconfont 在线搜索";
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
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
                float fit = Math.Min((work.Width - 24f) / 1040f, (work.Height - 36f) / 700f);
                PanelTheme.UiScale = Math.Min(dpiScale, Math.Max(0.7f, fit));
            }
            catch { dpiScale = Math.Max(1f, PanelTheme.UiScale); }
            ClientSize = PanelTheme.P(1040, 700);

            _sidebar = new PanelSidebar();
            _sidebar.ShowFooter = false;
            _sidebar.BrandSubtitle = "图标中心 · ICONFONT";
            _sidebar.AddItem("iconfont", "Iconfont 在线搜索", GlyphKind.Search);
            _sidebar.SelectItem("iconfont");
            Controls.Add(_sidebar);

            _windowClose = new WindowIconButton(true);
            _windowClose.TabStop = false;
            _windowClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_windowClose);

            _searchField = new IconfontSearchField("搜索图标名称，例如：设置、文件夹、GitHub");
            _queryBox = _searchField.Input;
            _queryBox.MaxLength = 60;
            _queryBox.AccessibleName = "Iconfont 搜索关键词";
            _queryBox.KeyDown += delegate(object sender, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter) { ke.Handled = true; ke.SuppressKeyPress = true; BeginSearch(1); }
                else if (ke.KeyCode == Keys.Escape) { ke.Handled = true; ke.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            Controls.Add(_searchField);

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
            _status.AutoEllipsis = true;
            _status.BackColor = Color.Transparent;
            _status.ForeColor = PanelTheme.TextSecondary;
            _status.Font = PanelTheme.GetFont(11.5f);
            _status.Text = _pickMode ? "输入关键词后按 Enter；点击结果卡片即可直接选用。" : "输入关键词后按 Enter 或点击「搜索」，图标来自 iconfont.cn。";
            Controls.Add(_status);

            _list = new IconfontResultsBoard();
            _list.ActionHint = _pickMode ? "点击选用" : "点击导入";
            _list.AccessibleName = _pickMode ? "Iconfont 图标搜索结果，点击即可选用" : "Iconfont 图标搜索结果，点击即可导入";
            _list.IconClicked += OnIconClicked;
            _list.SetMessage("搜索 Iconfont 图标", _pickMode
                ? "输入关键词开始搜索，例如：文件夹、设置、GitHub。\r\n点击喜欢的图标即可选用，保存后应用到当前对象。"
                : "输入关键词开始搜索，例如：文件夹、设置、GitHub。\r\n找到喜欢的图标后，点击卡片即可导入。");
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

            _closeButton = new PillButton(_pickMode ? "取消" : "完成", PillButtonStyle.Secondary);
            _closeButton.Font = PanelTheme.GetFont(12.5f, FontStyle.Bold);
            _closeButton.Click += delegate
            {
                DialogResult = _pickMode ? DialogResult.Cancel : DialogResult.OK;
                Close();
            };
            Controls.Add(_closeButton);

            ApplyLayout();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW: soft edge for the borderless settings-style surface.
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int preference = 2; DwmSetWindowAttribute(Handle, 33, ref preference, 4); }
            catch { }
        }

        private void ApplyLayout()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int sideW = PanelTheme.P(228);
            _sidebar.SetBounds(0, 0, sideW, h);
            _windowClose.SetBounds(w - PanelTheme.P(46), PanelTheme.P(14), PanelTheme.P(32), PanelTheme.P(32));

            int left = sideW + PanelTheme.P(28);
            int avail = w - left - PanelTheme.P(28);
            int fieldW = avail - PanelTheme.P(96) - PanelTheme.P(172) - PanelTheme.P(20);
            _searchField.SetBounds(left, PanelTheme.P(112), fieldW, PanelTheme.P(44));
            _searchButton.SetBounds(left + fieldW + PanelTheme.P(10), PanelTheme.P(112), PanelTheme.P(96), PanelTheme.P(44));
            _openSiteButton.SetBounds(_searchButton.Right + PanelTheme.P(10), PanelTheme.P(112), PanelTheme.P(172), PanelTheme.P(44));
            _status.SetBounds(left + PanelTheme.P(4), PanelTheme.P(166), avail - PanelTheme.P(8), PanelTheme.P(24));
            _list.SetBounds(left, PanelTheme.P(200), avail, PanelTheme.P(336));

            _previous.SetBounds(left, PanelTheme.P(548), PanelTheme.P(88), PanelTheme.P(36));
            _next.SetBounds(left + PanelTheme.P(96), PanelTheme.P(548), PanelTheme.P(88), PanelTheme.P(36));
            _pageLabel.SetBounds(left + PanelTheme.P(196), PanelTheme.P(548), PanelTheme.P(300), PanelTheme.P(36));
            _closeButton.SetBounds(w - PanelTheme.P(28) - PanelTheme.P(104), PanelTheme.P(624), PanelTheme.P(104), PanelTheme.P(40));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float w = ClientSize.Width / PanelTheme.UiScale;
            float left = 256f;
            float right = w - 28f;
            float contentW = right - left;

            string title = _pickMode ? "从 Iconfont 选择图标" : "Iconfont 在线搜索";
            string subtitle = _pickMode
                ? "搜索 Iconfont 图标库并点选心仪的图标，保存后应用到当前对象，同时收入自定义图标仓库。"
                : "在 Iconfont 图标库中查找心仪的图标，点击即可导入为桌面转盘的自定义图标。";
            PanelTheme.DrawText(g, title, PanelTheme.GetFont(26f, FontStyle.Bold), PanelTheme.TextPrimary, left, 24f, 430f, 40f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, subtitle, PanelTheme.GetFont(13f), PanelTheme.TextSecondary, left, 68f, contentW - 176f, 24f, StringAlignment.Near, StringAlignment.Center, false, true);

            RectangleF badge = new RectangleF(right - 166f, 35f, 166f, 30f);
            PanelTheme.FillRound(g, badge, 15f, PanelTheme.AccentSoft);
            using (SolidBrush dot = new SolidBrush(PanelTheme.Accent))
                g.FillEllipse(dot, badge.X + 14f, badge.Y + 11f, 8f, 8f);
            PanelTheme.DrawText(g, "Iconfont 在线图标库", PanelTheme.GetFont(11.5f, FontStyle.Bold), PanelTheme.AccentDark,
                badge.X + 28f, badge.Y, badge.Width - 36f, badge.Height, StringAlignment.Near, StringAlignment.Center);

            using (Pen sep = new Pen(PanelTheme.Border, 1f)) g.DrawLine(sep, left, 604f, right, 604f);
            string footer = _pickMode
                ? "点击卡片即可选用 · 保存后同步到当前图标，并加入自定义图标仓库。"
                : "点击卡片即可导入 · 图标保存在本机，可到「自定义图标」页绑定或继续编辑。";
            PanelTheme.DrawText(g, footer, PanelTheme.GetFont(11.5f), PanelTheme.TextSecondary,
                left, 624f, contentW - 128f, 40f, StringAlignment.Near, StringAlignment.Center, false, true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.X >= PanelTheme.P(228) && e.Y <= PanelTheme.P(100))
            {
                _dragging = true;
                _dragStart = Cursor.Position;
                _dragOrigin = Location;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
                Location = new Point(_dragOrigin.X + Cursor.Position.X - _dragStart.X, _dragOrigin.Y + Cursor.Position.Y - _dragStart.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; Capture = false; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _searchField.FocusInput();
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
                _list.SetMessage("先输入一个关键词", _pickMode
                    ? "例如：文件夹、设置、GitHub。\r\n输入关键词并搜索后，点击喜欢的卡片即可选用。"
                    : "例如：文件夹、设置、GitHub。\r\n也可以复制 iconfont.cn 上的 SVG 代码，回到图标页点「粘贴 SVG 代码」。");
                _searchField.FocusInput();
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
                _list.SetMessage("搜索没有完成", "请检查网络后重试。\r\n也可以点击上方「打开 iconfont.cn」在浏览器搜索，再复制 SVG 代码回来粘贴。");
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
            _status.Text = "找到约 " + _lastTotal.ToString("N0") + " 个图标 · " + (_pickMode ? "点击任意卡片即可选用。" : "点击任意卡片即可导入到自定义图标仓库。");
        }

        private void OnIconClicked(IconfontIcon icon)
        {
            if (icon == null) return;
            if (_pickMode)
            {
                SelectedIcon = icon;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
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
