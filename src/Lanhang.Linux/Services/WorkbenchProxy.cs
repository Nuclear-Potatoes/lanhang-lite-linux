using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Services;

/// <summary>
/// 办事大厅的本地反向代理。
///
/// 网关对发往校园域名的**每一个**请求（文档、iframe、静态资源、接口）都校验
/// Token / Version / DeviceID，缺一个就回 403「请使用南昌航空大学客户端」。
/// WebKitGTK 没有给请求加头的钩子（GTK3 版 WebKit 早在 2.6 就删了
/// WebResource::send-request，web 进程扩展要另编 C 库），页面内脚本也只能管住
/// fetch/XHR，管不到 iframe 与首屏文档。所以干脆把整个站点搬到
/// http://127.0.0.1:port/ 下：网页只跟本机通信，代理在转发时统一补头。
///
/// 其他校园域名的绝对地址会改写成 /__h/&lt;host&gt;/... 的形式，同样走代理。
/// </summary>
public sealed class WorkbenchProxy : IDisposable
{
    /// <summary>响应里出现的校园域名（含子域）都改写成代理地址</summary>
    private static readonly Regex CampusHost = new(
        @"(https?)://([a-z0-9.-]+\.nchu\.edu\.cn(?::\d+)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> TextTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/html", "text/css", "text/javascript", "application/javascript",
        "application/json", "application/xml", "text/xml", "text/plain",
        "application/x-javascript", "application/manifest+json",
    };

    private readonly WorkbenchPreflight _preflight;
    private readonly CookieJar _cookies;
    private readonly HttpClient _client;

    private HttpListener? _listener;
    private Uri? _upstream;
    private string? _hallOrigin;
    private string _localOrigin = "";
    private bool _started;

    /// <summary>页面第一段脚本就要读这两个值（官方客户端由 WebView2 预先注入），代理渲染时补进 HTML</summary>
    private string _loginCode = "";
    private string _loginCookie = "";

    public WorkbenchProxy(WorkbenchPreflight preflight, CookieJar cookies)
    {
        _preflight = preflight;
        _cookies = cookies;

        var handler = new SocketsHttpHandler
        {
            // 不自动跟随 302：跳转链（go.nchu.edu.cn → miniapp.app.nchu.edu.cn/api/auth）
            // 必须逐跳经过本代理，才能每跳补头、并把 Set-Cookie 交给浏览器。
            // 自动跟随会丢掉中间那跳的 Cookie，最终落在「请在客户端中打开」错误页。
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
        };
        _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }

    /// <summary>把目标地址映射成代理地址（顺带记住上游站点）</summary>
    public async Task<string> MapAsync(string launchUrl, string? loginCode = null, string? loginCookie = null)
    {
        _loginCode = loginCode ?? "";
        _loginCookie = loginCookie ?? "";
        var target = new Uri(launchUrl);
        _upstream = new Uri($"{target.Scheme}://{target.Authority}");
        _hallOrigin = _upstream.ToString().TrimEnd('/');

        if (!_started)
        {
            var port = FreePort();
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _localOrigin = $"http://127.0.0.1:{port}";
            _started = true;
            _ = Task.Run(AcceptLoopAsync);
        }

        await Task.CompletedTask;
        return _localOrigin + target.PathAndQuery;
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private async Task AcceptLoopAsync()
    {
        while (_listener is { IsListening: true } listener)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch
            {
                return;
            }

            _ = Task.Run(() => HandleAsync(context));
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            await ForwardAsync(context).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[proxy] 502 {context.Request.Url?.PathAndQuery}: {ex.GetType().Name} {ex.Message}");
            try
            {
                context.Response.StatusCode = 502;
                context.Response.Close();
            }
            catch
            {
                // 连接已经断了
            }
        }
    }

    private async Task ForwardAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var path = request.Url?.PathAndQuery ?? "/";

        // 页面级导航到另一个校园站点时，把「当前站点」切成它，并让浏览器地址回到根路径。
        // 原因：子系统前端是 Vue Router 的 history 模式，匹配的是 location.pathname；
        // 若地址还挂着 /__h/http/miniapp.app.nchu.edu.cn/... 前缀，pathname 匹配不到路由，
        // 页面就只剩一个空的 <div id="app">，看起来就是白屏。
        if (TrySplitVirtualHost(path, out var siteOrigin, out var sitePath) && IsDocumentRequest(request))
        {
            _upstream = new Uri(siteOrigin);
            context.Response.StatusCode = 302;
            context.Response.AppendHeader("Location", sitePath);
            context.Response.Close();
            return;
        }

