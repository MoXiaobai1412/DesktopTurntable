using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DesktopTurntable
{
    /// <summary>One SVG-bearing result returned by iconfont.cn's public search endpoint.</summary>
    internal sealed class IconfontIcon
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Svg { get; set; }
        public string SvgHash { get; set; }
        public string Width { get; set; }
        public string Height { get; set; }
        public string Key { get { return (Id ?? "") + "|" + (SvgHash ?? ""); } }
    }

    internal sealed class IconfontSearchResult
    {
        public readonly List<IconfontIcon> Icons = new List<IconfontIcon>();
        public int Total;
        public int Page = 1;
        public int PageSize = IconfontSearch.DefaultPageSize;
        public string Error;
        public bool Success { get { return string.IsNullOrEmpty(Error); } }
    }

    /// <summary>
    /// Searches iconfont.cn without an API key. The site issues a short-lived ctoken
    /// cookie on its home page; the same token must accompany the JSON search call.
    /// </summary>
    internal static class IconfontSearch
    {
        public const string HomeUrl = "https://www.iconfont.cn/";
        public const string SearchEndpoint = "https://www.iconfont.cn/api/icon/search.json";
        public const int DefaultPageSize = 12;
        public const int MaxPages = 100;
        private const int TimeoutMs = 15000;
        private const string BrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36";

        static IconfontSearch()
        {
            // .NET Framework 4.x defaults to older TLS versions on some Windows builds.
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
        }

        public static IconfontSearchResult Search(string keyword, int page)
        {
            IconfontSearchResult result = new IconfontSearchResult();
            keyword = keyword == null ? "" : keyword.Trim();
            page = Math.Max(1, page);
            result.Page = page;
            if (keyword.Length == 0) { result.Error = "请输入要搜索的图标关键词。"; return result; }
            try
            {
                CookieContainer cookies = new CookieContainer();
                Uri home = new Uri(HomeUrl);
                string html;
                HttpWebRequest start = CreateRequest(home, "GET", cookies);
                using (WebResponse homeResponse = start.GetResponse())
                using (Stream stream = homeResponse.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    html = reader.ReadToEnd();

                string token = null;
                Cookie cookie = cookies.GetCookies(home)["ctoken"];
                if (cookie != null) token = cookie.Value;
                if (string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(html))
                {
                    Match match = Regex.Match(html, "ctoken[\\s\\\"':=]+([A-Za-z0-9_-]{8,})");
                    if (match.Success) token = match.Groups[1].Value;
                }
                if (string.IsNullOrEmpty(token)) { result.Error = "Iconfont 没有返回访问令牌，请稍后再试。"; return result; }

                Uri endpoint = new Uri(SearchEndpoint);
                HttpWebRequest request = CreateRequest(endpoint, "POST", cookies);
                request.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
                request.Accept = "application/json, text/plain, */*";
                request.Referer = "https://www.iconfont.cn/search/index?searchType=icon&q=" + Uri.EscapeDataString(keyword);
                request.Headers["x-csrf-token"] = token;
                request.Headers["x-requested-with"] = "XMLHttpRequest";
                StringBuilder form = new StringBuilder();
                form.Append("q=").Append(Uri.EscapeDataString(keyword));
                form.Append("&sortType=updated_at&page=").Append(page.ToString(CultureInfo.InvariantCulture));
                form.Append("&pageSize=").Append(DefaultPageSize.ToString(CultureInfo.InvariantCulture));
                form.Append("&sType=&fromCollection=-1&fills=&t=").Append(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));
                form.Append("&ctoken=").Append(Uri.EscapeDataString(token));
                byte[] payload = Encoding.UTF8.GetBytes(form.ToString());
                request.ContentLength = payload.Length;
                using (Stream body = request.GetRequestStream()) body.Write(payload, 0, payload.Length);
                string json;
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    json = reader.ReadToEnd();
                IconfontSearchResult parsed = Parse(json);
                parsed.Page = page;
                return parsed;
            }
            catch (WebException ex)
            {
                if (ex.Status == WebExceptionStatus.Timeout) result.Error = "请求 Iconfont 超时，请检查网络后重试。";
                else if (ex.Status == WebExceptionStatus.NameResolutionFailure || ex.Status == WebExceptionStatus.ConnectFailure)
                    result.Error = "无法连接 Iconfont，请检查网络后重试。";
                else result.Error = "搜索 Iconfont 失败：" + ex.Message;
            }
            catch (Exception ex) { result.Error = "搜索 Iconfont 失败：" + ex.Message; }
            return result;
        }

        private static HttpWebRequest CreateRequest(Uri uri, string method, CookieContainer cookies)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = method;
            request.UserAgent = BrowserUserAgent;
            request.CookieContainer = cookies;
            request.Timeout = TimeoutMs;
            request.ReadWriteTimeout = TimeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.AllowAutoRedirect = true;
            request.KeepAlive = true;
            request.ServicePoint.Expect100Continue = false;
            return request;
        }

        /// <summary>Parse the JSON envelope. Kept separate so the response mapping is testable offline.</summary>
        internal static IconfontSearchResult Parse(string json)
        {
            IconfontSearchResult result = new IconfontSearchResult();
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0) { result.Error = "Iconfont 返回了空响应。"; return result; }
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                serializer.RecursionLimit = 100;
                Dictionary<string, object> root = serializer.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) { result.Error = "Iconfont 返回了无法识别的数据。"; return result; }
                object codeValue;
                int code = root.TryGetValue("code", out codeValue) && codeValue != null ? Convert.ToInt32(codeValue, CultureInfo.InvariantCulture) : 0;
                if (code != 200) { result.Error = "Iconfont 搜索未成功（代码 " + code + "），请稍后重试。"; return result; }
                object dataValue;
                Dictionary<string, object> data = root.TryGetValue("data", out dataValue) ? dataValue as Dictionary<string, object> : null;
                if (data == null) { result.Error = "Iconfont 没有返回搜索结果。"; return result; }
                object countValue;
                if (data.TryGetValue("count", out countValue) && countValue != null) result.Total = Math.Max(0, Convert.ToInt32(countValue, CultureInfo.InvariantCulture));
                object iconsValue;
                if (data.TryGetValue("icons", out iconsValue) && iconsValue != null)
                {
                    IEnumerable icons = iconsValue as IEnumerable;
                    if (icons != null)
                    {
                        foreach (object entry in icons)
                        {
                            Dictionary<string, object> icon = entry as Dictionary<string, object>;
                            if (icon == null) continue;
                            string svg = Text(icon, "show_svg");
                            if (string.IsNullOrEmpty(svg)) continue;
                            string id = Text(icon, "id");
                            string name = WebUtility.HtmlDecode(Text(icon, "name") ?? "");
                            if (name.Trim().Length == 0) name = "iconfont " + (string.IsNullOrEmpty(id) ? "图标" : id);
                            result.Icons.Add(new IconfontIcon
                            {
                                Id = id,
                                Name = name.Trim(),
                                Svg = svg,
                                SvgHash = Text(icon, "svg_hash"),
                                Width = Text(icon, "width"),
                                Height = Text(icon, "height")
                            });
                        }
                    }
                }
                return result;
            }
            catch (Exception ex)
            {
                result.Error = "解析 Iconfont 搜索结果失败：" + ex.Message;
                return result;
            }
        }

        private static string Text(Dictionary<string, object> dictionary, string key)
        {
            object value;
            if (!dictionary.TryGetValue(key, out value) || value == null) return "";
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }
    }
}
