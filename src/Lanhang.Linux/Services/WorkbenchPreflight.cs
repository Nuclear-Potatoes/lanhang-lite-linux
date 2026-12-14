using System.Collections.Generic;
using System.Threading.Tasks;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Services;

/// <summary>
/// 办事大厅打开前的网关预检（与上游同一套协议）：
/// 1. 现取 ldapToken —— 缓存的那个约 2 小时过期；
/// 2. 带伪装头跟随 go.nchu.edu.cn 的 302，沿途 Cookie 落进 CookieJar；
/// 3. 返回落地地址交给内嵌网页窗口。
///
/// 注意：WebKitGTK 有自己的 cookie 存储，与 CookieJar 不共享，
/// 所以这里的 Cookie 只影响预检本身；页面首次打开可能需要在窗口内登录一次。
/// </summary>
public sealed class WorkbenchPreflight
{
    private const string FallbackUrl = "https://nginx-1.app.nchu.edu.cn/workbench/application.html";

    private readonly RceApi _rce;
    private readonly LanhangHttp _http;
    private readonly Session _session;

    /// <summary>最近一次取到的 ldapToken（约 2 小时有效），页面内导航复用，避免每次点磁贴都现取</summary>
    private string? _token;

    public WorkbenchPreflight(RceApi rce, LanhangHttp http, Session session)
    {
        _rce = rce;
        _http = http;
        _session = session;
    }

    public async Task<WorkbenchLaunch> PrepareAsync()
    {        string url;
        try
        {
            var config = await _rce.ConfigurationAllAsync();
            url = config?.Features?.Work?.Url ?? "";
        }
        catch
        {
            url = "";
        }

        if (string.IsNullOrWhiteSpace(url)) url = FallbackUrl;

        string? token = null;
        try
        {
            token = await _rce.GetLdapTokenAsync();
        }
        catch
        {
            // 拿不到令牌也继续：页面里至少能看到自己的登录引导
        }

        if (!string.IsNullOrEmpty(token)) _token = token;

        var headers = await GetHeadersAsync();

        try
        {
            var result = await _http.GetAsync(url, withCookie: true, headers);
            if (IsUsable(result)) return new WorkbenchLaunch(result.FinalUri.ToString(), token);
        }
        catch
        {
            // 落到下面的兜底入口
        }

        // 票据失效或缺头时网关会回一整页 403「请使用南昌航空大学客户端」；
        // 再试一次已知的入口地址，仍不行就把页面交给窗口自己（可能提示登录）
        try
        {
            var result = await _http.GetAsync(FallbackUrl, withCookie: true, headers);
            if (IsUsable(result)) return new WorkbenchLaunch(FallbackUrl, token);
        }
        catch
        {
            // 网络都不通，只能先给窗口一个地址
        }

        return new WorkbenchLaunch(FallbackUrl, token);
    }

    /// <summary>伪装头：官方客户端的 UA + 令牌 + 版本 + 设备号，缺一个网关就 403</summary>
    public async Task<IReadOnlyDictionary<string, string>> GetHeadersAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            try
            {
                _token = await _rce.GetLdapTokenAsync();
            }
            catch
            {
                // 沿用空令牌，页面自己会引导登录
            }
        }

        var headers = new Dictionary<string, string>
        {
            ["User-Agent"] = LanhangHttp.UserAgent,
            ["Version"] = Session.AppVersion,
            ["DeviceID"] = _session.DeviceId,
        };
        if (!string.IsNullOrEmpty(_token)) headers["Token"] = _token;
        return headers;
    }

    /// <summary>网关正常时返回的是真正的页面，而不是 403 说明页</summary>
    private static bool IsUsable(HttpResult result) =>
        result.Status == 200
        && result.Body.Contains("<html", System.StringComparison.OrdinalIgnoreCase)
        && !result.Body.Contains("请使用南昌航空大学客户端", System.StringComparison.Ordinal);
}

/// <summary>交给网页窗口的两件套：落地地址 + 现取的令牌</summary>
public sealed record WorkbenchLaunch(string Url, string? Token);