        // 大厅页自身的刷新：站点可能已被磁贴切走，这里切回大厅站，否则刷新必然 404
        if (IsDocumentRequest(request)
            && path.StartsWith("/workbench/", StringComparison.Ordinal)
            && _hallOrigin is not null)
        {
            _upstream = new Uri(_hallOrigin);
        }

        var upstream = ResolveUpstream(path);
        var site = SiteOf(upstream);

        using var message = new HttpRequestMessage(new HttpMethod(request.HttpMethod), upstream);

        if (request.HasEntityBody)
        {
            // 一定要读成 byte[]：StreamContent 持有的是 HttpListener 的输入流，
            // 出了这个作用域就被释放了，等到转发时必然是 ObjectDisposedException
            using var requestBody = new MemoryStream();
            await request.InputStream.CopyToAsync(requestBody).ConfigureAwait(false);
            message.Content = new ByteArrayContent(requestBody.ToArray());
            if (!string.IsNullOrEmpty(request.ContentType))
            {
                message.Content.Headers.TryAddWithoutValidation("Content-Type", request.ContentType);
            }
        }

        foreach (var name in request.Headers.AllKeys)
        {
            if (name is null) continue;
            if (name.Equals("Host", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Equals("Cookie", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) continue;
            message.Headers.TryAddWithoutValidation(name, request.Headers.GetValues(name));
        }

        foreach (var header in await _preflight.GetHeadersAsync().ConfigureAwait(false))
        {
            message.Headers.Remove(header.Key);
            message.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        var cookie = BuildCookie(request.Headers["Cookie"]);
        if (!string.IsNullOrEmpty(cookie)) message.Headers.TryAddWithoutValidation("Cookie", cookie);

        using var response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);

        context.Response.StatusCode = (int)response.StatusCode;
        if (response.Content.Headers.ContentType is { } contentType)
        {
            context.Response.ContentType = contentType.ToString();
        }

        foreach (var header in response.Headers)
        {
            if (header.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var value in header.Value) context.Response.AppendHeader("Set-Cookie", ScrubCookie(value));
                continue;
            }

            if (header.Key.Equals("Location", StringComparison.OrdinalIgnoreCase))
            {
                // 交给浏览器跳转，但目标要在代理域下，否则又绕开伪装头；
                // 相对 Location（如 miniapp 认证后的 /schedule）必须相对「当前上游」解析，
                // 否则会错误地落到大厅站的主机上去
                var rawLocation = string.Join(",", header.Value);
                context.Response.AppendHeader("Location", ResolveLocation(upstream, rawLocation));
                continue;
            }
            if (header.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) continue;
            context.Response.Headers[header.Key] = string.Join(",", header.Value);
        }

        var body = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";

        if (TextTypes.Contains(mediaType) || LooksLikeText(body))
        {
            var charset = response.Content.Headers.ContentType?.CharSet ?? "utf-8";
            string text;
            try
            {
                text = Encoding.GetEncoding(charset.Trim('"')).GetString(body);
            }
            catch
            {
                text = Encoding.UTF8.GetString(body);
            }

            var rewritten = Rewrite(text, site);
            if (mediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase))
            {
                rewritten = InjectLoginScript(rewritten);
            }

            body = Encoding.UTF8.GetBytes(rewritten);
            context.Response.ContentType = mediaType + "; charset=utf-8";
        }

