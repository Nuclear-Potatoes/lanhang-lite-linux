using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using GtkWindow = Gtk.Window;
using GtkWebView = WebKit.WebView;

namespace Lanhang.Linux.Services;

/// <summary>
/// 把系统 WebKitGTK 的网页窗口嵌进 Avalonia 窗口的指定区域。
///
/// 为什么不用 WebView.Avalonia：它的 Linux 后端在本机只画出黑块（GTK 窗口从未真正
/// 挂到 Avalonia 窗口里，网页进程也拿不到主循环）。这里直接用 GtkSharp + WebKitGTK
/// 建窗口，再用 X11 的 XReparentWindow 把 GTK 窗口重挂成 Avalonia 窗口的子窗口，
/// 几何位置在 UI 线程的定时器里跟着占位控件走。
///
/// 注意：GTK 不是线程安全的。所有 GTK 调用与主循环泵都发生在 Avalonia 的 UI 线程，
/// 用 DispatcherTimer 周期性跑 MainContext.Iterate，避免和 Avalonia 抢线程。
/// </summary>
public sealed class WebKitEmbeddedView : IDisposable
{
    private static bool _gtkInitialized;

    private readonly Window _owner;
    private readonly Control _placeholder;
    private readonly DispatcherTimer _pump;

    private GtkWindow? _gtkWindow;
    private GtkWebView? _view;
    private string? _pendingUrl;
    private string? _userAgent;

    private IntPtr _xDisplay;
    private IntPtr _childXid;
    private bool _embedded;
    private bool _navigated;
    private int _lastX = -1, _lastY = -1, _lastW = -1, _lastH = -1;
    private bool _disposed;

    public WebKitEmbeddedView(Window owner, Control placeholder)
    {
        _owner = owner;
        _placeholder = placeholder;

        _pump = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Background, (_, _) => Tick());
        _pump.Start();

