using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Avalonia.Platform;
using Avalonia.Threading;
using Lanhang.Core.Services;
using Lanhang.Linux.Services;
using Lanhang.Linux.ViewModels;
using Lanhang.Linux.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux;

/// <summary>
/// 主窗口：自绘 48px 标题栏 + 左侧扁平导航 + 内容宿主。
/// 关闭时按设置收进托盘（提醒需要进程常驻），托盘菜单的「退出」才真正结束进程。
/// </summary>
public partial class MainWindow : Window
{
    private readonly NavigationService _navigation;
    private readonly IServiceProvider _services;
    private readonly Session _session;
    private readonly ReminderService _reminder;
    private readonly NotificationService _notify;
    private readonly FloatingScheduleService _floating;
    private readonly WebAppWindowService _webApps;

    private TrayIcon? _tray;
    private bool _exiting;

    private readonly Dictionary<string, Type> _pages = new()
    {
        ["schedule"] = typeof(SchedulePage),
        ["grades"] = typeof(GradesPage),
        ["campusnet"] = typeof(CampusNetPage),
        ["moments"] = typeof(MomentsPage),
        ["settings"] = typeof(SettingsPage),
    };

    public MainWindow(NavigationService navigation, IServiceProvider services, Session session,
        ReminderService reminder, NotificationService notify, FloatingScheduleService floating,
        WebAppWindowService webApps)
    {
        _navigation = navigation;
        _services = services;
        _session = session;
        _reminder = reminder;
        _notify = notify;
        _floating = floating;
        _webApps = webApps;

        InitializeComponent();

        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Lanhang.Linux/Assets/app.ico")));

        _navigation.Attach(ContentHost, services);

        TitleBar.PointerPressed += OnTitleBarPressed;
        Closing += OnClosing;

        SetupTray();

        if (_session.IsLoggedIn)
        {
            ShowShell();
        }
        else
        {
            ShowLogin();
        }

        _reminder.ApplyEnabledState();
        _floating.ApplyEnabledState();
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    public void ShowLogin()
    {
        NavPane.IsVisible = false;

        // 侧栏隐藏后第一列必须收成 0，否则内容区仍从 220px 处开始，登录卡片会整体右偏
        ContentGrid.ColumnDefinitions[0].Width = new GridLength(0);

        HeaderTitle.Text = "";
        ContentHost.Content = _services.GetRequiredService<LoginPage>();
    }

    public void ShowShell()
    {
        ContentGrid.ColumnDefinitions[0].Width = new GridLength(220);
        NavPane.IsVisible = true;
        NavigateTo("schedule");
    }

    private void OnNavClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;

        // 办事大厅与赣青二课是独立网页窗口，不切换主内容区
        if (tag == "workbench")
        {
            _ = _webApps.ShowWorkbenchAsync();
            return;
        }

        if (tag == "gqhw")
        {
            _webApps.ShowGqhw();
            return;
        }

        NavigateTo(tag);
    }

    private void NavigateTo(string tag)
    {
        if (!_pages.TryGetValue(tag, out var pageType)) return;

        _navigation.NavigateTo(pageType);
        HeaderTitle.Text = tag switch
        {
            "grades" => "成绩",
            "campusnet" => "校园网",
            "moments" => "工作圈",
            "settings" => "设置",
            _ => "课表",
        };

        foreach (var (button, key) in new[]
                 {
                     (NavSchedule, "schedule"), (NavGrades, "grades"),
                     (NavCampusNet, "campusnet"), (NavMoments, "moments"),
                     (NavSettings, "settings"),
                 })
        {
            button.Classes.Set("active", key == tag);
        }
    }

    /// <summary>登录页回调：登录成功后进主界面</summary>
    public void OnSignedIn()
    {
        _reminder.ApplyEnabledState();
        _floating.ApplyEnabledState();
        ShowShell();
    }

    /// <summary>设置页退出登录后回到登录页</summary>
    public void OnSignedOut()
    {
        _reminder.Stop();
        ShowLogin();
    }

    // ------------------------------------------------------------------ 托盘

    private void SetupTray()
    {
        try
        {
            _tray = new TrayIcon
            {
                ToolTipText = "蓝航 Lite",
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Lanhang.Linux/Assets/app.ico"))),
            };

            var menu = new NativeMenu();

            var show = new NativeMenuItem("显示主窗口");
            show.Click += (_, _) => RestoreFromTray();
            menu.Add(show);

            menu.Add(new NativeMenuItemSeparator());

            var exit = new NativeMenuItem("退出");
            exit.Click += (_, _) => ExitApplication();
            menu.Add(exit);

            _tray.Menu = menu;
            _tray.Clicked += (_, _) => RestoreFromTray();

            TrayIcon.SetIcons(Application.Current!, new TrayIcons { _tray });
        }
        catch (Exception ex)
        {
            // 桌面环境不支持托盘（如没有 AppIndicator）时，窗口仍可正常使用
            CrashLog.Write("SetupTray", ex);
        }
    }

    public void HideToTray()
    {
        Hide();

        if (!_session.TrayHintShown)
        {
            _session.TrayHintShown = true;
            _notify.Show("蓝航 Lite 仍在后台运行", "课前提醒需要它保持运行；托盘菜单里可以退出。");
        }
    }

    public void RestoreFromTray()
    {
        Dispatcher.UIThread.Post(() =>
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        });
    }

    public void ExitApplication()
    {
        _exiting = true;
        _tray?.Dispose();
        _tray = null;
        Close();

        if (Application.Current?.ApplicationLifetime is
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_exiting) return;

        if (_session.CloseToTray && _session.IsLoggedIn)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _exiting = true;
    }
}
