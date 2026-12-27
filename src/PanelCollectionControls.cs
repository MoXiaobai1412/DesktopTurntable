using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Compact Win11-style search field used by the control-panel collection pages.</summary>
    internal sealed class PanelSearchBox : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, string lParam);

        private const int EmSetCueBanner = 0x1501;
        private readonly TextBox _input;
        private readonly string _placeholder;
        private bool _hover;

        public event EventHandler QueryChanged;
        public TextBox Input { get { return _input; } }
        public string Query { get { return _input.Text == null ? "" : _input.Text.Trim(); } }

        public PanelSearchBox(string placeholder, string accessibleName)
        {
            _placeholder = placeholder ?? "";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            TabStop = false;
            Cursor = Cursors.IBeam;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = accessibleName ?? _placeholder;

            _input = new TextBox();
            _input.AutoSize = true;
            _input.BorderStyle = BorderStyle.None;
            _input.MaxLength = 80;
            _input.Font = PanelTheme.GetFont(13.5f * PanelTheme.UiScale);
            _input.BackColor = PanelTheme.Card;
            _input.ForeColor = PanelTheme.TextPrimary;
            _input.AccessibleName = accessibleName ?? _placeholder;
            _input.HandleCreated += delegate
            {
                try { SendMessage(_input.Handle, EmSetCueBanner, new IntPtr(1), _placeholder); }
                catch { }
            };
            _input.GotFocus += delegate { Invalidate(); };
            _input.LostFocus += delegate { Invalidate(); };
            _input.TextChanged += delegate
            {
                Invalidate();
                if (QueryChanged != null) QueryChanged(this, EventArgs.Empty);
            };
            Controls.Add(_input);
        }

        public void FocusInput() { _input.Focus(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = _input.PreferredHeight;
            _input.SetBounds(PanelTheme.P(39), Math.Max(0, (Height - h) / 2),
                Math.Max(PanelTheme.P(10), Width - PanelTheme.P(39) - PanelTheme.P(11)), h);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) FocusInput();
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
            float w = Width / s, h = Height / s;
            RectangleF box = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            bool focused = _input.Focused;
            PanelTheme.FillRound(g, box, 9f, PanelTheme.Card);
            PanelTheme.DrawRound(g, box, 9f, focused ? PanelTheme.Accent : (_hover ? PanelTheme.BorderStrong : PanelTheme.Border),
                focused ? 1.6f : 1f);
            Color icon = focused ? PanelTheme.Accent : PanelTheme.TextSecondary;
            using (Pen pen = new Pen(icon, 1.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float cy = h / 2f;
                g.DrawEllipse(pen, 14f, cy - 6.5f, 11f, 11f);
                g.DrawLine(pen, 23f, cy + 2.2f, 27.5f, cy + 6.7f);
            }
        }
    }

    /// <summary>Reusable pager. Page sizes are opt-in so collection pages can choose their own density.</summary>
    internal sealed class PanelPager : Control
    {
        private readonly bool _showPageSizes;
        private readonly int[] _sizes;
        private readonly PillButton _previous;
        private readonly PillButton _next;
        private readonly List<PillButton> _sizeButtons = new List<PillButton>();
        private int _pageIndex;
        private int _pageCount = 1;
        private int _pageSize;
        private int _itemCount;

        public event Action<int> PageRequested;
        public event Action<int> PageSizeRequested;

        public int PageIndex { get { return _pageIndex; } }
        public int PageCount { get { return _pageCount; } }
        public int PageSize { get { return _pageSize; } }
        public int ItemCount { get { return _itemCount; } }

        public PanelPager() : this(false, null) { }

        public PanelPager(bool showPageSizes, int[] sizes)
        {
            _showPageSizes = showPageSizes && sizes != null && sizes.Length > 0;
            _sizes = _showPageSizes ? sizes : new int[0];
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            TabStop = false;
            _previous = new PillButton("上一页", PillButtonStyle.Secondary);
            _next = new PillButton("下一页", PillButtonStyle.Secondary);
            _previous.AccessibleName = "上一页";
            _next.AccessibleName = "下一页";
            _previous.Click += delegate { int target = _pageIndex - 1; if (target >= 0 && PageRequested != null) PageRequested(target); };
            _next.Click += delegate { int target = _pageIndex + 1; if (target < _pageCount && PageRequested != null) PageRequested(target); };
            Controls.Add(_previous);
            Controls.Add(_next);
            if (_showPageSizes)
            {
                for (int i = 0; i < _sizes.Length; i++)
                {
                    int size = _sizes[i];
                    PillButton button = new PillButton(size.ToString(), PillButtonStyle.Secondary);
                    button.Font = PanelTheme.GetFont(12.2f, FontStyle.Bold);
                    button.AccessibleName = "每页 " + size + " 项";
                    button.Click += delegate
                    {
                        if (_pageSize == size) return;
                        if (PageSizeRequested != null) PageSizeRequested(size);
                    };
                    _sizeButtons.Add(button);
                    Controls.Add(button);
                }
            }
        }

        public void UpdateState(int pageIndex, int pageCount, int pageSize, int itemCount)
        {
            _pageCount = Math.Max(1, pageCount);
            _pageIndex = Math.Max(0, Math.Min(_pageCount - 1, pageIndex));
            _pageSize = pageSize;
            _itemCount = Math.Max(0, itemCount);
            _previous.Enabled = _pageIndex > 0;
            _next.Enabled = _pageIndex < _pageCount - 1;
            for (int i = 0; i < _sizeButtons.Count; i++)
            {
                bool selected = _sizes[i] == _pageSize;
                _sizeButtons[i].Style = selected ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
                _sizeButtons[i].AccessibleName = "每页 " + _sizes[i] + " 项" + (selected ? "，已选中" : "");
                _sizeButtons[i].Invalidate();
            }
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeButtons(); }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); ArrangeButtons(); }

        private void ArrangeButtons()
        {
            if (_previous == null || _next == null) return;
            int top = 0;
            int h = PanelTheme.P(34);
            int buttonW = PanelTheme.P(72);
            int gap = PanelTheme.P(8);
            _previous.SetBounds(0, top, buttonW, h);
            _next.SetBounds(buttonW + gap, top, buttonW, h);
            int x = PanelTheme.P(352);
            for (int i = 0; i < _sizeButtons.Count; i++)
            {
                _sizeButtons[i].Visible = _showPageSizes;
                if (!_showPageSizes) continue;
                _sizeButtons[i].SetBounds(x, PanelTheme.P(3), PanelTheme.P(44), PanelTheme.P(28));
                x += PanelTheme.P(50);
            }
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
            float w = Width / s, h = Height / s;
            PanelTheme.DrawText(g, "第 " + (_pageIndex + 1) + " / " + _pageCount + " 页", PanelTheme.GetFont(12.5f),
                PanelTheme.TextSecondary, 166f, 0, 132f, h, StringAlignment.Near, StringAlignment.Center);
            if (_showPageSizes)
            {
                PanelTheme.DrawText(g, "每页", PanelTheme.GetFont(12.0f), PanelTheme.TextSecondary,
                    310f, 0, 36f, h, StringAlignment.Near, StringAlignment.Center);
            }
            PanelTheme.DrawText(g, "共 " + _itemCount + " 项", PanelTheme.GetFont(12.0f), PanelTheme.TextSecondary,
                w - 146f, 0, 140f, h, StringAlignment.Far, StringAlignment.Center);
        }
    }
}
