using System;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Services;

/// <summary>
/// 页面导航。原实现是「从容器取页实例 → 赋给 Frame.Content」，
/// 这里换成 ContentControl 宿主，语义一致：页面保留构造函数注入，导航是扁平的。
/// </summary>
public sealed class NavigationService
{
    private ContentControl? _host;
    private IServiceProvider? _services;

    public event EventHandler<Type>? Navigated;

    public Type? CurrentPageType => _host?.Content?.GetType();

    public void Attach(ContentControl host, IServiceProvider services)
    {
        _host = host;
        _services = services;
    }

    public void NavigateTo(Type pageType)
    {
        if (_host is null || _services is null)
        {
            throw new InvalidOperationException("NavigationService 尚未 Attach 到宿主控件");
        }

        if (_host.Content?.GetType() == pageType) return;

        _host.Content = _services.GetRequiredService(pageType);
        Navigated?.Invoke(this, pageType);
    }

    public void NavigateTo<T>() where T : Control => NavigateTo(typeof(T));
}
