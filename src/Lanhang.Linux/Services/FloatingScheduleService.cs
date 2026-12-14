using System;
using Lanhang.Core.Models;
using Lanhang.Core.Services;
using Lanhang.Linux.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Services;

/// <summary>
/// 悬浮课表生命周期：按「设置开关 + 登录态」显示/隐藏，课表数据变化时转发。
/// 窗口惰性创建 —— 不开启悬浮窗的用户不会多建顶层窗口。
/// </summary>
public sealed class FloatingScheduleService
{
    private readonly Session _session;
    private readonly IServiceProvider _services;

    private FloatingScheduleWindow? _window;

    public FloatingScheduleService(Session session, IServiceProvider services)
    {
        _session = session;
        _services = services;
    }

    public void ApplyEnabledState()
    {
        if (_session.IsLoggedIn && _session.FloatingSchedule)
        {
            Show();
        }
        else
        {
            Hide();
        }
    }

    public void Show() => EnsureWindow().ShowFloating();

    public void Hide() => _window?.HideFloating();

    public void UpdateSchedule(ScheduleData data) => _window?.UpdateSchedule(data);

    private FloatingScheduleWindow EnsureWindow() =>
        _window ??= _services.GetRequiredService<FloatingScheduleWindow>();
}
