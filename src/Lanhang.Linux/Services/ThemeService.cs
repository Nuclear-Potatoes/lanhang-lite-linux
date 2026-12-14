using Avalonia;
using Avalonia.Styling;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Services;

/// <summary>
/// 主题应用。设置页与启动流程共用；ViewModel 不直接碰 Application。
/// Linux 上没有 Mica/Acrylic，跟随系统即跟随桌面环境的亮暗偏好（GTK / xdg）。
/// </summary>
public sealed class ThemeService
{
    private readonly Session _session;

    public ThemeService(Session session)
    {
        _session = session;
    }

    /// <summary>light | dark | system</summary>
    public string Mode
    {
        get => _session.ThemeMode;
        set => _session.ThemeMode = value;
    }

    public ThemeVariant Current => _session.ThemeMode switch
    {
        "light" => ThemeVariant.Light,
        "dark" => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>启动时调用一次；窗口里用 {DynamicResource} 的控件会随主题自动重绘</summary>
    public void Apply()
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = Current;
        }
    }

    public void Attach(object window)
    {
        // Avalonia 的主题是应用级，不需要逐窗口挂接；保留方法以贴合原调用点
        Apply();
    }
}
