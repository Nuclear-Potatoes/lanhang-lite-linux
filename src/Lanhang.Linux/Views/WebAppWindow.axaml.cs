using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Lanhang.Linux.Services;

namespace Lanhang.Linux.Views;

/// <summary>
/// 独立网页窗口：办事大厅与赣青二课各一个实例。
///
/// 网页由系统 WebKitGTK 渲染（WebKitEmbeddedView 把 GTK 窗口嵌进本窗口的 BrowserHost），
/// 不随包带浏览器内核；cookie 由 WebKitGTK 自己持久化，首次打开可能需要在该窗口里登录一次。
/// </summary>
public partial class WebAppWindow : Window
{
    private string _url = "";
    private WebKitEmbeddedView? _browser;

    public WebAppWindow()
    {
        InitializeComponent();

        // 必须在窗口平台句柄被销毁前拆掉 GTK 子窗口，否则 X 会报 BadWindow
        Closing += (_, _) => DisposeBrowser();

        Closed += (_, _) =>
        {
            _url = "";
            DisposeBrowser();
        };
    }

    private void DisposeBrowser()
    {
        _browser?.Dispose();
        _browser = null;
    }

    public void Open(string title, string url, string? userAgent = null)
    {
        Title = title;
        TitleText.Text = title;
        _url = url;

        ApplyDefaultSize();
        Show();
        Activate();

        // 网页控件要等窗口真正上屏、拿到 X11 句柄后才能挂进去
        if (_browser is null)
        {
            _browser = new WebKitEmbeddedView(this, BrowserHost);
            if (!string.IsNullOrEmpty(userAgent)) _browser.SetUserAgent(userAgent);
            _browser.NavigationStateChanged = (back, forward) =>
            {
                BackButton.IsEnabled = back;
                ForwardButton.IsEnabled = forward;
            };
        }

        _browser.Navigate(url);
    }

    /// <summary>
    /// 默认尺寸对齐 Windows 端：手机视口 420×860 放大到约 1.25 倍，
    /// 再按工作区裁剪，保证在 1080p 屏幕上整页都放得下。
    /// </summary>
    private void ApplyDefaultSize()
    {
        var work = Screens.Primary?.WorkingArea;
        if (work is null) return;

        var scale = Screens.Primary?.Scaling ?? 1.0;
        var available = work.Value.Width / scale;
        var availableHeight = work.Value.Height / scale;

        Width = Math.Min(525, Math.Max(360, available - 80));
        Height = Math.Min(1075, Math.Max(480, availableHeight * 0.92));
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => _browser?.GoBack();

    private void OnForwardClick(object? sender, RoutedEventArgs e) => _browser?.GoForward();

    /// <summary>页面地址晚到（例如办事大厅的网关预检）时换地址，窗口已在屏幕上</summary>
    public void Navigate(string url)
    {
        if (_browser is null) return;

        _url = url;
        _browser.Navigate(url);
    }

    private void OnReloadClick(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_url)) _browser?.Navigate(_url);
    }

    private void OnOpenExternalClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_url)) return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "xdg-open",
                Arguments = _url,
                UseShellExecute = false,
            });
        }
        catch (Exception ex)
        {
            CrashLog.Write("WebAppWindow.OpenExternal", ex);
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
