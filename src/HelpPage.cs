using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>Scrollable, illustrated user guide hosted inside the control panel.</summary>
    internal sealed class HelpPage : Panel
    {
        private readonly HelpCanvas _canvas;

        public HelpPage(Action<string> navigate)
        {
            BackColor = PanelTheme.PageBg;
            AutoScroll = true;
            _canvas = new HelpCanvas(navigate);
            Controls.Add(_canvas);
        }

        public void ScrollToTop()
        {
            try { AutoScrollPosition = new Point(0, 0); }
            catch { }
        }

        public void ScrollToSection(string section)
        {
            if (string.IsNullOrEmpty(section)) { ScrollToTop(); return; }
            try
            {
                Relayout();
                int y = 0;
                if (string.Equals(section, HelpCanvas.IconsSection, StringComparison.Ordinal))
                    y = Math.Max(0, PanelTheme.P((int)HelpCanvas.IconsSectionY) - PanelTheme.P(10));
                AutoScrollPosition = new Point(0, y);
                PerformLayout();
            }
            catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        private void Relayout()
        {
            if (_canvas == null) return;
            using (PanelScrollLayout.Begin(this))
            {
                int reserve = SystemInformation.VerticalScrollBarWidth;
                int w = Math.Max(PanelTheme.P(560), Width - PanelTheme.P(48) - reserve);
                _canvas.SetBounds(PanelTheme.P(24), 0, w, PanelTheme.P(HelpCanvas.LogicalHeight));
                AutoScrollMinSize = new Size(0, PanelTheme.P(HelpCanvas.LogicalHeight + 16));
            }
        }
    }

    internal sealed class HelpCanvas : Control
    {
        internal const int LogicalHeight = 1574;
        internal const string IconsSection = "icons";
        internal const float IconsSectionY = 313f;

        private sealed class Topic
        {
            public GlyphKind Glyph;
            public Color Accent;
            public Color Soft;
            public string Title;
            public string Text;

            public Topic(GlyphKind glyph, Color accent, Color soft, string title, string text)
            {
                Glyph = glyph;
                Accent = accent;
                Soft = soft;
                Title = title;
                Text = text;
            }
        }

        private sealed class LinkRegion
        {
            public RectangleF Rect;
            public string Key;
        }

        private static readonly Topic[] Topics = new Topic[]
        {
            new Topic(GlyphKind.Folder, Color.FromArgb(217, 119, 6), Color.FromArgb(254, 243, 199),
                "多层文件夹",
                "停在子文件夹上约 0.5 秒，即可在鼠标处展开下一层；空白处停约 1 秒退回上一层，每层都能独立翻页。"),
            new Topic(GlyphKind.Overview, Color.FromArgb(37, 99, 235), Color.FromArgb(219, 234, 254),
                "窗口与浏览器标签",
                "外环是已打开的窗口，拖到图标即可切换；停在图标上，拖到小叉号可关闭。停在 Edge / Chrome 窗口上 0.5 秒还能展开所有标签页。"),
            new Topic(GlyphKind.Wheel, Color.FromArgb(13, 148, 136), Color.FromArgb(204, 251, 241),
                "翻页与屏幕边缘",
                "一页放不下时，用鼠标滚轮或 PageUp / PageDown 翻页；圆环靠近屏幕边缘时会自动避让，不会被截断。"),
            new Topic(GlyphKind.Sparkle, Color.FromArgb(124, 58, 237), Color.FromArgb(237, 233, 254),
                "转盘空间",
                "在桌面空白处按住约 0.5 秒进入转盘空间：内环最多 6 个常用文件夹、应用或网址；第二圈的「设置」常驻插件按本机能力提供 WLAN、飞行模式、节能、夜间模式与亮度、音量调节（悬停后滚轮调整，再缓慢缩小回上层）。"),
            new Topic(GlyphKind.Backdrop, Color.FromArgb(8, 145, 178), Color.FromArgb(207, 250, 254),
                "视图与灰幕",
            "「视图设置」可调小箭头隐藏、边框形状、名称显示、图标与环距微调、灰幕透明/亮度/渐变及背景模糊；在「灰幕特效」中切换或删除特效，在「特效商店」中下载或更新。"),
            new Topic(GlyphKind.ShortcutArrow, Color.FromArgb(225, 29, 72), Color.FromArgb(255, 228, 230),
                "图标与插件",
                "「自定义图标」可把 SVG 绑定到任意文件或文件夹；「插件拓展」里每个插件可启停、更新、删除，带参数声明的插件还会出现「参数设置」，保存后下次展开即生效。")
        };

        private static readonly string[] TipTitles =
        {
            "取消与关闭", "文件夹快捷方式", "外环翻页",
            "隐藏小箭头", "图标定制", "拓展与插件"
        };

        private static readonly string[] TipTexts =
        {
            "按 Esc、点击右键，或在空白处 / 原地松开鼠标，转盘都会立即关闭。",
            "只有指向文件夹的 .lnk 才能长按展开；指向程序或文件的快捷方式不会触发。",
            "窗口或标签页较多时，滚轮、PageUp、PageDown 只翻外环，内环常用项保持不变。",
            "切换时会重启 Windows 资源管理器，已打开的文件夹窗口会被关闭；关闭开关即可恢复。",
            "「更改图标」支持文件夹、.lnk 和 .url；「自定义图标」页可搜索 Iconfont、粘贴 SVG 代码、导入或绑定图标。",
            "左侧分组直接展开，无需悬停折叠。长按响应时间、转盘开关等通用选项在「通用设置」；开启转盘空间后才显示其分组。两个专属商店各自只显示对应插件，重名插件不会重复下载；安装后可独立更新、启用、禁用或删除。"
        };

        private static readonly Color[] TipAccents =
        {
            Color.FromArgb(37, 99, 235), Color.FromArgb(217, 119, 6), Color.FromArgb(13, 148, 136),
            Color.FromArgb(124, 58, 237), Color.FromArgb(8, 145, 178), Color.FromArgb(225, 29, 72)
        };

        private static readonly string[] LinkTitles = { "通用设置", "转盘空间", "外观与灰幕", "帮助与更新" };
        private static readonly string[] LinkSubtitles = { "转盘 · 启动 · 更新", "设置 · 插件拓展", "视图 · 灰幕特效", "使用说明 · 文档" };
        private static readonly string[] LinkKeys = { "general", "space-settings", "appearance-settings", "help" };
        private static readonly string[] DocTitles = { "灰幕特效开发文档", "转盘拓展插件开发文档" };
        private static readonly string[] DocUrls =
        {
            "https://github.com/MoXiaobai1412/DesktopTurntable/blob/main/docs/effects-guide.md",
            "https://github.com/MoXiaobai1412/DesktopTurntable/blob/main/docs/expansions.md"
        };
        private static readonly Color[] LinkAccents =
        {
            Color.FromArgb(37, 99, 235), Color.FromArgb(13, 148, 136),
            Color.FromArgb(8, 145, 178), Color.FromArgb(124, 58, 237)
        };
        private static readonly Color[] LinkSoft =
        {
            Color.FromArgb(239, 246, 255), Color.FromArgb(204, 251, 241),
            Color.FromArgb(207, 250, 254), Color.FromArgb(245, 243, 255)
        };

        private readonly Action<string> _navigate;
        private readonly List<LinkRegion> _links = new List<LinkRegion>();
        private int _hoverLink = -1;

        public HelpCanvas(Action<string> navigate)
        {
            _navigate = navigate;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelTheme.PageBg;
            TabStop = false;
            AccessibleName = "桌面转盘使用说明";
            AccessibleRole = AccessibleRole.Document;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(PanelTheme.PageBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            float s = PanelTheme.UiScale;
            float w = Math.Max(560f, Width / s);
            _links.Clear();

            float heroH = 140f;
            DrawHero(g, new RectangleF(0f, 0f, w, heroH));

            float y = 157f;
            DrawSectionTitle(g, 0f, y, w, "三步上手", "从按住到启动，只要一个流畅的动作");
            y += 30f;
            float stepGap = 14f;
            float stepW = (w - stepGap * 2f) / 3f;
            float stepH = 108f;
            string[] numbers = { "01", "02", "03" };
            string[] stepTitles = { "长按", "拖动", "松开" };
            string[] stepTexts =
            {
                "在桌面文件夹图标上按住鼠标左键约 0.5 秒（可在通用设置调整响应时间），圆环就会从图标处展开。",
                "按住左键并拖向目标图标，经过的项目会高亮；不想打开时拖回空白处松开即可取消。",
                "在目标图标上松开左键即可启动；如果松开在空白处或原地，转盘会直接收起。"
            };
            GlyphKind[] stepGlyphs = { GlyphKind.Clock, GlyphKind.Startup, GlyphKind.Check };
            Color[] stepAccents =
            {
                Color.FromArgb(37, 99, 235), Color.FromArgb(124, 58, 237), Color.FromArgb(16, 185, 129)
            };
            Color[] stepSoft =
            {
                Color.FromArgb(239, 246, 255), Color.FromArgb(245, 243, 255), Color.FromArgb(236, 253, 245)
            };
            for (int i = 0; i < 3; i++)
                DrawStep(g, new RectangleF(i * (stepW + stepGap), y, stepW, stepH), numbers[i], stepTitles[i],
                    stepTexts[i], stepGlyphs[i], stepAccents[i], stepSoft[i]);
            y += stepH + 18f;

            DrawSectionTitle(g, 0f, y, w, "自定义图标", "搜索 Iconfont、导入或粘贴 SVG，再绑定到文件夹或快捷方式");
            y += 30f;
            float iconGap = 14f;
            float iconW = (w - iconGap * 2f) / 3f;
            float iconH = 148f;
            string[] iconTitles = { "添加图标", "绑定图标", "恢复默认" };
            string[] iconTexts =
            {
                "在图标库点击「搜索 Iconfont」在线选图标，也可以粘贴 SVG 代码或导入本地 SVG 文件。",
                "点击图标卡片上的「绑定」，再选择要更改的文件夹或快捷方式。普通文件可先创建桌面快捷方式。",
                "右键已更改图标的文件夹或快捷方式，选择「更改图标」，再点击「恢复默认图标」。"
            };
            Color[] iconAccents =
            {
                Color.FromArgb(37, 99, 235), Color.FromArgb(13, 148, 136), Color.FromArgb(217, 119, 6)
            };
            Color[] iconSoft =
            {
                Color.FromArgb(239, 246, 255), Color.FromArgb(204, 251, 241), Color.FromArgb(254, 243, 199)
            };
            for (int i = 0; i < 3; i++)
                DrawIconGuide(g, new RectangleF(i * (iconW + iconGap), y, iconW, iconH), numbers[i], iconTitles[i], iconTexts[i], iconAccents[i], iconSoft[i]);
            y += iconH + 20f;

            DrawSectionTitle(g, 0f, y, w, "核心玩法", "拖动、多层展开、转盘空间与窗口切换");
            y += 30f;
            float colGap = 14f;
            float topicW = (w - colGap) / 2f;
            float topicH = 122f;
            float rowGap = 12f;
            for (int i = 0; i < Topics.Length; i++)
            {
                int row = i / 2;
                int col = i % 2;
                DrawTopic(g, new RectangleF(col * (topicW + colGap), y + row * (topicH + rowGap), topicW, topicH), Topics[i]);
            }
            y += 3f * topicH + 2f * rowGap + 20f;

            DrawSectionTitle(g, 0f, y, w, "快速设置", "点击卡片，直接前往对应页面");
            y += 30f;
            float linkGap = 12f;
            float linkW = (w - linkGap * 3f) / 4f;
            float linkH = 94f;
            for (int i = 0; i < 4; i++)
            {
                RectangleF rect = new RectangleF(i * (linkW + linkGap), y, linkW, linkH);
                LinkRegion region = new LinkRegion();
                region.Rect = rect;
                region.Key = LinkKeys[i];
                _links.Add(region);
                DrawQuickLink(g, rect, i);
            }
            y += linkH + 20f;

            DrawSectionTitle(g, 0f, y, w, "细节与提示", "几个容易忽略的小地方");
            y += 30f;
            DrawTips(g, new RectangleF(0f, y, w, 230f));
            y += 230f + 18f;

            DrawSectionTitle(g, 0f, y, w, "开发文档", "灰幕特效与转盘拓展插件的开发指南 · 点击卡片打开 GitHub");
            y += 30f;
            float docGap = 12f;
            float docW = (w - docGap) / 2f;
            float docH = 78f;
            for (int i = 0; i < 2; i++)
            {
                RectangleF rect = new RectangleF(i * (docW + docGap), y, docW, docH);
                LinkRegion region = new LinkRegion();
                region.Rect = rect;
                region.Key = DocUrls[i];
                _links.Add(region);
                DrawDocLink(g, rect, i, docW);
            }
            y += docH + 20f;

            PanelTheme.DrawText(g,
                "Windows 11 提示：「更改图标」「固定到转盘」可能在右键菜单的「显示更多选项」里。",
                PanelTheme.GetFont(11.5f), PanelTheme.TextMuted, 0f, y, w, 18f,
                StringAlignment.Center, StringAlignment.Center);
            PanelTheme.DrawText(g,
                "设置与图标保存在本机 · 仅在检查更新、访问商店或搜索 Iconfont 时联网，不会上传本地文件",
                PanelTheme.GetFont(11.5f), PanelTheme.TextMuted, 0f, y + 21f, w, 18f,
                StringAlignment.Center, StringAlignment.Center);
        }

        private void DrawDocLink(Graphics g, RectangleF r, int index, float minWidth)
        {
            bool hover = _hoverLink == 4 + index;
            Color accent = index == 0 ? Color.FromArgb(8, 145, 178) : Color.FromArgb(124, 58, 237);
            Color soft = index == 0 ? Color.FromArgb(207, 250, 254) : Color.FromArgb(245, 243, 255);
            PanelTheme.FillRound(g, r, 6f, hover ? PanelTheme.Mix(Color.White, soft, 0.72f) : PanelTheme.Card);
            PanelTheme.DrawRound(g, r, 6f, hover ? accent : PanelTheme.Border, hover ? 1.4f : 1f);
            PanelTheme.DrawText(g, DocTitles[index], PanelTheme.GetFont(13.2f, FontStyle.Bold), PanelTheme.TextPrimary,
                r.X + 16f, r.Y + 8f, r.Width - 32f, 22f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, index == 0 ? "docs/effects-guide.md" : "docs/expansions.md", PanelTheme.GetFont(10.8f, FontStyle.Bold),
                accent, r.X + 16f, r.Y + 30f, r.Width - 32f, 16f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "github.com/MoXiaobai1412/DesktopTurntable/blob/main/", PanelTheme.GetFont(8.7f), PanelTheme.TextMuted,
                r.X + 16f, r.Y + 48f, r.Width - 24f, 14f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, index == 0 ? "docs/effects-guide.md  ↗" : "docs/expansions.md  ↗", PanelTheme.GetFont(8.7f), PanelTheme.TextMuted,
                r.X + 16f, r.Y + 60f, r.Width - 24f, 13f, StringAlignment.Near, StringAlignment.Center);
        }

        private static void DrawHero(Graphics g, RectangleF r)
        {
            PanelTheme.FillRound(g, r, 6, PanelTheme.Card);
            PanelTheme.DrawRound(g, r, 6, PanelTheme.Border, 1);
            float cx = r.Right - 93, cy = r.Y + r.Height / 2;
            using (Pen ring = new Pen(PanelTheme.BorderStrong, 1))
                g.DrawEllipse(ring, cx - 46, cy - 46, 92, 92);
            using (SolidBrush dot = new SolidBrush(PanelTheme.Accent))
            {
                for (int i = 0; i < 8; i++)
                {
                    double angle = Math.PI * i / 4;
                    g.FillEllipse(dot, cx + 46 * (float)Math.Cos(angle) - 4, cy + 46 * (float)Math.Sin(angle) - 4, 8, 8);
                }
            }
            UiGlyphs.Draw(g, GlyphKind.Folder, new RectangleF(cx - 16, cy - 16, 32, 32), PanelTheme.Accent);
            PanelTheme.DrawText(g, "长按即展开，拖到即启动", PanelTheme.GetFont(21f, FontStyle.Bold), PanelTheme.TextPrimary,
                r.X + 30f, r.Y + 15f, r.Width - 220f, 42f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "从第一次长按，到多层文件夹、转盘空间与个性化设置，这一页带你玩转桌面转盘。",
                PanelTheme.GetFont(13f), PanelTheme.TextSecondary, r.X + 31f, r.Y + 58f, r.Width - 238f, 42f,
                StringAlignment.Near, StringAlignment.Near, true);
            DrawHeroBadge(g, r.X + 31f, r.Y + 104f, 78f, "基础手势");
            DrawHeroBadge(g, r.X + 117f, r.Y + 104f, 78f, "转盘空间");
            DrawHeroBadge(g, r.X + 203f, r.Y + 104f, 96f, "外观与插件");
        }

        private static void DrawHeroBadge(Graphics g, float x, float y, float width, string text)
        {
            PanelTheme.FillRound(g, new RectangleF(x, y, width, 22f), 4f, PanelTheme.AccentSoft);
            PanelTheme.DrawText(g, text, PanelTheme.GetFont(11.5f), PanelTheme.Accent, x, y, width, 22f,
                StringAlignment.Center, StringAlignment.Center);
        }

        private static void DrawSectionTitle(Graphics g, float x, float y, float w, string title, string hint)
        {
            PanelTheme.FillRound(g, new RectangleF(x + 1f, y + 6f, 4f, 15f), 2f, PanelTheme.Accent);
            PanelTheme.DrawText(g, title, PanelTheme.GetFont(16f, FontStyle.Bold), PanelTheme.TextPrimary,
                x + 14f, y, w * 0.45f, 26f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, hint, PanelTheme.GetFont(11.5f), PanelTheme.TextMuted,
                x + w * 0.36f, y, w * 0.64f, 26f, StringAlignment.Far, StringAlignment.Center);
        }

        private static void DrawStep(Graphics g, RectangleF r, string number, string title, string text,
            GlyphKind glyph, Color accent, Color soft)
        {
            PanelTheme.FillRound(g, r, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, r, 6f, PanelTheme.Border, 1f);
            RectangleF tile = new RectangleF(r.X + 16f, r.Y + 14f, 38f, 30f);
            PanelTheme.FillRound(g, tile, 9f, soft);
            PanelTheme.DrawText(g, number, PanelTheme.GetFont(12f, FontStyle.Bold), accent,
                tile.X, tile.Y, tile.Width, tile.Height, StringAlignment.Center, StringAlignment.Center);
            PanelTheme.DrawText(g, title, PanelTheme.GetFont(16f, FontStyle.Bold), PanelTheme.TextPrimary,
                r.X + 64f, r.Y + 13f, r.Width - 96f, 32f, StringAlignment.Near, StringAlignment.Center);
            UiGlyphs.Draw(g, glyph, new RectangleF(r.Right - 40f, r.Y + 19f, 22f, 22f), accent);
            PanelTheme.DrawText(g, text, PanelTheme.GetFont(12.2f), PanelTheme.TextSecondary,
                r.X + 16f, r.Y + 48f, r.Width - 32f, r.Height - 55f, StringAlignment.Near, StringAlignment.Near, true);
        }

        private static void DrawIconGuide(Graphics g, RectangleF r, string number, string title, string text, Color accent, Color soft)
        {
            PanelTheme.FillRound(g, r, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, r, 6f, PanelTheme.Border, 1f);
            RectangleF tile = new RectangleF(r.X + 16f, r.Y + 15f, 38f, 30f);
            PanelTheme.FillRound(g, tile, 9f, soft);
            PanelTheme.DrawText(g, number, PanelTheme.GetFont(12f, FontStyle.Bold), accent,
                tile.X, tile.Y, tile.Width, tile.Height, StringAlignment.Center, StringAlignment.Center);
            PanelTheme.DrawText(g, title, PanelTheme.GetFont(15.5f, FontStyle.Bold), PanelTheme.TextPrimary,
                r.X + 64f, r.Y + 14f, r.Width - 82f, 32f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, text, PanelTheme.GetFont(12.2f), PanelTheme.TextSecondary,
                r.X + 18f, r.Y + 53f, r.Width - 36f, r.Height - 62f, StringAlignment.Near, StringAlignment.Near, true);
        }

        private static void DrawTopic(Graphics g, RectangleF r, Topic topic)
        {
            PanelTheme.FillRound(g, r, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, r, 6f, PanelTheme.Border, 1f);
            RectangleF tile = new RectangleF(r.X + 16f, r.Y + 16f, 40f, 40f);
            PanelTheme.FillRound(g, tile, 12f, topic.Soft);
            UiGlyphs.Draw(g, topic.Glyph, new RectangleF(tile.X + 10f, tile.Y + 10f, 20f, 20f), topic.Accent);
            PanelTheme.DrawText(g, topic.Title, PanelTheme.GetFont(15f, FontStyle.Bold), PanelTheme.TextPrimary,
                r.X + 68f, r.Y + 12f, r.Width - 82f, 24f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, topic.Text, PanelTheme.GetFont(12.2f), PanelTheme.TextSecondary,
                r.X + 68f, r.Y + 39f, r.Width - 86f, r.Height - 49f, StringAlignment.Near, StringAlignment.Near, true);
        }

        private void DrawQuickLink(Graphics g, RectangleF r, int index)
        {
            bool hover = _hoverLink == index;
            Color accent = LinkAccents[index];
            Color soft = LinkSoft[index];
            Color fill = hover ? PanelTheme.Mix(Color.White, soft, 0.72f) : PanelTheme.Card;
            PanelTheme.FillRound(g, r, 6f, fill);
            PanelTheme.DrawRound(g, r, 6f, hover ? accent : PanelTheme.Border, hover ? 1.4f : 1f);
            RectangleF tile = new RectangleF(r.X + 14f, r.Y + 13f, 36f, 36f);
            PanelTheme.FillRound(g, tile, 11f, soft);
            UiGlyphs.Draw(g, index == 0 ? GlyphKind.Overview : (index == 1 ? GlyphKind.Wheel : (index == 2 ? GlyphKind.Backdrop : GlyphKind.Help)),
                new RectangleF(tile.X + 9f, tile.Y + 9f, 18f, 18f), accent);
            PanelTheme.DrawText(g, LinkTitles[index], PanelTheme.GetFont(13.8f, FontStyle.Bold), PanelTheme.TextPrimary,
                r.X + 57f, r.Y + 10f, r.Width - 65f, 22f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, LinkSubtitles[index], PanelTheme.GetFont(10.3f), PanelTheme.TextSecondary,
                r.X + 57f, r.Y + 31f, r.Width - 65f, 18f, StringAlignment.Near, StringAlignment.Center);
            PanelTheme.DrawText(g, "点击前往  →", PanelTheme.GetFont(11.2f, FontStyle.Bold), accent,
                r.X + 14f, r.Y + 60f, r.Width - 28f, 20f, StringAlignment.Near, StringAlignment.Center);
        }

        private static void DrawTips(Graphics g, RectangleF r)
        {
            PanelTheme.FillRound(g, r, 6f, PanelTheme.Card);
            PanelTheme.DrawRound(g, r, 6f, PanelTheme.Border, 1f);
            float padX = 20f;
            float colGap = 28f;
            float colW = (r.Width - padX * 2f - colGap) / 2f;
            float rowH = 64f;
            float padY = 17f;
            for (int i = 0; i < TipTitles.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float x = r.X + padX + col * (colW + colGap);
                float y = r.Y + padY + row * rowH;
                Color accent = TipAccents[i];
                PanelTheme.FillRound(g, new RectangleF(x, y + 6f, 4f, 13f), 2f, accent);
                PanelTheme.DrawText(g, TipTitles[i], PanelTheme.GetFont(12.8f, FontStyle.Bold), PanelTheme.TextPrimary,
                    x + 12f, y, colW - 12f, 24f, StringAlignment.Near, StringAlignment.Center);
                PanelTheme.DrawText(g, TipTexts[i], PanelTheme.GetFont(11.4f), PanelTheme.TextSecondary,
                    x + 12f, y + 25f, colW - 12f, 36f, StringAlignment.Near, StringAlignment.Near, true);
                if (col == 0 && row < 2)
                    PanelTheme.FillRound(g, new RectangleF(r.X + padX + colW + colGap / 2f - 0.5f, y + 4f, 1f, rowH - 18f), 0.5f, PanelTheme.Border);
            }
        }

        private int HitTest(Point pixelPoint)
        {
            float s = PanelTheme.UiScale;
            if (s <= 0.01f) return -1;
            PointF p = new PointF(pixelPoint.X / s, pixelPoint.Y / s);
            for (int i = 0; i < _links.Count; i++)
                if (_links[i].Rect.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = HitTest(e.Location);
            if (hit != _hoverLink)
            {
                _hoverLink = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverLink != -1)
            {
                _hoverLink = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int hit = HitTest(e.Location);
                if (hit >= 0 && hit < _links.Count && _navigate != null)
                {
                    string key = _links[hit].Key;
                    if (key != null && key.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    {
                        try { Process.Start(new ProcessStartInfo { FileName = key, UseShellExecute = true }); }
                        catch (Exception ex)
                        {
                            MessageBox.Show(FindForm(), "无法打开浏览器，请手动访问：\r\n" + key + "\r\n\r\n" + ex.Message,
                                "开发文档", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }
                    else _navigate(key);
                    return;
                }
            }
            base.OnMouseClick(e);
        }
    }
}