        CreateWebView();
    }

    /// <summary>
    /// 手机端页面的基准视口宽度（CSS 像素），与 Windows 端一致：
    /// 页面固定按 420 宽布局，窗口变宽时整体等比放大（而不是重排成桌面版）。
    /// </summary>
    private const double BaseViewportWidth = 420;

    /// <summary>页面固定视口高度（CSS 像素），同样对齐 Windows 端</summary>
    public const double BaseViewportHeight = 860;

    /// <summary>前进/后退可用状态变化（参数：可后退, 可前进）</summary>
    public Action<bool, bool>? NavigationStateChanged { get; set; }

    public bool CanGoBack => _view is not null && webkit_web_view_can_go_back(_view.Handle);

    public bool CanGoForward => _view is not null && webkit_web_view_can_go_forward(_view.Handle);

    public void GoBack()
    {
        if (_view is not null && webkit_web_view_can_go_back(_view.Handle)) _view.GoBack();
    }

    public void GoForward()
    {
        if (_view is not null && webkit_web_view_can_go_forward(_view.Handle)) _view.GoForward();
    }

    public void Navigate(string url)
    {
        _pendingUrl = url;

        // 首次导航要等几何对齐（先设缩放再加载），否则页面按桌面宽度排好版，
        // 之后改缩放不会重排，看起来就像没有缩放
        if (_view is not null && _navigated) _view.LoadUri(url);
    }

    public void Reload() => _view?.Reload();

    /// <summary>
    /// 伪装 UA：办事大厅的网关只认官方客户端，桌面浏览器 UA 会被当成「非客户端」。
    /// 需要在第一次导航前设置。
    /// </summary>
    public void SetUserAgent(string userAgent) => _userAgent = userAgent;

    // ------------------------------------------------------------ GTK 侧

    private void CreateWebView()
    {
        try
        {
            if (!_gtkInitialized)
            {
                Gtk.Application.Init();

                // GTK 在 gtk_init 里装了「任何 X 错误都 abort」的处理函数。
                // 网页窗口会被重挂、销毁，X 错误几乎不可能完全避免（例如父窗口先没了），
                // 这里换成忽略错误的处理函数，否则进程会被直接 abort。
                XSetErrorHandler(IgnoreXErrors);

                _gtkInitialized = true;
            }

            _gtkWindow = new GtkWindow(Gtk.WindowType.Toplevel)
            {
                Decorated = false,
                // 必须允许缩放：不可缩放的窗口里 GTK 会把尺寸锁在控件自然尺寸（200×700），
                // 外面用 XMoveResizeWindow 改了也会被 GTK 下次 configure 改回去
                Resizable = true,
                SkipTaskbarHint = true,
                SkipPagerHint = true,
                TypeHint = Gdk.WindowTypeHint.Utility,
            };

            _view = new GtkWebView { Hexpand = true, Vexpand = true };
            _view.LoadChanged += (_, _) =>
                NavigationStateChanged?.Invoke(webkit_web_view_can_go_back(_view.Handle),
                                               webkit_web_view_can_go_forward(_view.Handle));

            _gtkWindow.Add(_view);
            _gtkWindow.Realize();

            _xDisplay = GdkX11Display();
            _childXid = gdk_x11_window_get_xid(_gtkWindow.Window.Handle);
        }
        catch (Exception ex)
        {
            CrashLog.Write("WebKitEmbeddedView.Create", ex);
        }
    }

    /// <summary>每 10ms：先跑一轮 GTK 主循环（网页绘制、网络都靠它），再对齐几何</summary>
    private void Tick()
    {
        if (_disposed) return;

        try
        {
            g_main_context_iteration(GLib.MainContext.Default.Handle, false);
            SyncGeometry();
        }
        catch (Exception ex)
        {
            _pump.Stop();
            CrashLog.Write("WebKitEmbeddedView.Tick", ex);
        }
    }

    /// <summary>把网页窗口放进 Avalonia 窗口里，尺寸位置跟着占位控件走</summary>
    private void SyncGeometry()
    {
        if (_gtkWindow is null || _gtkWindow.Window is null || _childXid == IntPtr.Zero) return;
        if (!_owner.IsVisible) return;

        var host = _owner.TryGetPlatformHandle();
        if (host is null || host.Handle == IntPtr.Zero) return;

        var scale = _owner.RenderScaling;
        var origin = _placeholder.TranslatePoint(default, _owner);
        if (origin is null) return;

        var bounds = _placeholder.Bounds;
        if (bounds.Width <= 1 || bounds.Height <= 1) return;

        var x = (int)Math.Round(origin.Value.X * scale);
        var y = (int)Math.Round(origin.Value.Y * scale);
        var w = Math.Max(1, (int)Math.Round(bounds.Width * scale));
        var h = Math.Max(1, (int)Math.Round(bounds.Height * scale));

        if (!_embedded)
        {
            // 先在 GTK 层把尺寸请求定下来，重挂之后再走 X11，两边尺寸才不会再打架
            _gtkWindow.SetSizeRequest(w, h);

            XReparentWindow(_xDisplay, _childXid, host.Handle, x, y);
            XMoveResizeWindow(_xDisplay, _childXid, x, y, (uint)w, (uint)h);
            _gtkWindow.ShowAll();
            _gtkWindow.Present();
            XRaiseWindow(_xDisplay, _childXid);
            XFlush(_xDisplay);
            _embedded = true;
        }
        else if (x != _lastX || y != _lastY || w != _lastW || h != _lastH)
        {
            _gtkWindow.SetSizeRequest(w, h);
            XMoveResizeWindow(_xDisplay, _childXid, x, y, (uint)w, (uint)h);
            XRaiseWindow(_xDisplay, _childXid);
            XFlush(_xDisplay);
        }

        // GTK 有时仍会把窗口改回自己的请求尺寸，这里兜一层：以占位控件的尺寸为准
        if (_gtkWindow.Window is { } gdkWindow && (gdkWindow.Width != w || gdkWindow.Height != h))
        {
            XMoveResizeWindow(_xDisplay, _childXid, x, y, (uint)w, (uint)h);
            XFlush(_xDisplay);
        }

        _lastX = x;
        _lastY = y;
        _lastW = w;
        _lastH = h;

        // 网页按手机视口（420×860）整体缩放：取宽、高两个方向里更小的那个比例，
        // 保证整页都落在窗口内；窗口放大/缩小时逐帧重算，等于实时调整分辨率。
        // 托管封装的 ZoomLevel 在本机不生效，直接调 WebKitGTK 的 C 接口。
        // 上限取 Windows 端的默认 1.25：再大就比桌面客户端还夸张了
        var zoom = Math.Clamp(Math.Min(w / BaseViewportWidth, h / BaseViewportHeight), 0.5, 1.25);
        if (_view is not null)
        {
            var native = _view.Handle;
            if (native != IntPtr.Zero && Math.Abs(webkit_web_view_get_zoom_level(native) - zoom) > 0.001)
            {
                webkit_web_view_set_zoom_level(native, zoom);
            }

            if (!_navigated && _pendingUrl is not null)
            {
                if (!string.IsNullOrEmpty(_userAgent) && native != IntPtr.Zero)
                {
                    var settings = webkit_web_view_get_settings(native);
                    if (settings != IntPtr.Zero) webkit_settings_set_user_agent(settings, _userAgent);
                }

                _view.LoadUri(_pendingUrl);

                _navigated = true;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _pump.Stop();

        try
        {
            _gtkWindow?.Destroy();
        }
        catch (Exception ex)
        {
            CrashLog.Write("WebKitEmbeddedView.Dispose", ex);
        }

        _gtkWindow = null;
        _view = null;
    }

    // ------------------------------------------------------------ 原生互操作

    [DllImport("libgdk-3.so.0")]
    private static extern IntPtr gdk_x11_window_get_xid(IntPtr window);

    [DllImport("libgdk-3.so.0")]
    private static extern IntPtr gdk_x11_display_get_xdisplay(IntPtr display);

    [DllImport("libglib-2.0.so.0")]
    private static extern int g_main_context_iteration(IntPtr context, bool mayBlock);

    [DllImport("libwebkit2gtk-4.0.so.37")]
    private static extern void webkit_web_view_set_zoom_level(IntPtr webView, double zoom);

    [DllImport("libwebkit2gtk-4.0.so.37")]
    private static extern double webkit_web_view_get_zoom_level(IntPtr webView);

    [DllImport("libwebkit2gtk-4.0.so.37")]
    private static extern IntPtr webkit_web_view_get_settings(IntPtr webView);

    [DllImport("libwebkit2gtk-4.0.so.37")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool webkit_web_view_can_go_back(IntPtr webView);

    [DllImport("libwebkit2gtk-4.0.so.37")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool webkit_web_view_can_go_forward(IntPtr webView);

    [DllImport("libwebkit2gtk-4.0.so.37")]
    private static extern void webkit_settings_set_user_agent(IntPtr settings, string userAgent);

    [DllImport("libX11.so.6")]
    private static extern int XReparentWindow(IntPtr display, IntPtr window, IntPtr parent, int x, int y);

    [DllImport("libX11.so.6")]
    private static extern int XMoveResizeWindow(IntPtr display, IntPtr window, int x, int y, uint width, uint height);

    [DllImport("libX11.so.6")]
    private static extern int XRaiseWindow(IntPtr display, IntPtr window);

    [DllImport("libX11.so.6")]
    private static extern int XFlush(IntPtr display);

    private delegate int XErrorHandler(IntPtr display, IntPtr errorEvent);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XSetErrorHandler(XErrorHandler handler);

    /// <summary>忽略 X 协议错误：默认处理函数会直接 abort 进程</summary>
    private static readonly XErrorHandler IgnoreXErrors = (_, _) => 0;

    private static IntPtr GdkX11Display()
    {
        var display = Gdk.Display.Default;
        return display is null ? IntPtr.Zero : gdk_x11_display_get_xdisplay(display.Handle);
    }
}
