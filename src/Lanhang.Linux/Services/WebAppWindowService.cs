using System;
using System.Threading.Tasks;
using Lanhang.Core.Services;
using Lanhang.Linux.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Services;

/// <summary>
/// 独立网页窗口的复用管理：办事大厅与赣青二课各一个实例，关掉后下次再建。
/// </summary>
public sealed class WebAppWindowService
{
    private const string GqhwUrl = "https://gqhw.jxmediacenter.com/#/";

    /// <summary>办事大厅的兜底地址：网关预检失败或还没回来时先用它上屏</summary>
    private const string FallbackUrl = "https://nginx-1.app.nchu.edu.cn/workbench/application.html";

    private readonly IServiceProvider _services;
    private readonly WorkbenchPreflight _preflight;
    private readonly WorkbenchProxy _proxy;
    private readonly CookieJar _cookies;

    private WebAppWindow? _workbench;
    private WebAppWindow? _gqhw;

    public WebAppWindowService(
        IServiceProvider services,
        WorkbenchPreflight preflight,
        WorkbenchProxy proxy,
        CookieJar cookies)
    {
        _services = services;
        _preflight = preflight;
        _proxy = proxy;
        _cookies = cookies;
    }

    public Task ShowWorkbenchAsync()
    {
        var window = EnsureWorkbenchWindow();

        // 先把窗口和兜底页面放上屏：网关预检要跨好几个 302，慢的时候要几十秒，
        // 不能让用户点了没反应。UA 用官方客户端指纹，否则网关会回「请使用南航客户端」
        window.Open("办事大厅", FallbackUrl, LanhangHttp.UserAgent);

        _ = LoadThroughProxyAsync(window);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 预检拿到落地地址后，把整个大厅搬到本地代理下再打开：
    /// 网关对每个请求都校验伪装头，只有经过代理的流量能全部带上。
    /// </summary>
    private async Task LoadThroughProxyAsync(WebAppWindow window)
    {
        WorkbenchLaunch launch;
        try
        {
            launch = await _preflight.PrepareAsync();
        }
        catch
        {
            return; // 预检失败就留在兜底地址上
        }

        var session = _cookies.FirstSessionCookieValue(LanhangHttp.BaseUrl);
        var local = await _proxy.MapAsync(
            string.IsNullOrWhiteSpace(launch.Url) ? FallbackUrl : launch.Url,
            launch.Token,
            string.IsNullOrEmpty(session) ? null : $"RCESESSIONID={session}");
        window.Navigate(local);
    }

    private WebAppWindow EnsureWorkbenchWindow()
    {
        if (_workbench is null)
        {
            var window = _services.GetRequiredService<WebAppWindow>();
            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_workbench, window)) _workbench = null;
            };
            _workbench = window;
        }

        return _workbench;
    }

    public void ShowGqhw()
    {
        if (_gqhw is null)
        {
            var window = _services.GetRequiredService<WebAppWindow>();
            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_gqhw, window)) _gqhw = null;
            };
            _gqhw = window;
        }

        _gqhw.Open("赣青二课", GqhwUrl);
    }
}
