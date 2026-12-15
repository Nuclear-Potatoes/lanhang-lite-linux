using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Lanhang.Core;
using Lanhang.Linux.Services;
using Lanhang.Linux.ViewModels;
using Lanhang.Linux.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux;

/// <summary>
/// 组合根：所有服务与 ViewModel 在这里注册，页面/窗口通过构造函数注入依赖。
/// 与 Windows 版一一对应，唯一差别是生命周期由 Avalonia 托管。
/// </summary>
public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public static MainWindow? MainWindowRef { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashLog.Write("AppDomain.UnhandledException", e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
            CrashLog.Write("UnobservedTaskException", e.Exception);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        // 单实例：托盘常驻时再次从启动器点开，只唤回已有窗口，不再起第二个进程
        if (!SingleInstance.Claim())
        {
            // 首实例可能刚启动、监听还没起来，短暂重试几次再退出
            for (var i = 0; i < 10; i++)
            {
                if (SingleInstance.SignalShow()) break;
                Thread.Sleep(200);
            }

            Environment.Exit(0);
        }

        try
        {
            var collection = new ServiceCollection();
            ConfigureServices(collection);
            Services = collection.BuildServiceProvider();

            var theme = Services.GetRequiredService<ThemeService>();
            theme.Apply();

            var window = Services.GetRequiredService<MainWindow>();
            MainWindowRef = window;
            desktop.MainWindow = window;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var startHidden = Environment.GetCommandLineArgs()
                .Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

            if (startHidden)
            {
                // 开机自启不弹窗：托盘常驻，点图标再出来
                window.HideToTray();
            }
            else
            {
                window.Show();
                Console.WriteLine($"[app] shown visible={window.IsVisible} bounds={window.Bounds} state={window.WindowState}");
            }

            // 窗口就绪后开始接收「唤回窗口」请求（从启动器/托盘再次打开）
            SingleInstance.ListenForShow(() => MainWindowRef?.RestoreFromTray());
        }
        catch (Exception ex)
        {
            CrashLog.Write("OnFrameworkInitializationCompleted", ex);
            throw;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // ---- core：网络、会话、仓储、规则 ----
        services.AddLanhangCore();

        // ---- Linux 桌面服务 ----
        services.AddSingleton<NotificationService>();
        services.AddSingleton<ReminderService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<CredentialStore>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<FloatingScheduleService>();
        services.AddSingleton<WorkbenchPreflight>();
        services.AddSingleton<WorkbenchProxy>();
        services.AddSingleton<WebAppWindowService>();

        // ---- ViewModels ----
        services.AddTransient<LoginViewModel>();
        services.AddTransient<ScheduleViewModel>();
        services.AddTransient<GradesViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<CampusNetViewModel>();
        services.AddTransient<MomentsViewModel>();
        services.AddTransient<MomentProfileViewModel>();
        services.AddTransient<MomentMessagesViewModel>();
        services.AddTransient<MomentsFilterViewModel>();
        services.AddTransient<MomentSearchViewModel>();
        services.AddTransient<PublishMomentViewModel>();

        // ---- Views ----
        services.AddSingleton<MainWindow>();
        services.AddSingleton<FloatingScheduleWindow>();
        services.AddTransient<WebAppWindow>();
        services.AddTransient<LoginPage>();        services.AddTransient<SchedulePage>();
        services.AddTransient<GradesPage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<CampusNetPage>();
        services.AddTransient<MomentsPage>();
    }
}
