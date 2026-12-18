using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace DesktopTurntable
{
    /// <summary>
    /// Small self-contained SVG rasterizer for the custom folder icons. Supports the subset of SVG
    /// that ordinary icon files use: svg/g/path/rect/circle/ellipse/line/polyline/polygon/use,
    /// transforms, presentation attributes, simple class CSS, solid fills/strokes and gradients.
    /// </summary>
    public static class SvgRenderer
    {
        private const int MaxSvgChars = 800000;
        private const int MaxDepth = 48;
        private const int MaxElements = 6000;
        [ThreadStatic]
        private static int _renderNesting;

        public static Bitmap RenderFile(string path, int size)
        {
            string error;
            return RenderFile(path, size, out error);
        }

        public static Bitmap RenderFile(string path, int size, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    error = "找不到 SVG 文件。";
                    return null;
                }
                FileInfo fi = new FileInfo(path);
                if (fi.Length > MaxSvgBytes())
                {
                    error = "SVG 文件太大（最大 800 KB）。";
                    return null;
                }
                string text = File.ReadAllText(path, Encoding.UTF8);
                return Render(text, size, out error);
            }
            catch (Exception ex)
            {
                error = "读取 SVG 失败：" + ex.Message;
                return null;
            }
        }

        private static long MaxSvgBytes()
        {
            return (long)MaxSvgChars * 4L;
        }

        public static Bitmap Render(string svgText, int size, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(svgText))
            {
                error = "SVG 内容为空。";
                return null;
            }
            if (svgText.Length > MaxSvgChars)
            {
                error = "SVG 内容太长（最多 80 万字符）。";
                return null;
            }
            if (size < 8) size = 8;
            if (size > 1024) size = 1024;
            if (_renderNesting > 8)
            {
                error = "SVG 嵌套层数过多。";
                return null;
            }
            _renderNesting++;
            try
            {
                XmlDocument doc = new XmlDocument();
                XmlReaderSettings settings = new XmlReaderSettings();
                settings.DtdProcessing = DtdProcessing.Prohibit;
                settings.XmlResolver = null;
                settings.IgnoreComments = true;
                settings.IgnoreWhitespace = false;
                using (StringReader sr = new StringReader(svgText))
                using (XmlReader reader = XmlReader.Create(sr, settings))
                {
                    doc.Load(reader);
                    // XmlDocument.Load can stop once the root element is complete; drain the
                    // reader so truncated / malformed trailing markup is reported as an error.
                    while (reader.Read()) { }
                }
                XmlElement root = doc.DocumentElement;
                if (root == null || !NameIs(root, "svg"))
                {
                    error = "根节点必须是 <svg>。";
                    return null;
                }
                RenderContext ctx = new RenderContext();
                ctx.IndexDocument(root);
                return ctx.RenderRoot(root, size);
            }
            catch (XmlException ex)
            {
                error = "SVG 不是合法的 XML：" + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                error = "无法解析 SVG：" + ex.Message;
                return null;
            }
            finally
            {
                _renderNesting--;
            }
        }

        private static bool NameIs(XmlNode node, string name)
        {
            if (node == null) return false;
            string n = node.LocalName;
            return string.Equals(n, name, StringComparison.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------
        // 2D affine matrix: x' = a*x + c*y + e, y' = b*x + d*y + f
        // ------------------------------------------------------------------
        private struct Affine
        {
            public float A, B, C, D, E, F;

            public Affine(float a, float b, float c, float d, float e, float f)
            {
                A = a; B = b; C = c; D = d; E = e; F = f;
            }

            public static Affine Identity { get { return new Affine(1, 0, 0, 1, 0, 0); } }

            public static Affine Translate(float x, float y) { return new Affine(1, 0, 0, 1, x, y); }
            public static Affine Scale(float x, float y) { return new Affine(x, 0, 0, y, 0, 0); }

            public static Affine Rotate(float degrees)
            {
                double r = degrees * Math.PI / 180.0;
                float cos = (float)Math.Cos(r);
                float sin = (float)Math.Sin(r);
                return new Affine(cos, sin, -sin, cos, 0, 0);
            }

            /// <summary>Result applies b first, then a.</summary>
            public static Affine Multiply(Affine a, Affine b)
            {
                Affine r;
                r.A = a.A * b.A + a.C * b.B;
                r.B = a.B * b.A + a.D * b.B;
                r.C = a.A * b.C + a.C * b.D;
                r.D = a.B * b.C + a.D * b.D;
                r.E = a.A * b.E + a.C * b.F + a.E;
                r.F = a.B * b.E + a.D * b.F + a.F;
                return r;
            }

            public float ScaleX { get { return (float)Math.Sqrt(A * A + B * B); } }
        }

        private sealed class PaintState
        {
            public string Fill = "#FFFFFF";
            public string Stroke = null;
            public string Color = "#FFFFFF";
            public bool Visible = true;
            public string ClipPath = null;
            public float StrokeWidth = 1f;
            public float FillOpacity = 1f;
            public float StrokeOpacity = 1f;
            public float Opacity = 1f;
            public bool EvenOdd;
            public string LineCap = "butt";
            public string LineJoin = "miter";
            public float[] DashArray;
            public float DashOffset;

            public PaintState Clone()
            {
                PaintState s = (PaintState)MemberwiseClone();
                if (DashArray != null) s.DashArray = (float[])DashArray.Clone();
                return s;
            }
        }

        private sealed class RenderContext
        {
            private sealed class CssRule
            {
                public string[] Names;
                public char[] Combinators;
                public string Declarations;
                public int Specificity;
                public int Order;
            }

            private readonly Dictionary<string, XmlElement> _byId = new Dictionary<string, XmlElement>(StringComparer.Ordinal);
            private readonly Dictionary<XmlElement, XmlElement> _parentOf = new Dictionary<XmlElement, XmlElement>();
            private readonly List<CssRule> _rules = new List<CssRule>();
            private int _ruleOrder;
            private string _activeColor = "#FFFFFF";
            private float _vbW = 100f;
            private float _vbH = 100f;
            private float _vbX;
            private float _vbY;
            private int _elementCount;
            private readonly HashSet<string> _useStack = new HashSet<string>(StringComparer.Ordinal);

            public void IndexDocument(XmlElement root)
            {
                XmlNodeList styles = root.GetElementsByTagName("style");
                for (int i = 0; i < styles.Count; i++)
                {
                    ParseCss(styles[i].InnerText);
                }
                IndexIds(root);
            }

            private void IndexIds(XmlElement el)
            {
                string id = el.GetAttribute("id");
                if (!string.IsNullOrEmpty(id) && !_byId.ContainsKey(id)) _byId[id] = el;
                for (XmlNode n = el.FirstChild; n != null; n = n.NextSibling)
                {
                    XmlElement child = n as XmlElement;
                    if (child != null)
                    {
                        _parentOf[child] = el;
                        IndexIds(child);
                    }
                }
            }

            private void ParseCss(string css)
            {
                if (string.IsNullOrEmpty(css)) return;
                try
                {
                    css = Regex.Replace(css, @"/\*.*?\*/", " ", RegexOptions.Singleline);
                    MatchCollection rules = Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}");
                    for (int i = 0; i < rules.Count; i++)
                    {
                        string selectorList = rules[i].Groups[1].Value;
                        string body = rules[i].Groups[2].Value.Trim();
                        if (body.Length == 0) continue;
                        string[] parts = selectorList.Split(',');
                        for (int j = 0; j < parts.Length; j++)
                        {
                            string sel = parts[j].Trim();
                            if (sel.Length == 0) continue;
                            if (sel[0] == '@') continue;
                            if (sel.IndexOf(':') >= 0 || sel.IndexOf('[') >= 0 || sel.IndexOf(']') >= 0) continue;
                            string[] names;
                            char[] combs;
                            int spec;
                            if (!ParseSelector(sel, out names, out combs, out spec)) continue;
                            CssRule rule = new CssRule();
                            rule.Names = names;
                            rule.Combinators = combs;
                            rule.Declarations = body;
                            rule.Specificity = spec;
                            rule.Order = _ruleOrder++;
                            _rules.Add(rule);
                        }
                    }
                }
                catch { }
            }

            private static bool ParseSelector(string sel, out string[] namesOut, out char[] combsOut, out int specificity)
            {
                List<string> names = new List<string>();
                List<char> combs = new List<char>();
                specificity = 0;
                int pos = 0;
                char pending = ' ';
                int len = sel.Length;
                while (pos < len)
                {
                    while (pos < len && char.IsWhiteSpace(sel[pos])) pos++;
                    if (pos >= len) break;
                    if (sel[pos] == '>')
                    {
                        pending = '>';
                        pos++;
                        continue;
                    }
                    int start = pos;
                    while (pos < len && !char.IsWhiteSpace(sel[pos]) && sel[pos] != '>') pos++;
                    string compound = sel.Substring(start, pos - start);
                    if (!ValidateCompound(compound)) { namesOut = null; combsOut = null; return false; }
                    names.Add(compound);
                    combs.Add(pending);
                    pending = ' ';
                    specificity += SpecificityOf(compound);
                }
                if (names.Count == 0) { namesOut = null; combsOut = null; return false; }
                combs[0] = ' ';
                namesOut = names.ToArray();
                combsOut = combs.ToArray();
                return true;
            }

            private static bool ValidateCompound(string compound)
            {
                if (compound.Length == 0) return false;
                if (compound == "*") return true;
                int i = 0;
                if (compound[0] != '.' && compound[0] != '#')
                {
                    if (compound[0] == '*') i = 1;
                    else
                    {
                        while (i < compound.Length && compound[i] != '.' && compound[i] != '#')
                        {
                            if (!IsIdentChar(compound[i])) return false;
                            i++;
                        }
                    }
                }
                while (i < compound.Length)
                {
                    char kind = compound[i];
                    if (kind != '.' && kind != '#') return false;
                    i++;
                    int start = i;
                    while (i < compound.Length && compound[i] != '.' && compound[i] != '#')
                    {
                        if (!IsIdentChar(compound[i])) return false;
                        i++;
                    }
                    if (i == start) return false;
                }
                return true;
            }

            private static bool IsIdentChar(char c)
            {
                return char.IsLetterOrDigit(c) || c == '-' || c == '_' || c > 127;
            }

            private static int SpecificityOf(string compound)
            {
                int spec = 0;
                for (int i = 0; i < compound.Length; i++)
                {
                    char c = compound[i];
                    if (c == '#') spec += 100;
                    else if (c == '.') spec += 10;
                    else if (i == 0 && c != '*') spec += 1;
                }
                return spec;
            }

            private static bool CompoundMatches(string compound, XmlElement el)
            {
                if (compound == "*") return true;
                int i = 0;
                if (compound[0] != '.' && compound[0] != '#')
                {
                    int start = i;
                    if (compound[0] == '*') i = 1;
                    else
                    {
                        while (i < compound.Length && compound[i] != '.' && compound[i] != '#') i++;
                    }
                    string tag = compound.Substring(start, i - start);
                    if (tag.Length != 0 && tag != "*" && !NameIs(el, tag)) return false;
                }
                while (i < compound.Length)
                {
                    char kind = compound[i];
                    i++;
                    int start = i;
                    while (i < compound.Length && compound[i] != '.' && compound[i] != '#') i++;
                    string name = compound.Substring(start, i - start);
                    if (name.Length == 0) return false;
                    if (kind == '#')
                    {
                        if (!string.Equals(el.GetAttribute("id"), name, StringComparison.Ordinal)) return false;
                    }
                    else
                    {
                        string cls = el.GetAttribute("class");
                        if (string.IsNullOrEmpty(cls)) return false;
                        bool found = false;
                        string[] classes = cls.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int k = 0; k < classes.Length; k++)
                        {
                            if (string.Equals(classes[k], name, StringComparison.Ordinal)) { found = true; break; }
                        }
                        if (!found) return false;
                    }
                }
                return true;
            }

            private bool SelectorMatches(CssRule rule, XmlElement el)
            {
                int idx = rule.Names.Length - 1;
                if (!CompoundMatches(rule.Names[idx], el)) return false;
                XmlElement cur = el;
                for (int i = idx - 1; i >= 0; i--)
                {
                    char comb = rule.Combinators[i + 1];
                    XmlElement p;
                    _parentOf.TryGetValue(cur, out p);
                    if (comb == '>')
                    {
                        if (p == null || !CompoundMatches(rule.Names[i], p)) return false;
                        cur = p;
                    }
                    else
                    {
                        bool found = false;
                        while (p != null)
                        {
                            if (CompoundMatches(rule.Names[i], p)) { found = true; cur = p; break; }
                            XmlElement up;
                            _parentOf.TryGetValue(p, out up);
                            p = up;
                        }
                        if (!found) return false;
                    }
                }
                return true;
            }

            public Bitmap RenderRoot(XmlElement root, int size)
            {
                float vbW, vbH, vbX = 0f, vbY = 0f;
                string viewBox = root.GetAttribute("viewBox");
                if (!string.IsNullOrEmpty(viewBox))
                {
                    List<float> nums = ParseNumbers(viewBox);
                    if (nums.Count >= 4 && nums[2] > 0f && nums[3] > 0f)
                    {
                        vbX = nums[0]; vbY = nums[1]; vbW = nums[2]; vbH = nums[3];
                    }
                    else
                    {
                        ReadRootSize(root, out vbW, out vbH);
                    }
                }
                else
                {
                    ReadRootSize(root, out vbW, out vbH);
                }
                if (vbW <= 0f) vbW = 100f;
                if (vbH <= 0f) vbH = 100f;
                _vbX = vbX; _vbY = vbY; _vbW = vbW; _vbH = vbH;

                float sx = size / vbW;
                float sy = size / vbH;
                bool stretch = false;
                string par = root.GetAttribute("preserveAspectRatio");
                if (!string.IsNullOrEmpty(par) && par.Trim().StartsWith("none", StringComparison.OrdinalIgnoreCase)) stretch = true;
                if (!stretch)
                {
                    float s = Math.Min(sx, sy);
                    sx = s; sy = s;
                }
                float offsetX = (size - vbW * sx) * 0.5f - vbX * sx;
                float offsetY = (size - vbH * sy) * 0.5f - vbY * sy;
                Affine baseTransform = new Affine(sx, 0, 0, sy, offsetX, offsetY);

                Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                try
                {
                    bmp.SetResolution(96f, 96f);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        PaintState state = BuildState(root, new PaintState());
                        Affine rootTransform = ResolveTransform(root, baseTransform, state);
                        RenderChildren(g, root, state, rootTransform, 1);
                    }
                    return bmp;
                }
                catch
                {
                    bmp.Dispose();
                    throw;
                }
            }

            private static void ReadRootSize(XmlElement root, out float w, out float h)
            {
                w = 100f; h = 100f;
                bool hasW = TryParseLength(root.GetAttribute("width"), 300f, out w);
                bool hasH = TryParseLength(root.GetAttribute("height"), 150f, out h);
                if (!hasW && !hasH)
                {
                    w = 100f; h = 100f;
                }
                else if (!hasW) w = h;
                else if (!hasH) h = w;
            }

            private void RenderChildren(Graphics g, XmlElement parent, PaintState state, Affine transform, int depth)
            {
                if (depth > MaxDepth) return;
                for (XmlNode n = parent.FirstChild; n != null; n = n.NextSibling)
                {
                    XmlElement child = n as XmlElement;
                    if (child == null) continue;
                    if (IsNonRendering(child)) continue;
                    RenderElement(g, child, state, transform, depth + 1);
                }
            }

            private static string GetHref(XmlElement el)
            {
                if (el.HasAttribute("href")) return el.GetAttribute("href");
                string href = el.GetAttribute("href", "http://www.w3.org/1999/xlink");
                if (!string.IsNullOrEmpty(href)) return href;
                if (el.HasAttribute("xlink:href")) return el.GetAttribute("xlink:href");
                return "";
            }

            private Affine MapViewBox(XmlElement el, float w, float h, Affine parent)
            {
                string vb = el.GetAttribute("viewBox");
                if (!string.IsNullOrEmpty(vb))
                {
                    List<float> nums = ParseNumbers(vb);
                    if (nums.Count >= 4 && nums[2] > 0f && nums[3] > 0f && w > 0f && h > 0f)
                    {
                        float sx = w / nums[2];
                        float sy = h / nums[3];
                        string par = el.GetAttribute("preserveAspectRatio");
                        bool stretch = !string.IsNullOrEmpty(par) && par.Trim().StartsWith("none", StringComparison.OrdinalIgnoreCase);
                        if (!stretch)
                        {
                            float sc = Math.Min(sx, sy);
                            sx = sc; sy = sc;
                        }
                        float ox = -nums[0] * sx + (w - nums[2] * sx) * 0.5f;
                        float oy = -nums[1] * sy + (h - nums[3] * sy) * 0.5f;
                        return Affine.Multiply(parent, new Affine(sx, 0f, 0f, sy, ox, oy));
                    }
                }
                return parent;
            }

            private void RenderImage(Graphics g, XmlElement el, PaintState state, Affine transform)
            {
                string href = GetHref(el);
                if (string.IsNullOrEmpty(href) || !href.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return;
                int comma = href.IndexOf(',');
                if (comma <= 5) return;
                string meta = href.Substring(5, comma - 5);
                string data = href.Substring(comma + 1);
                bool base64 = meta.EndsWith(";base64", StringComparison.OrdinalIgnoreCase);
                string mime = base64 ? meta.Substring(0, meta.Length - 7) : meta;
                int semi = mime.IndexOf(';');
                if (semi >= 0) mime = mime.Substring(0, semi);
                mime = mime.Trim().ToLowerInvariant();
                float x = 0f, y = 0f, w = 0f, h = 0f, tmp;
                TryParseLength(el.GetAttribute("x"), _vbW, out x);
                TryParseLength(el.GetAttribute("y"), _vbH, out y);
                bool hasW = TryParseLength(el.GetAttribute("width"), _vbW, out tmp) && tmp > 0f; w = tmp;
                bool hasH = TryParseLength(el.GetAttribute("height"), _vbH, out tmp) && tmp > 0f; h = tmp;
                try
                {
                    if (mime == "image/svg+xml")
                    {
                        string svgText = base64 ? Encoding.UTF8.GetString(Convert.FromBase64String(data)) : Uri.UnescapeDataString(data);
                        int targetSize = 256;
                        if (hasW && w > 0f) targetSize = (int)Math.Round(w);
                        else if (hasH && h > 0f) targetSize = (int)Math.Round(h);
                        if (targetSize < 8) targetSize = 8;
                        if (targetSize > 1024) targetSize = 1024;
                        string err;
                        using (Bitmap nested = SvgRenderer.Render(svgText, targetSize, out err))
                        {
                            if (nested == null) return;
                            if (!hasW) w = hasH && h > 0f ? h * nested.Width / Math.Max(1, nested.Height) : nested.Width;
                            if (!hasH) h = hasW ? w * nested.Height / Math.Max(1, nested.Width) : nested.Height;
                            DrawEmbeddedImage(g, nested, state, transform, x, y, w, h, el);
                        }
                    }
                    else
                    {
                        byte[] bytes = null;
                        if (base64)
                        {
                            try { bytes = Convert.FromBase64String(data); }
                            catch { bytes = Convert.FromBase64String(Uri.UnescapeDataString(data)); }
                        }
                        else
                        {
                            bytes = UrlDecodeBytes(data);
                        }
                        using (MemoryStream ms = new MemoryStream(bytes))
                        using (Image img = Image.FromStream(ms))
                        {
                            if (!hasW) w = hasH && h > 0f ? h * img.Width / Math.Max(1, img.Height) : img.Width;
                            if (!hasH) h = hasW ? w * img.Height / Math.Max(1, img.Width) : img.Height;
                            DrawEmbeddedImage(g, img, state, transform, x, y, w, h, el);
                        }
                    }
                }
                catch { }
            }

            private static byte[] UrlDecodeBytes(string s)
            {
                if (s.IndexOf('%') < 0) return Encoding.UTF8.GetBytes(s);
                List<byte> bytes = new List<byte>();
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] == '%' && i + 2 < s.Length)
                    {
                        int hi = HexValue(s[i + 1]);
                        int lo = HexValue(s[i + 2]);
                        if (hi >= 0 && lo >= 0) { bytes.Add((byte)(hi * 16 + lo)); i += 2; continue; }
                    }
                    bytes.Add((byte)s[i]);
                }
                return bytes.ToArray();
            }

            private static int HexValue(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            private void DrawEmbeddedImage(Graphics g, Image img, PaintState state, Affine transform, float x, float y, float w, float h, XmlElement el)
            {
                if (w <= 0f || h <= 0f) return;
                RectangleF dest = new RectangleF(x, y, w, h);
                string par = el.GetAttribute("preserveAspectRatio");
                bool stretch = !string.IsNullOrEmpty(par) && par.Trim().StartsWith("none", StringComparison.OrdinalIgnoreCase);
                if (!stretch)
                {
                    float sc = Math.Min(w / img.Width, h / img.Height);
                    float dw = img.Width * sc;
                    float dh = img.Height * sc;
                    dest = new RectangleF(x + (w - dw) * 0.5f, y + (h - dh) * 0.5f, dw, dh);
                }
                GraphicsState saved = g.Save();
                try
                {
                    g.Transform = new Matrix(transform.A, transform.B, transform.C, transform.D, transform.E, transform.F);
                    ApplyClip(g, state);
                    float alpha = Clamp01(state.Opacity);
                    if (alpha >= 0.999f)
                    {
                        g.DrawImage(img, dest);
                    }
                    else
                    {
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ColorMatrix cm = new ColorMatrix();
                            cm.Matrix33 = alpha;
                            ia.SetColorMatrix(cm);
                            g.DrawImage(img, new PointF[] { new PointF(dest.Left, dest.Top), new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom) }, new RectangleF(0, 0, img.Width, img.Height), GraphicsUnit.Pixel, ia);
                        }
                    }
                }
                finally { g.Restore(saved); }
            }

            private static bool IsNonRendering(XmlElement el)
            {
                string n = el.LocalName;
                return NameIs(el, "defs") || NameIs(el, "style") || NameIs(el, "title") || NameIs(el, "desc") ||
                       NameIs(el, "metadata") || NameIs(el, "linearGradient") || NameIs(el, "radialGradient") ||
                       NameIs(el, "clipPath") || NameIs(el, "mask") || NameIs(el, "filter") ||
                       NameIs(el, "pattern") || NameIs(el, "symbol") || NameIs(el, "script") ||
                       NameIs(el, "animate") || NameIs(el, "animateTransform") || NameIs(el, "set");
            }

            private void RenderElement(Graphics g, XmlElement el, PaintState parentState, Affine parentTransform, int depth)
            {
                if (depth > MaxDepth) return;
                if (++_elementCount > MaxElements) return;
                string tag = el.LocalName.ToLowerInvariant();
                if (tag == "defs" || tag == "style" || tag == "title" || tag == "desc" || tag == "metadata" ||
                    tag == "lineargradient" || tag == "radialgradient" || tag == "clippath" || tag == "mask" ||
                    tag == "filter" || tag == "pattern" || tag == "script") return;

                PaintState state = BuildState(el, parentState);
                if (IsDisplayNone(el, state)) return;
                Affine local = ResolveTransform(el, parentTransform, state);

                if (tag == "g" || tag == "a" || tag == "switch")
                {
                    RenderChildren(g, el, state, local, depth);
                    return;
                }
                if (tag == "svg")
                {
                    float x = 0f, y = 0f, w = _vbW, h = _vbH, tmp;
                    TryParseLength(el.GetAttribute("x"), _vbW, out x);
                    TryParseLength(el.GetAttribute("y"), _vbH, out y);
                    if (TryParseLength(el.GetAttribute("width"), _vbW, out tmp) && tmp > 0f) w = tmp;
                    if (TryParseLength(el.GetAttribute("height"), _vbH, out tmp) && tmp > 0f) h = tmp;
                    Affine vp = Affine.Multiply(local, Affine.Translate(x, y));
                    vp = MapViewBox(el, w, h, vp);
                    RenderChildren(g, el, state, vp, depth);
                    return;
                }
                if (tag == "image")
                {
                    RenderImage(g, el, state, local);
                    return;
                }
                if (tag == "use")
                {
                    string href = GetHref(el);
                    if (string.IsNullOrEmpty(href) || href.Length < 2 || href[0] != '#') return;
                    string id = href.Substring(1);
                    XmlElement target;
                    if (!_byId.TryGetValue(id, out target)) return;
                    if (_useStack.Contains(id)) return;
                    float ux = 0f, uy = 0f;
                    TryParseLength(el.GetAttribute("x"), _vbW, out ux);
                    TryParseLength(el.GetAttribute("y"), _vbH, out uy);
                    Affine useTransform = Affine.Multiply(local, Affine.Translate(ux, uy));
                    _useStack.Add(id);
                    try
                    {
                        if (NameIs(target, "symbol"))
                        {
                            PaintState symState = BuildState(target, state);
                            float sw = _vbW, sh = _vbH, tmp;
                            if (TryParseLength(el.GetAttribute("width"), _vbW, out tmp) && tmp > 0f) sw = tmp;
                            else if (TryParseLength(target.GetAttribute("width"), _vbW, out tmp) && tmp > 0f) sw = tmp;
                            if (TryParseLength(el.GetAttribute("height"), _vbH, out tmp) && tmp > 0f) sh = tmp;
                            else if (TryParseLength(target.GetAttribute("height"), _vbH, out tmp) && tmp > 0f) sh = tmp;
                            Affine view = MapViewBox(target, sw, sh, Affine.Multiply(local, Affine.Translate(ux, uy)));
                            Affine symOwn = ResolveTransform(target, Affine.Identity, symState);
                            RenderChildren(g, target, symState, Affine.Multiply(view, symOwn), depth + 1);
                        }
                        else
                        {
                            RenderElement(g, target, state, useTransform, depth + 1);
                        }
                    }
                    finally { _useStack.Remove(id); }
                    return;
                }

                if (tag == "text" || tag == "tspan" || tag == "textpath") return; // not needed for icons

                GraphicsPath path = BuildShape(tag, el, state);
                if (path == null) return;
                try
                {
                    DrawPath(g, path, el, state, local);
                }
                finally { path.Dispose(); }
            }

            private bool IsDisplayNone(XmlElement el, PaintState state)
            {
                if (state != null && !state.Visible) return true;
                string display = el.GetAttribute("display");
                if (string.Equals(display, "none", StringComparison.OrdinalIgnoreCase)) return true;
                string vis = el.GetAttribute("visibility");
                if (string.Equals(vis, "hidden", StringComparison.OrdinalIgnoreCase) || string.Equals(vis, "collapse", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            private Affine ResolveTransform(XmlElement el, Affine parent, PaintState state)
            {
                string t = el.GetAttribute("transform");
                if (string.IsNullOrEmpty(t)) return parent;
                Affine local = ParseTransformList(t);
                return Affine.Multiply(parent, local);
            }

            private PaintState BuildState(XmlElement el, PaintState parent)
            {
                PaintState s = parent.Clone();
                ApplyDeclarations(s, el);
                if (_rules.Count > 0)
                {
                    List<CssRule> matched = null;
                    for (int i = 0; i < _rules.Count; i++)
                    {
                        if (SelectorMatches(_rules[i], el))
                        {
                            if (matched == null) matched = new List<CssRule>();
                            matched.Add(_rules[i]);
                        }
                    }
                    if (matched != null)
                    {
                        matched.Sort(delegate(CssRule a, CssRule b)
                        {
                            int c = a.Specificity.CompareTo(b.Specificity);
                            if (c != 0) return c;
                            return a.Order.CompareTo(b.Order);
                        });
                        for (int i = 0; i < matched.Count; i++) ApplyDeclarations(s, matched[i].Declarations);
                    }
                }
                string style = el.GetAttribute("style");
                if (!string.IsNullOrEmpty(style)) ApplyDeclarations(s, style);
                return s;
            }

            private void ApplyDeclarations(PaintState s, XmlElement el)
            {
                // Presentation attributes from the element (style/classes applied before have lower priority).
                ApplyProperty(s, "fill", el.GetAttribute("fill"));
                ApplyProperty(s, "stroke", el.GetAttribute("stroke"));
                ApplyProperty(s, "stroke-width", el.GetAttribute("stroke-width"));
                ApplyProperty(s, "fill-opacity", el.GetAttribute("fill-opacity"));
                ApplyProperty(s, "stroke-opacity", el.GetAttribute("stroke-opacity"));
                ApplyProperty(s, "opacity", el.GetAttribute("opacity"));
                ApplyProperty(s, "fill-rule", el.GetAttribute("fill-rule"));
                ApplyProperty(s, "stroke-linecap", el.GetAttribute("stroke-linecap"));
                ApplyProperty(s, "stroke-linejoin", el.GetAttribute("stroke-linejoin"));
                ApplyProperty(s, "stroke-dasharray", el.GetAttribute("stroke-dasharray"));
                ApplyProperty(s, "stroke-dashoffset", el.GetAttribute("stroke-dashoffset"));
                ApplyProperty(s, "color", el.GetAttribute("color"));
                ApplyProperty(s, "clip-path", el.GetAttribute("clip-path"));
                ApplyProperty(s, "display", el.GetAttribute("display"));
                ApplyProperty(s, "visibility", el.GetAttribute("visibility"));
            }

            private void ApplyDeclarations(PaintState s, string declarations)
            {
                if (string.IsNullOrEmpty(declarations)) return;
                string[] parts = declarations.Split(';');
                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i];
                    int colon = part.IndexOf(':');
                    if (colon <= 0) continue;
                    string name = part.Substring(0, colon).Trim().ToLowerInvariant();
                    string value = part.Substring(colon + 1).Trim();
                    ApplyProperty(s, name, value);
                }
            }

            private void ApplyProperty(PaintState s, string name, string value)
            {
                if (string.IsNullOrEmpty(name)) return;
                value = value.Trim();
                if (value.Length == 0) return;
                if (string.Equals(value, "inherit", StringComparison.OrdinalIgnoreCase)) return;
                // Strip !important
                int bang = value.IndexOf('!');
                if (bang >= 0) value = value.Substring(0, bang).Trim();
                switch (name)
                {
                    case "fill":
                        s.Fill = value;
                        break;
                    case "stroke":
                        s.Stroke = value;
                        break;
                    case "stroke-width":
                        s.StrokeWidth = ParseFloatOr(value, s.StrokeWidth);
                        if (s.StrokeWidth < 0f) s.StrokeWidth = 0f;
                        break;
                    case "fill-opacity":
                        s.FillOpacity = Clamp01(ParseFloatOr(value, s.FillOpacity));
                        break;
                    case "stroke-opacity":
                        s.StrokeOpacity = Clamp01(ParseFloatOr(value, s.StrokeOpacity));
                        break;
                    case "opacity":
                        s.Opacity = Clamp01(s.Opacity * Clamp01(ParseFloatOr(value, 1f)));
                        break;
                    case "color":
                        if (!string.Equals(value, "currentColor", StringComparison.OrdinalIgnoreCase)) s.Color = value;
                        break;
                    case "clip-path":
                        s.ClipPath = string.Equals(value, "none", StringComparison.OrdinalIgnoreCase) ? null : value;
                        break;
                    case "display":
                        if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase)) s.Visible = false;
                        break;
                    case "visibility":
                        if (string.Equals(value, "hidden", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "collapse", StringComparison.OrdinalIgnoreCase)) s.Visible = false;
                        else if (string.Equals(value, "visible", StringComparison.OrdinalIgnoreCase)) s.Visible = true;
                        break;
                    case "fill-rule":
                        s.EvenOdd = string.Equals(value, "evenodd", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "stroke-linecap":
                        s.LineCap = value;
                        break;
                    case "stroke-linejoin":
                        s.LineJoin = value;
                        break;
                    case "stroke-dasharray":
                        s.DashArray = ParseDashArray(value);
                        break;
                    case "stroke-dashoffset":
                        s.DashOffset = ParseFloatOr(value, 0f);
                        break;
                }
            }

            private static float[] ParseDashArray(string value)
            {
                if (string.IsNullOrEmpty(value)) return null;
                if (string.Equals(value.Trim(), "none", StringComparison.OrdinalIgnoreCase)) return null;
                List<float> nums = ParseNumbers(value);
                if (nums.Count == 0) return null;
                float[] arr = new float[nums.Count];
                for (int i = 0; i < nums.Count; i++) arr[i] = nums[i];
                return arr;
            }

            private GraphicsPath BuildShape(string tag, XmlElement el, PaintState state)
            {
                GraphicsPath path = new GraphicsPath();
                if (state.EvenOdd) path.FillMode = FillMode.Alternate; else path.FillMode = FillMode.Winding;
                try
                {
                    if (tag == "path")
                    {
                        string d = el.GetAttribute("d");
                        if (string.IsNullOrEmpty(d)) { path.Dispose(); return null; }
                        if (!PathParser.Build(d, path)) { path.Dispose(); return null; }
                    }
                    else if (tag == "rect")
                    {
                        float x = 0f, y = 0f, w = 0f, h = 0f;
                        TryParseLength(el.GetAttribute("x"), _vbW, out x);
                        TryParseLength(el.GetAttribute("y"), _vbH, out y);
                        if (!TryParseLength(el.GetAttribute("width"), _vbW, out w)) { path.Dispose(); return null; }
                        if (!TryParseLength(el.GetAttribute("height"), _vbH, out h)) { path.Dispose(); return null; }
                        if (w <= 0f || h <= 0f) { path.Dispose(); return null; }
                        float rx = 0f, ry = 0f;
                        bool hasRx = el.HasAttribute("rx") && TryParseLength(el.GetAttribute("rx"), _vbW, out rx);
                        bool hasRy = el.HasAttribute("ry") && TryParseLength(el.GetAttribute("ry"), _vbH, out ry);
                        if (!hasRx) rx = hasRy ? ry : 0f;
                        if (!hasRy) ry = rx;
                        if (rx > w * 0.5f) rx = w * 0.5f;
                        if (ry > h * 0.5f) ry = h * 0.5f;
                        if (rx > 0f && ry > 0f) AddRoundRect(path, x, y, w, h, rx, ry);
                        else path.AddRectangle(new RectangleF(x, y, w, h));
                    }
                    else if (tag == "circle")
                    {
                        float cx = 0f, cy = 0f, r = 0f;
                        TryParseLength(el.GetAttribute("cx"), _vbW, out cx);
                        TryParseLength(el.GetAttribute("cy"), _vbH, out cy);
                        if (!TryParseLength(el.GetAttribute("r"), Math.Min(_vbW, _vbH), out r) || r <= 0f) { path.Dispose(); return null; }
                        AddEllipse(path, cx, cy, r, r);
                    }
                    else if (tag == "ellipse")
                    {
                        float cx = 0f, cy = 0f, rx = 0f, ry = 0f;
                        TryParseLength(el.GetAttribute("cx"), _vbW, out cx);
                        TryParseLength(el.GetAttribute("cy"), _vbH, out cy);
                        if (!TryParseLength(el.GetAttribute("rx"), _vbW, out rx)) { path.Dispose(); return null; }
                        if (!TryParseLength(el.GetAttribute("ry"), _vbH, out ry)) { path.Dispose(); return null; }
                        if (rx <= 0f || ry <= 0f) { path.Dispose(); return null; }
                        AddEllipse(path, cx, cy, rx, ry);
                    }
                    else if (tag == "line")
                    {
                        float x1 = 0f, y1 = 0f, x2 = 0f, y2 = 0f;
                        TryParseLength(el.GetAttribute("x1"), _vbW, out x1);
                        TryParseLength(el.GetAttribute("y1"), _vbH, out y1);
                        TryParseLength(el.GetAttribute("x2"), _vbW, out x2);
                        TryParseLength(el.GetAttribute("y2"), _vbH, out y2);
                        path.AddLine(x1, y1, x2, y2);
                    }
                    else if (tag == "polyline" || tag == "polygon")
                    {
                        List<float> nums = ParseNumbers(el.GetAttribute("points"));
                        if (nums.Count < 4) { path.Dispose(); return null; }
                        int pairs = nums.Count / 2;
                        PointF[] pts = new PointF[pairs];
                        for (int i = 0; i < pairs; i++)
                            pts[i] = new PointF(nums[i * 2], nums[i * 2 + 1]);
                        if (tag == "polygon") path.AddPolygon(pts);
                        else path.AddLines(pts);
                    }
                    else
                    {
                        path.Dispose();
                        return null;
                    }
                    return path;
                }
                catch
                {
                    path.Dispose();
                    return null;
                }
            }

            private static void AddEllipse(GraphicsPath path, float cx, float cy, float rx, float ry)
            {
                // Cubic approximation of an ellipse (four arcs, kappa).
                float k = 0.5522847498f;
                float kx = rx * k;
                float ky = ry * k;
                path.StartFigure();
                path.AddBezier(cx + rx, cy, cx + rx, cy + ky, cx + kx, cy + ry, cx, cy + ry);
                path.AddBezier(cx, cy + ry, cx - kx, cy + ry, cx - rx, cy + ky, cx - rx, cy);
                path.AddBezier(cx - rx, cy, cx - rx, cy - ky, cx - kx, cy - ry, cx, cy - ry);
                path.AddBezier(cx, cy - ry, cx + kx, cy - ry, cx + rx, cy - ky, cx + rx, cy);
                path.CloseFigure();
            }

            private static void AddRoundRect(GraphicsPath path, float x, float y, float w, float h, float rx, float ry)
            {
                float k = 0.5522847498f;
                float kx = rx * k;
                float ky = ry * k;
                path.StartFigure();
                path.AddLine(x + rx, y, x + w - rx, y);
                path.AddBezier(x + w - rx, y, x + w - rx + kx, y, x + w, y + ry - ky, x + w, y + ry);
                path.AddLine(x + w, y + ry, x + w, y + h - ry);
                path.AddBezier(x + w, y + h - ry, x + w, y + h - ry + ky, x + w - rx + kx, y + h, x + w - rx, y + h);
                path.AddLine(x + w - rx, y + h, x + rx, y + h);
                path.AddBezier(x + rx, y + h, x + rx - kx, y + h, x, y + h - ry + ky, x, y + h - ry);
                path.AddLine(x, y + h - ry, x, y + ry);
                path.AddBezier(x, y + ry, x, y + ry - ky, x + rx - kx, y, x + rx, y);
                path.CloseFigure();
            }

            private void DrawPath(Graphics g, GraphicsPath path, XmlElement el, PaintState state, Affine transform)
            {
                if (path.PointCount == 0) return;
                GraphicsState saved = g.Save();
                try
                {
                    g.Transform = new Matrix(transform.A, transform.B, transform.C, transform.D, transform.E, transform.F);
                    ApplyClip(g, state);
                    RectangleF bounds = path.GetBounds();
                    if (bounds.Width <= 0f && bounds.Height <= 0f) bounds = new RectangleF(bounds.X - 1f, bounds.Y - 1f, 2f, 2f);
                    float opacity = Clamp01(state.Opacity);
                    string fill = ResolvePaint(state.Fill, state);
                    if (!string.IsNullOrEmpty(fill) && !IsNone(fill))
                    {
                        float alpha = Clamp01(state.FillOpacity * opacity);
                        if (alpha > 0.001f)
                        {
                            using (Brush brush = CreateBrush(fill, bounds, alpha, state))
                            {
                                if (brush != null) g.FillPath(brush, path);
                            }
                        }
                    }
                    string stroke = ResolvePaint(state.Stroke, state);
                    if (!string.IsNullOrEmpty(stroke) && !IsNone(stroke) && state.StrokeWidth > 0f)
                    {
                        float alpha = Clamp01(state.StrokeOpacity * opacity);
                        if (alpha > 0.001f)
                        {
                            using (Pen pen = CreatePen(stroke, bounds, state, alpha))
                            {
                                if (pen != null)
                                {
                                    pen.LineJoin = LineJoinFor(state.LineJoin);
                                    pen.StartCap = LineCapFor(state.LineCap);
                                    pen.EndCap = pen.StartCap;
                                    if (state.DashArray != null && state.DashArray.Length > 0 && state.DashArray.Length <= 16)
                                    {
                                        try
                                        {
                                            float w = Math.Max(0.01f, state.StrokeWidth);
                                            float[] dashes = new float[state.DashArray.Length];
                                            bool any = false;
                                            for (int i = 0; i < dashes.Length; i++)
                                            {
                                                dashes[i] = state.DashArray[i] / w;
                                                if (dashes[i] > 0f) any = true;
                                            }
                                            if (any) { pen.DashStyle = DashStyle.Custom; pen.DashPattern = dashes; pen.DashOffset = state.DashOffset / w; }
                                        }
                                        catch { }
                                    }
                                    g.DrawPath(pen, path);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    g.Restore(saved);
                }
            }

            private static bool IsNone(string paint)
            {
                return string.Equals(paint.Trim(), "none", StringComparison.OrdinalIgnoreCase);
            }

            private void ApplyClip(Graphics g, PaintState state)
            {
                if (string.IsNullOrEmpty(state.ClipPath)) return;
                GraphicsPath clip = BuildClipPath(state.ClipPath);
                if (clip == null) return;
                try { g.SetClip(clip, CombineMode.Intersect); }
                finally { clip.Dispose(); }
            }

            private GraphicsPath BuildClipPath(string clipRef)
            {
                string id = ExtractUrlId(clipRef);
                if (id == null) return null;
                XmlElement cp;
                if (!_byId.TryGetValue(id, out cp) || !NameIs(cp, "clipPath")) return null;
                GraphicsPath combined = new GraphicsPath();
                string rule = cp.GetAttribute("clip-rule");
                if (string.Equals(rule, "evenodd", StringComparison.OrdinalIgnoreCase)) combined.FillMode = FillMode.Alternate;
                AddClipChildren(combined, cp, Affine.Identity, 0);
                if (combined.PointCount == 0) { combined.Dispose(); return null; }
                return combined;
            }

            private void AddClipChildren(GraphicsPath combined, XmlElement parent, Affine parentTransform, int depth)
            {
                if (depth > 16) return;
                for (XmlNode n = parent.FirstChild; n != null; n = n.NextSibling)
                {
                    XmlElement child = n as XmlElement;
                    if (child == null) continue;
                    string tag = child.LocalName.ToLowerInvariant();
                    if (tag == "title" || tag == "desc" || tag == "metadata") continue;
                    Affine t = Affine.Multiply(parentTransform, ResolveTransform(child, Affine.Identity, new PaintState()));
                    if (tag == "use")
                    {
                        string href = GetHref(child);
                        if (string.IsNullOrEmpty(href) || href.Length < 2 || href[0] != '#') continue;
                        XmlElement target;
                        if (!_byId.TryGetValue(href.Substring(1), out target)) continue;
                        if (NameIs(target, "clipPath")) continue;
                        float ux = 0f, uy = 0f, tmp;
                        TryParseLength(child.GetAttribute("x"), _vbW, out ux);
                        TryParseLength(child.GetAttribute("y"), _vbH, out uy);
                        Affine ut = Affine.Multiply(t, Affine.Translate(ux, uy));
                        if (NameIs(target, "symbol"))
                        {
                            float sw = _vbW, sh = _vbH;
                            if (TryParseLength(child.GetAttribute("width"), _vbW, out tmp) && tmp > 0f) sw = tmp;
                            if (TryParseLength(child.GetAttribute("height"), _vbH, out tmp) && tmp > 0f) sh = tmp;
                            ut = MapViewBox(target, sw, sh, ut);
                            AddClipChildren(combined, target, ut, depth + 1);
                        }
                        else if (IsShapeTag(target.LocalName))
                        {
                            AddClipShape(combined, target, ut);
                        }
                        else
                        {
                            AddClipChildren(combined, target, ut, depth + 1);
                        }
                        continue;
                    }
                    if (tag == "g" || tag == "svg")
                    {
                        AddClipChildren(combined, child, t, depth + 1);
                        continue;
                    }
                    if (IsShapeTag(child.LocalName))
                    {
                        AddClipShape(combined, child, t);
                    }
                }
            }

            private static bool IsShapeTag(string tag)
            {
                tag = tag.ToLowerInvariant();
                return tag == "path" || tag == "rect" || tag == "circle" || tag == "ellipse" || tag == "polygon" || tag == "polyline" || tag == "line";
            }

            private void AddClipShape(GraphicsPath combined, XmlElement shapeEl, Affine transform)
            {
                string tag = shapeEl.LocalName.ToLowerInvariant();
                GraphicsPath p = BuildShape(tag, shapeEl, new PaintState());
                if (p == null) return;
                try
                {
                    if (transform.A != 1f || transform.B != 0f || transform.C != 0f || transform.D != 1f || transform.E != 0f || transform.F != 0f)
                    {
                        using (Matrix m = new Matrix(transform.A, transform.B, transform.C, transform.D, transform.E, transform.F)) p.Transform(m);
                    }
                    combined.AddPath(p, false);
                }
                finally { p.Dispose(); }
            }

            private static string ResolvePaint(string paint, PaintState state)
            {
                if (string.IsNullOrEmpty(paint)) return paint;
                string t = paint.Trim();
                if (string.Equals(t, "currentColor", StringComparison.OrdinalIgnoreCase))
                    return state != null && !string.IsNullOrEmpty(state.Color) ? state.Color : "#FFFFFF";
                return t;
            }

            private Brush CreateBrush(string paint, RectangleF bounds, float alpha, PaintState state)
            {
                paint = ResolvePaint(paint, state);
                if (paint.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
                {
                    string id = ExtractUrlId(paint);
                    if (id != null)
                    {
                        XmlElement grad;
                        if (_byId.TryGetValue(id, out grad))
                        {
                            if (NameIs(grad, "linearGradient") || NameIs(grad, "radialGradient"))
                            {
                                _activeColor = state != null && !string.IsNullOrEmpty(state.Color) ? state.Color : "#FFFFFF";
                                Brush b = CreateGradientBrush(grad, bounds, alpha, 0);
                                if (b != null) return b;
                                // Fall back to the first stop as a solid colour.
                                Color c;
                                if (TryGradientFallbackColor(grad, alpha, 0, out c)) return new SolidBrush(c);
                            }
                        }
                    }
                    string fallbackPaint = state != null && !string.IsNullOrEmpty(state.Color) ? state.Color : "#FFFFFF";
                    Color fb;
                    if (TryParseColor(fallbackPaint, out fb))
                        return new SolidBrush(Color.FromArgb((int)Math.Round(fb.A * Clamp01(alpha)), fb.R, fb.G, fb.B));
                    return new SolidBrush(Color.FromArgb(0, 0, 0, 0));
                }
                Color color;
                if (!TryParseColor(paint, out color)) return new SolidBrush(Color.Black);
                color = Color.FromArgb((int)Math.Round(color.A * Clamp01(alpha)), color.R, color.G, color.B);
                return new SolidBrush(color);
            }

            private Pen CreatePen(string paint, RectangleF bounds, PaintState state, float alpha)
            {
                paint = ResolvePaint(paint, state);
                Brush brush = null;
                if (paint.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
                {
                    brush = CreateBrush(paint, bounds, alpha, state);
                    if (brush != null)
                    {
                        Pen p = new Pen(brush, state.StrokeWidth);
                        return p;
                    }
                }
                Color color;
                if (!TryParseColor(paint, out color)) color = Color.Black;
                color = Color.FromArgb((int)Math.Round(color.A * Clamp01(alpha)), color.R, color.G, color.B);
                return new Pen(color, state.StrokeWidth);
            }

            private static string ExtractUrlId(string paint)
            {
                int start = paint.IndexOf('(');
                int end = paint.LastIndexOf(')');
                if (start < 0 || end <= start) return null;
                string inner = paint.Substring(start + 1, end - start - 1).Trim();
                if (inner.Length >= 2)
                {
                    char first = inner[0];
                    char last = inner[inner.Length - 1];
                    if ((first == '\'' && last == '\'') || (first == '"' && last == '"'))
                        inner = inner.Substring(1, inner.Length - 2).Trim();
                }
                if (inner.StartsWith("#")) inner = inner.Substring(1);
                if (inner.Length == 0) return null;
                int hash = inner.IndexOf('#');
                if (hash > 0) inner = inner.Substring(0, hash);
                return inner;
            }

            private XmlElement ResolveGradient(XmlElement grad)
            {
                // Follow xlink:href / href to a base gradient when this one only overrides some attributes.
                XmlElement current = grad;
                for (int depth = 0; depth < 8; depth++)
                {
                    string href = GetHref(current);
                    if (string.IsNullOrEmpty(href) || href.Length < 2 || href[0] != '#') return current;
                    XmlElement parent;
                    if (!_byId.TryGetValue(href.Substring(1), out parent)) return current;
                    if (!NameIs(parent, "linearGradient") && !NameIs(parent, "radialGradient")) return current;
                    current = parent;
                }
                return current;
            }

            private List<KeyValuePair<float, Color>> ReadStops(XmlElement grad, float alpha, int depth)
            {
                List<KeyValuePair<float, Color>> stops = new List<KeyValuePair<float, Color>>();
                XmlElement source = grad;
                // Prefer stops on the element itself; otherwise inherit from href target.
                CollectStops(grad, alpha, stops);
                if (stops.Count == 0 && depth < 8)
                {
                    string href = GetHref(grad);
                    if (!string.IsNullOrEmpty(href) && href.Length >= 2 && href[0] == '#')
                    {
                        XmlElement parent;
                        if (_byId.TryGetValue(href.Substring(1), out parent))
                            return ReadStops(parent, alpha, depth + 1);
                    }
                }
                return stops;
            }

            private void CollectStops(XmlElement grad, float alpha, List<KeyValuePair<float, Color>> stops)
            {
                for (XmlNode n = grad.FirstChild; n != null; n = n.NextSibling)
                {
                    XmlElement stop = n as XmlElement;
                    if (stop == null || !NameIs(stop, "stop")) continue;
                    string offText = stop.GetAttribute("offset");
                    float offset = 0f;
                    if (!string.IsNullOrEmpty(offText))
                    {
                        offText = offText.Trim();
                        if (offText.EndsWith("%"))
                        {
                            float p;
                            if (float.TryParse(offText.Substring(0, offText.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out p)) offset = p / 100f;
                        }
                        else float.TryParse(offText, NumberStyles.Float, CultureInfo.InvariantCulture, out offset);
                    }
                    if (offset < 0f) offset = 0f;
                    if (offset > 1f) offset = 1f;
                    string colorText = stop.GetAttribute("stop-color");
                    string style = stop.GetAttribute("style");
                    float stopOpacity = 1f;
                    if (!string.IsNullOrEmpty(style))
                    {
                        string[] parts = style.Split(';');
                        for (int i = 0; i < parts.Length; i++)
                        {
                            int colon = parts[i].IndexOf(':');
                            if (colon <= 0) continue;
                            string key = parts[i].Substring(0, colon).Trim().ToLowerInvariant();
                            string val = parts[i].Substring(colon + 1).Trim();
                            if (key == "stop-color") colorText = val;
                            else if (key == "stop-opacity") stopOpacity = Clamp01(ParseFloatOr(val, 1f));
                        }
                    }
                    float attrOpacity = Clamp01(ParseFloatOr(stop.GetAttribute("stop-opacity"), 1f));
                    stopOpacity *= attrOpacity;
                    if (!string.IsNullOrEmpty(colorText) && string.Equals(colorText.Trim(), "currentColor", StringComparison.OrdinalIgnoreCase))
                        colorText = _activeColor;
                    Color color;
                    if (string.IsNullOrEmpty(colorText) || !TryParseColor(colorText, out color)) color = Color.Black;
                    float a = Clamp01(color.A / 255f * stopOpacity * alpha);
                    color = Color.FromArgb((int)Math.Round(a * 255f), color.R, color.G, color.B);
                    stops.Add(new KeyValuePair<float, Color>(offset, color));
                }
            }

            private bool TryGradientFallbackColor(XmlElement grad, float alpha, int depth, out Color color)
            {
                color = Color.Black;
                List<KeyValuePair<float, Color>> stops = ReadStops(grad, alpha, depth);
                if (stops.Count == 0) return false;
                stops.Sort(delegate(KeyValuePair<float, Color> a, KeyValuePair<float, Color> b) { return a.Key.CompareTo(b.Key); });
                color = stops[0].Value;
                return true;
            }

            private Brush CreateGradientBrush(XmlElement grad, RectangleF bounds, float alpha, int depth)
            {
                if (depth > 6) return null;
                XmlElement source = ResolveGradient(grad);
                bool radial = NameIs(source, "radialGradient");
                List<KeyValuePair<float, Color>> stops = ReadStops(grad, alpha, 0);
                if (stops.Count == 0) return null;
                stops.Sort(delegate(KeyValuePair<float, Color> a, KeyValuePair<float, Color> b) { return a.Key.CompareTo(b.Key); });
                bool userSpace = string.Equals(source.GetAttribute("gradientUnits"), "userSpaceOnUse", StringComparison.OrdinalIgnoreCase);

                if (stops.Count == 1)
                {
                    return new SolidBrush(stops[0].Value);
                }
                try
                {
                    if (!radial)
                    {
                        float x1, y1, x2, y2;
                        ReadFraction(source, "x1", 0f, bounds, userSpace, true, out x1);
                        ReadFraction(source, "y1", 0f, bounds, userSpace, false, out y1);
                        ReadFraction(source, "x2", 1f, bounds, userSpace, true, out x2);
                        ReadFraction(source, "y2", 0f, bounds, userSpace, false, out y2);
                        if (Math.Abs(x1 - x2) < 0.001f && Math.Abs(y1 - y2) < 0.001f)
                        {
                            return new SolidBrush(stops[0].Value);
                        }
                        LinearGradientBrush brush = new LinearGradientBrush(new PointF(x1, y1), new PointF(x2, y2), stops[0].Value, stops[stops.Count - 1].Value);
                        ColorBlend blend = new ColorBlend(stops.Count);
                        for (int i = 0; i < stops.Count; i++)
                        {
                            blend.Positions[i] = stops[i].Key;
                            blend.Colors[i] = stops[i].Value;
                        }
                        brush.InterpolationColors = blend;
                        return brush;
                    }
                    else
                    {
                        float cx, cy, r;
                        ReadFraction(source, "cx", 0.5f, bounds, userSpace, true, out cx);
                        ReadFraction(source, "cy", 0.5f, bounds, userSpace, false, out cy);
                        ReadFraction(source, "r", 0.5f, bounds, userSpace, false, out r);
                        if (r <= 0.001f) r = Math.Max(bounds.Width, bounds.Height) * 0.5f;
                        if (r <= 0.001f) return new SolidBrush(stops[0].Value);
                        GraphicsPath ellipse = new GraphicsPath();
                        ellipse.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
                        PathGradientBrush brush = new PathGradientBrush(ellipse);
                        brush.CenterPoint = new PointF(cx, cy);
                        brush.CenterColor = stops[0].Value;
                        Color[] surround = new Color[Math.Max(1, stops.Count - 1)];
                        for (int i = 1; i < stops.Count; i++) surround[i - 1] = stops[i].Value;
                        brush.SurroundColors = surround;
                        ColorBlend blend = new ColorBlend(stops.Count);
                        for (int i = 0; i < stops.Count; i++)
                        {
                            blend.Positions[i] = stops[i].Key;
                            blend.Colors[i] = stops[i].Value;
                        }
                        brush.InterpolationColors = blend;
                        // The path used to construct the brush is copied by GDI+; disposing is safe.
                        ellipse.Dispose();
                        return brush;
                    }
                }
                catch
                {
                    return new SolidBrush(stops[0].Value);
                }
            }

            private void ReadFraction(XmlElement el, string attr, float defaultValue, RectangleF bounds, bool userSpace, bool isX, out float value)
            {
                string text = el.GetAttribute(attr);
                if (string.IsNullOrEmpty(text))
                {
                    value = userSpace ? (isX ? bounds.Left : bounds.Top) + defaultValue * (isX ? bounds.Width : bounds.Height) : (isX ? bounds.Left : bounds.Top) + defaultValue * (isX ? bounds.Width : bounds.Height);
                    return;
                }
                text = text.Trim();
                float refVal = isX ? _vbW : _vbH;
                if (text.EndsWith("%"))
                {
                    float p;
                    if (float.TryParse(text.Substring(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out p))
                    {
                        if (userSpace) value = p / 100f * refVal;
                        else value = (isX ? bounds.Left : bounds.Top) + p / 100f * (isX ? bounds.Width : bounds.Height);
                        return;
                    }
                }
                float number;
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                {
                    if (userSpace) value = number;
                    else value = (isX ? bounds.Left : bounds.Top) + number * (isX ? bounds.Width : bounds.Height);
                    return;
                }
                value = userSpace ? 0f : (isX ? bounds.Left : bounds.Top) + defaultValue * (isX ? bounds.Width : bounds.Height);
            }

            private static LineJoin LineJoinFor(string value)
            {
                if (string.Equals(value, "round", StringComparison.OrdinalIgnoreCase)) return LineJoin.Round;
                if (string.Equals(value, "bevel", StringComparison.OrdinalIgnoreCase)) return LineJoin.Bevel;
                return LineJoin.Miter;
            }

            private static LineCap LineCapFor(string value)
            {
                if (string.Equals(value, "round", StringComparison.OrdinalIgnoreCase)) return LineCap.Round;
                if (string.Equals(value, "square", StringComparison.OrdinalIgnoreCase)) return LineCap.Square;
                return LineCap.Flat;
            }

            // ----- attribute helpers -----

            private static bool TryParseLength(string text, float reference, out float value)
            {
                value = 0f;
                if (string.IsNullOrEmpty(text)) return false;
                text = text.Trim();
                if (text.Length == 0) return false;
                float factor = 1f;
                if (text.EndsWith("%"))
                {
                    float p;
                    if (!float.TryParse(text.Substring(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out p)) return false;
                    value = reference * p / 100f;
                    return true;
                }
                char last = text[text.Length - 1];
                if (char.IsLetter(last))
                {
                    string unit = text.Substring(text.Length - 2).ToLowerInvariant();
                    if (unit == "px") { factor = 1f; text = text.Substring(0, text.Length - 2); }
                    else if (unit == "pt") { factor = 1.3333333f; text = text.Substring(0, text.Length - 2); }
                    else if (unit == "pc") { factor = 16f; text = text.Substring(0, text.Length - 2); }
                    else if (unit == "mm") { factor = 3.7795275f; text = text.Substring(0, text.Length - 2); }
                    else if (unit == "cm") { factor = 37.795275f; text = text.Substring(0, text.Length - 2); }
                    else if (unit == "in") { factor = 96f; text = text.Substring(0, text.Length - 2); }
                    else if (unit == "em") { factor = 16f; text = text.Substring(0, text.Length - 2); }
                    else if (unit == "ex") { factor = 8f; text = text.Substring(0, text.Length - 2); }
                    else { text = text.Substring(0, text.Length - 1); }
                }
                float number;
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return false;
                if (float.IsNaN(number) || float.IsInfinity(number)) return false;
                value = number * factor;
                return true;
            }

            private static float ParseFloatOr(string text, float fallback)
            {
                if (string.IsNullOrEmpty(text)) return fallback;
                text = text.Trim();
                if (text.EndsWith("%"))
                {
                    float p;
                    if (float.TryParse(text.Substring(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out p)) return p / 100f;
                    return fallback;
                }
                float v;
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
                return fallback;
            }

            private static float Clamp01(float v)
            {
                if (float.IsNaN(v)) return 0f;
                if (v < 0f) return 0f;
                if (v > 1f) return 1f;
                return v;
            }

            public static Affine ParseTransformList(string text)
            {
                Affine total = Affine.Identity;
                if (string.IsNullOrEmpty(text)) return total;
                int pos = 0;
                while (pos < text.Length)
                {
                    while (pos < text.Length && (char.IsWhiteSpace(text[pos]) || text[pos] == ',')) pos++;
                    if (pos >= text.Length) break;
                    int nameStart = pos;
                    while (pos < text.Length && char.IsLetter(text[pos])) pos++;
                    string name = text.Substring(nameStart, pos - nameStart);
                    while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
                    if (pos >= text.Length || text[pos] != '(') break;
                    int end = text.IndexOf(')', pos);
                    if (end < 0) break;
                    string argsText = text.Substring(pos + 1, end - pos - 1);
                    pos = end + 1;
                    List<float> a = ParseNumbers(argsText);
                    Affine t = Affine.Identity;
                    string fn = name.ToLowerInvariant();
                    if (fn == "matrix" && a.Count >= 6) t = new Affine(a[0], a[1], a[2], a[3], a[4], a[5]);
                    else if (fn == "translate") { float tx = a.Count > 0 ? a[0] : 0f; float ty = a.Count > 1 ? a[1] : 0f; t = Affine.Translate(tx, ty); }
                    else if (fn == "scale") { float sx = a.Count > 0 ? a[0] : 1f; float sy = a.Count > 1 ? a[1] : sx; t = Affine.Scale(sx, sy); }
                    else if (fn == "rotate")
                    {
                        float angle = a.Count > 0 ? a[0] : 0f;
                        if (a.Count >= 3) t = Affine.Multiply(Affine.Translate(a[1], a[2]), Affine.Multiply(Affine.Rotate(angle), Affine.Translate(-a[1], -a[2])));
                        else t = Affine.Rotate(angle);
                    }
                    else if (fn == "skewx") { float tg = (float)Math.Tan((a.Count > 0 ? a[0] : 0f) * Math.PI / 180.0); t = new Affine(1, 0, tg, 1, 0, 0); }
                    else if (fn == "skewy") { float tg = (float)Math.Tan((a.Count > 0 ? a[0] : 0f) * Math.PI / 180.0); t = new Affine(1, tg, 0, 1, 0, 0); }
                    total = Affine.Multiply(total, t);
                }
                return total;
            }

            public static List<float> ParseNumbers(string text)
            {
                List<float> list = new List<float>();
                if (string.IsNullOrEmpty(text)) return list;
                int i = 0;
                int n = text.Length;
                while (i < n)
                {
                    while (i < n && (char.IsWhiteSpace(text[i]) || text[i] == ',')) i++;
                    if (i >= n) break;
                    int start = i;
                    if (text[i] == '+' || text[i] == '-') i++;
                    bool dot = false;
                    while (i < n)
                    {
                        char c = text[i];
                        if (char.IsDigit(c)) { i++; continue; }
                        if (c == '.' && !dot) { dot = true; i++; continue; }
                        if ((c == 'e' || c == 'E') && i + 1 < n)
                        {
                            int j = i + 1;
                            if (j < n && (text[j] == '+' || text[j] == '-')) j++;
                            if (j < n && char.IsDigit(text[j])) { i = j + 1; while (i < n && char.IsDigit(text[i])) i++; }
                            break;
                        }
                        break;
                    }
                    if (i == start) { i++; continue; }
                    float v;
                    if (float.TryParse(text.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) list.Add(v);
                }
                return list;
            }

            public static bool TryParseColor(string text, out Color color)
            {
                color = Color.Black;
                if (string.IsNullOrEmpty(text)) return false;
                text = text.Trim();
                if (text.Length == 0) return false;
                if (string.Equals(text, "currentColor", StringComparison.OrdinalIgnoreCase)) { color = Color.Black; return true; }
                if (string.Equals(text, "transparent", StringComparison.OrdinalIgnoreCase)) { color = Color.FromArgb(0, 0, 0, 0); return true; }
                if (text[0] == '#')
                {
                    string hex = text.Substring(1).Trim();
                    if (hex.Length == 3 || hex.Length == 4)
                    {
                        int r = HexDigit(hex[0]); int g = HexDigit(hex[1]); int b = HexDigit(hex[2]); int a = hex.Length == 4 ? HexDigit(hex[3]) : 15;
                        if (r < 0 || g < 0 || b < 0 || a < 0) return false;
                        color = Color.FromArgb(a * 17, r * 17, g * 17, b * 17);
                        return true;
                    }
                    if (hex.Length == 6 || hex.Length == 8)
                    {
                        int v;
                        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
                        if (hex.Length == 6)
                        {
                            color = Color.FromArgb(255, (v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
                        }
                        else
                        {
                            color = Color.FromArgb(v & 0xFF, (v >> 24) & 0xFF, (v >> 16) & 0xFF, (v >> 8) & 0xFF);
                        }
                        return true;
                    }
                    // Numeric without leading # is not valid SVG, but some hand-written icons omit it.
                    return false;
                }
                if (text.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
                {
                    int open = text.IndexOf('(');
                    int close = text.LastIndexOf(')');
                    if (open < 0 || close <= open) return false;
                    string inner = text.Substring(open + 1, close - open - 1).Replace("/", ",");
                    string[] parts = inner.Split(new char[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 3) return false;
                    int r = ParseColorChannel(parts[0]);
                    int g = ParseColorChannel(parts[1]);
                    int b = ParseColorChannel(parts[2]);
                    float a = 1f;
                    if (parts.Length >= 4)
                    {
                        string at = parts[3].Trim();
                        if (at.EndsWith("%"))
                        {
                            float p;
                            if (float.TryParse(at.Substring(0, at.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out p)) a = p / 100f;
                        }
                        else float.TryParse(at, NumberStyles.Float, CultureInfo.InvariantCulture, out a);
                    }
                    a = Clamp01(a);
                    color = Color.FromArgb((int)Math.Round(a * 255f), ClampByte(r), ClampByte(g), ClampByte(b));
                    return true;
                }
                Color named = Color.FromName(text);
                if (named.IsKnownColor || named.A > 0 || string.Equals(text, "black", StringComparison.OrdinalIgnoreCase))
                {
                    color = Color.FromArgb(255, named.R, named.G, named.B);
                    return true;
                }
                // Extra common names that Color.FromName may not know.
                switch (text.ToLowerInvariant())
                {
                    case "white": color = Color.White; return true;
                    case "black": color = Color.Black; return true;
                    case "red": color = Color.FromArgb(255, 255, 0, 0); return true;
                    case "green": color = Color.FromArgb(255, 0, 128, 0); return true;
                    case "blue": color = Color.FromArgb(255, 0, 0, 255); return true;
                    case "yellow": color = Color.FromArgb(255, 255, 255, 0); return true;
                    case "orange": color = Color.FromArgb(255, 255, 165, 0); return true;
                    case "purple": color = Color.FromArgb(255, 128, 0, 128); return true;
                    case "gray": case "grey": color = Color.FromArgb(255, 128, 128, 128); return true;
                }
                return false;
            }

            private static int HexDigit(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            private static int ParseColorChannel(string s)
            {
                s = s.Trim();
                if (s.EndsWith("%"))
                {
                    float p;
                    if (float.TryParse(s.Substring(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out p)) return (int)Math.Round(Clamp01(p / 100f) * 255f);
                    return 0;
                }
                float v;
                if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return (int)Math.Round(Math.Max(0f, Math.Min(255f, v)));
                return 0;
            }

            private static int ClampByte(int v)
            {
                if (v < 0) return 0;
                if (v > 255) return 255;
                return v;
            }
        }

        // ------------------------------------------------------------------
        // SVG path data parser
        // ------------------------------------------------------------------
        private sealed class PathParser
        {
            private readonly string _d;
            private int _pos;
            private GraphicsPath _path;

            private PathParser(string d, GraphicsPath path)
            {
                _d = d ?? "";
                _path = path;
            }

            public static bool Build(string d, GraphicsPath path)
            {
                if (string.IsNullOrEmpty(d)) return false;
                PathParser p = new PathParser(d, path);
                return p.Parse();
            }

            private void SkipSeparators()
            {
                while (_pos < _d.Length && (char.IsWhiteSpace(_d[_pos]) || _d[_pos] == ',')) _pos++;
            }

            private bool AtNumber()
            {
                SkipSeparators();
                if (_pos >= _d.Length) return false;
                char c = _d[_pos];
                return c == '+' || c == '-' || c == '.' || (c >= '0' && c <= '9');
            }

            private bool TryReadNumber(out float value)
            {
                value = 0f;
                if (!AtNumber()) return false;
                int start = _pos;
                if (_d[_pos] == '+' || _d[_pos] == '-') _pos++;
                bool dot = false;
                bool digit = false;
                while (_pos < _d.Length)
                {
                    char c = _d[_pos];
                    if (c >= '0' && c <= '9') { digit = true; _pos++; continue; }
                    if (c == '.' && !dot) { dot = true; _pos++; continue; }
                    if ((c == 'e' || c == 'E') && digit)
                    {
                        int save = _pos;
                        _pos++;
                        if (_pos < _d.Length && (_d[_pos] == '+' || _d[_pos] == '-')) _pos++;
                        int digits = _pos;
                        while (_pos < _d.Length && _d[_pos] >= '0' && _d[_pos] <= '9') _pos++;
                        if (_pos == digits) { _pos = save; }
                        else break;
                    }
                    break;
                }
                if (!digit && !dot) return false;
                return float.TryParse(_d.Substring(start, _pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            }

            private bool ReadBoolFlag(out bool flag)
            {
                flag = false;
                SkipSeparators();
                if (_pos >= _d.Length) return false;
                char c = _d[_pos];
                if (c == '0' || c == '1') { flag = c == '1'; _pos++; return true; }
                return false;
            }

            private bool ReadNumbers(int count, float[] values)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!TryReadNumber(out values[i])) return false;
                }
                return true;
            }

            private bool Parse()
            {
                float cx = 0f, cy = 0f, startX = 0f, startY = 0f;
                float lastCtrlX = 0f, lastCtrlY = 0f;
                char prevCmd = '\0';
                bool firstFigure = true;
                char cmd = '\0';
                while (true)
                {
                    SkipSeparators();
                    if (_pos >= _d.Length) break;
                    char c = _d[_pos];
                    if (IsCommand(c))
                    {
                        cmd = c;
                        _pos++;
                    }
                    else if (cmd == '\0')
                    {
                        break;
                    }
                    else if (_pos >= _d.Length)
                    {
                        break;
                    }
                    bool relative = char.IsLower(cmd);
                    char upper = char.ToUpperInvariant(cmd);
                    float[] a = new float[8];
                    if (upper == 'Z')
                    {
                        _path.CloseFigure();
                        cx = startX; cy = startY;
                        prevCmd = 'Z';
                        cmd = '\0';
                        continue;
                    }
                    else if (upper == 'M')
                    {
                        if (!ReadNumbers(2, a)) break;
                        float x = relative ? cx + a[0] : a[0];
                        float y = relative ? cy + a[1] : a[1];
                        _path.StartFigure();
                        firstFigure = false;
                        cx = x; cy = y; startX = x; startY = y;
                        prevCmd = 'M';
                        cmd = relative ? 'l' : 'L';
                        continue;
                    }
                    else if (upper == 'L')
                    {
                        if (!ReadNumbers(2, a)) break;
                        float x = relative ? cx + a[0] : a[0];
                        float y = relative ? cy + a[1] : a[1];
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        _path.AddLine(cx, cy, x, y);
                        cx = x; cy = y;
                        prevCmd = 'L';
                    }
                    else if (upper == 'H')
                    {
                        if (!ReadNumbers(1, a)) break;
                        float x = relative ? cx + a[0] : a[0];
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        _path.AddLine(cx, cy, x, cy);
                        cx = x;
                        prevCmd = 'H';
                    }
                    else if (upper == 'V')
                    {
                        if (!ReadNumbers(1, a)) break;
                        float y = relative ? cy + a[0] : a[0];
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        _path.AddLine(cx, cy, cx, y);
                        cy = y;
                        prevCmd = 'V';
                    }
                    else if (upper == 'C')
                    {
                        if (!ReadNumbers(6, a)) break;
                        float x1 = relative ? cx + a[0] : a[0];
                        float y1 = relative ? cy + a[1] : a[1];
                        float x2 = relative ? cx + a[2] : a[2];
                        float y2 = relative ? cy + a[3] : a[3];
                        float x = relative ? cx + a[4] : a[4];
                        float y = relative ? cy + a[5] : a[5];
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        _path.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                        lastCtrlX = x2; lastCtrlY = y2;
                        cx = x; cy = y;
                        prevCmd = 'C';
                    }
                    else if (upper == 'S')
                    {
                        if (!ReadNumbers(4, a)) break;
                        float x1, y1;
                        if (prevCmd == 'C' || prevCmd == 'S') { x1 = 2f * cx - lastCtrlX; y1 = 2f * cy - lastCtrlY; }
                        else { x1 = cx; y1 = cy; }
                        float x2 = relative ? cx + a[0] : a[0];
                        float y2 = relative ? cy + a[1] : a[1];
                        float x = relative ? cx + a[2] : a[2];
                        float y = relative ? cy + a[3] : a[3];
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        _path.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                        lastCtrlX = x2; lastCtrlY = y2;
                        cx = x; cy = y;
                        prevCmd = 'S';
                    }
                    else if (upper == 'Q')
                    {
                        if (!ReadNumbers(4, a)) break;
                        float qx = relative ? cx + a[0] : a[0];
                        float qy = relative ? cy + a[1] : a[1];
                        float x = relative ? cx + a[2] : a[2];
                        float y = relative ? cy + a[3] : a[3];
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        AddQuad(cx, cy, qx, qy, x, y);
                        lastCtrlX = qx; lastCtrlY = qy;
                        cx = x; cy = y;
                        prevCmd = 'Q';
                    }
                    else if (upper == 'T')
                    {
                        if (!ReadNumbers(2, a)) break;
                        float qx, qy;
                        if (prevCmd == 'Q' || prevCmd == 'T') { qx = 2f * cx - lastCtrlX; qy = 2f * cy - lastCtrlY; }
                        else { qx = cx; qy = cy; }
                        float x = relative ? cx + a[0] : a[0];
                        float y = relative ? cy + a[1] : a[1];
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        AddQuad(cx, cy, qx, qy, x, y);
                        lastCtrlX = qx; lastCtrlY = qy;
                        cx = x; cy = y;
                        prevCmd = 'T';
                    }
                    else if (upper == 'A')
                    {
                        if (!ReadNumbers(3, a)) break;
                        bool largeArc, sweep;
                        if (!ReadBoolFlag(out largeArc)) break;
                        if (!ReadBoolFlag(out sweep)) break;
                        float x, y;
                        if (!TryReadNumber(out x) || !TryReadNumber(out y)) break;
                        float rx = a[0], ry = a[1], rot = a[2];
                        if (relative) { x += cx; y += cy; }
                        if (firstFigure) { _path.StartFigure(); firstFigure = false; }
                        if (Math.Abs(x - cx) < 0.0001f && Math.Abs(y - cy) < 0.0001f) { prevCmd = 'A'; continue; }
                        AddArc(cx, cy, rx, ry, rot, largeArc, sweep, x, y);
                        cx = x; cy = y;
                        prevCmd = 'A';
                    }
                    else
                    {
                        break;
                    }
                }
                return _path.PointCount > 0;
            }

            private void AddQuad(float x0, float y0, float qx, float qy, float x, float y)
            {
                float c1x = x0 + 2f / 3f * (qx - x0);
                float c1y = y0 + 2f / 3f * (qy - y0);
                float c2x = x + 2f / 3f * (qx - x);
                float c2y = y + 2f / 3f * (qy - y);
                _path.AddBezier(x0, y0, c1x, c1y, c2x, c2y, x, y);
            }

            // SVG endpoint arc -> center parameterization, split into cubic bezier segments.
            private void AddArc(float x1, float y1, float rxIn, float ryIn, float rotationDeg, bool largeArc, bool sweep, float x2, float y2)
            {
                float rx = Math.Abs(rxIn), ry = Math.Abs(ryIn);
                if (rx < 0.0001f || ry < 0.0001f)
                {
                    _path.AddLine(x1, y1, x2, y2);
                    return;
                }
                double phi = rotationDeg * Math.PI / 180.0;
                double cosPhi = Math.Cos(phi), sinPhi = Math.Sin(phi);
                double dx2 = (x1 - x2) / 2.0, dy2 = (y1 - y2) / 2.0;
                double x1p = cosPhi * dx2 + sinPhi * dy2;
                double y1p = -sinPhi * dx2 + cosPhi * dy2;
                double rx2 = rx * rx, ry2 = ry * ry;
                double x1p2 = x1p * x1p, y1p2 = y1p * y1p;
                double lambda = x1p2 / rx2 + y1p2 / ry2;
                if (lambda > 1.0)
                {
                    double scale = Math.Sqrt(lambda);
                    rx = (float)(rx * scale);
                    ry = (float)(ry * scale);
                    rx2 = rx * rx; ry2 = ry * ry;
                }
                double sign = (largeArc == sweep) ? -1.0 : 1.0;
                double numerator = rx2 * ry2 - rx2 * y1p2 - ry2 * x1p2;
                double denominator = rx2 * y1p2 + ry2 * x1p2;
                double coef = 0.0;
                if (denominator > 0.0)
                {
                    double v = numerator / denominator;
                    if (v < 0.0) v = 0.0;
                    coef = sign * Math.Sqrt(v);
                }
                double cxp = coef * (rx * y1p / ry);
                double cyp = coef * (-(ry * x1p) / rx);
                double cx = cosPhi * cxp - sinPhi * cyp + (x1 + x2) / 2.0;
                double cy = sinPhi * cxp + cosPhi * cyp + (y1 + y2) / 2.0;
                double ux = (x1p - cxp) / rx;
                double uy = (y1p - cyp) / ry;
                double vx = (-x1p - cxp) / rx;
                double vy = (-y1p - cyp) / ry;
                double theta1 = Math.Atan2(uy, ux);
                double dTheta = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
                if (!sweep && dTheta > 0) dTheta -= 2.0 * Math.PI;
                else if (sweep && dTheta < 0) dTheta += 2.0 * Math.PI;
                int segments = (int)Math.Ceiling(Math.Abs(dTheta) / (Math.PI / 2.0));
                if (segments < 1) segments = 1;
                double delta = dTheta / segments;
                double t = (4.0 / 3.0) * Math.Tan(delta / 4.0);
                double angle = theta1;
                double px = x1, py = y1;
                for (int i = 0; i < segments; i++)
                {
                    double a1 = angle;
                    double a2 = angle + delta;
                    double cos1 = Math.Cos(a1), sin1 = Math.Sin(a1);
                    double cos2 = Math.Cos(a2), sin2 = Math.Sin(a2);
                    // Unit-circle control points.
                    double q1x = cos1 - t * sin1;
                    double q1y = sin1 + t * cos1;
                    double q2x = cos2 + t * sin2;
                    double q2y = sin2 - t * cos2;
                    double ex = cos2, ey = sin2;
                    PointF c1 = MapEllipse(q1x, q1y, rx, ry, cosPhi, sinPhi, cx, cy);
                    PointF c2 = MapEllipse(q2x, q2y, rx, ry, cosPhi, sinPhi, cx, cy);
                    PointF end = MapEllipse(ex, ey, rx, ry, cosPhi, sinPhi, cx, cy);
                    _path.AddBezier((float)px, (float)py, c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
                    px = end.X; py = end.Y;
                    angle = a2;
                }
            }

            private static PointF MapEllipse(double ux, double uy, double rx, double ry, double cosPhi, double sinPhi, double cx, double cy)
            {
                double ax = rx * ux, ay = ry * uy;
                float x = (float)(cosPhi * ax - sinPhi * ay + cx);
                float y = (float)(sinPhi * ax + cosPhi * ay + cy);
                return new PointF(x, y);
            }

            private static bool IsCommand(char c)
            {
                switch (c)
                {
                    case 'M': case 'm': case 'L': case 'l': case 'H': case 'h': case 'V': case 'v':
                    case 'C': case 'c': case 'S': case 's': case 'Q': case 'q': case 'T': case 't':
                    case 'A': case 'a': case 'Z': case 'z':
                        return true;
                }
                return false;
            }
        }
    }
}