        if (body.Length > 0) await context.Response.OutputStream.WriteAsync(body).ConfigureAwait(false);
        context.Response.Close();
    }

    private Uri ResolveUpstream(string pathAndQuery)
    {
        if (_upstream is null) throw new InvalidOperationException("代理还没配置上游地址");

        // /__h/<scheme>/<host>/rest → <scheme>://<host>/rest（原地址的协议要保留：
        // 不少子系统只开了 80，强行换 https 会连接被拒）
        if (TrySplitVirtualHost(pathAndQuery, out var origin, out var rest)) return new Uri(origin + rest);

        return new Uri(_upstream, pathAndQuery);
    }

    /// <summary>把响应里的校园域名换成代理地址，页面后续请求才会回到这里</summary>
    private string Rewrite(string text, string siteOrigin) =>
        // 带上端口一起匹配：只换主机名会把 https://host:1446 拼成 127.0.0.1:port:1446。
        // 当前站点要抹成根路径（SPA 的路由与相对资源都按根解析），其他站点才加 /__h/ 前缀
        CampusHost.Replace(text, match =>
        {
            var origin = $"{match.Groups[1].Value}://{match.Groups[2].Value}";
            return string.Equals(origin, siteOrigin, StringComparison.OrdinalIgnoreCase)
                ? ""
                : $"{_localOrigin}/__h/{match.Groups[1].Value}/{match.Groups[2].Value}";
        });

    private static string SiteOf(Uri uri) => $"{uri.Scheme}://{uri.Authority}";

    /// <summary>顶层导航请求（文档）才切换当前站点，脚本/图片/接口等资源不能切</summary>
    private static bool IsDocumentRequest(HttpListenerRequest request)
    {
        var dest = request.Headers["Sec-Fetch-Dest"];
        if (!string.IsNullOrEmpty(dest)) return dest.Equals("document", StringComparison.OrdinalIgnoreCase);
        return (request.Headers["Accept"] ?? "").Contains("text/html", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>/__h/&lt;scheme&gt;/&lt;host&gt;/rest → (&lt;scheme&gt;://&lt;host&gt;, /rest)</summary>
    private static bool TrySplitVirtualHost(string pathAndQuery, out string origin, out string rest)
    {
        origin = "";
        rest = "";
        if (!pathAndQuery.StartsWith("/__h/", StringComparison.Ordinal)) return false;

        var body = pathAndQuery["/__h/".Length..];
        var first = body.IndexOf('/');
        if (first < 0) return false;
        var scheme = body[..first];

        body = body[(first + 1)..];
        var second = body.IndexOf('/');
        if (second < 0) return false;

        origin = $"{scheme}://{body[..second]}";
        rest = body[second..];
        return true;
    }

    /// <summary>
    /// 解析跳转目标：绝对地址直接改写；相对地址要先相对上游主机补全，
    /// 否则浏览器会把 /schedule 挂到代理根下，代理再按大厅站去请求，必然 404。
    /// </summary>
    private string ResolveLocation(Uri upstream, string location)
    {
        if (string.IsNullOrWhiteSpace(location)) return location;

        var site = SiteOf(upstream);

        // 不能拿 UriKind.Absolute 判断绝对地址：在 Linux 上 "/schedule" 会被当成
        // file:///schedule 而返回 true，于是相对跳转被原样交出去，浏览器挂到代理根下。
        if (location.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            location.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return Rewrite(location, site);

        if (!Uri.TryCreate(upstream, location, out var combined)) return location;

        return Rewrite(combined.ToString(), site);
    }

    /// <summary>
    /// 官方客户端在页面脚本执行前把 window.loginCode / window.loginCookie 塞进网页
    /// （大厅首页第一段脚本直接读它们，拿不到就不发任何应用列表请求）。
    /// 这里把同样的赋值插到 &lt;head&gt; 之后。
    /// </summary>
    private string InjectLoginScript(string html)
    {
        if (string.IsNullOrEmpty(_loginCode) && string.IsNullOrEmpty(_loginCookie)) return html;

        var script = "<script>window.loginCode=" + JsonEncode(_loginCode) +
                     ";window.loginCookie=" + JsonEncode(_loginCookie) + ";</script>";

        var head = html.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
        if (head < 0) return script + html;

        var close = html.IndexOf('>', head);
        return close < 0 ? script + html : html.Insert(close + 1, script);
    }

    private static string JsonEncode(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private string BuildCookie(string? fromBrowser)
    {
        var session = _cookies.FirstSessionCookieValue(LanhangHttp.BaseUrl);
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(session)) parts.Add($"RCESESSIONID={session}");
        if (!string.IsNullOrWhiteSpace(fromBrowser)) parts.Add(fromBrowser);
        return string.Join("; ", parts);
    }

    /// <summary>cookie 的域要换成本机，否则浏览器会把它们丢掉</summary>
    private static string ScrubCookie(string value)
    {
        var cleaned = Regex.Replace(value, @"\s*;\s*domain=[^;]*", "", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"\s*;\s*secure", "", RegexOptions.IgnoreCase);
        return cleaned;
    }

    private static bool LooksLikeText(byte[] body) =>
        body.Length > 0 && body.Length < 20 * 1024 * 1024 && body[0] is (byte)'<' or (byte)'{' or (byte)'[' or (byte)'(';

    public void Dispose()
    {
        try
        {
            _listener?.Stop();
            _listener?.Close();
        }
        catch
        {
            // 已关闭
        }

        _client.Dispose();
        _listener = null;
    }
}
