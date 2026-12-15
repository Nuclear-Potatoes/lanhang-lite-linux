using System;
using Avalonia;
using Avalonia.X11;
using Lanhang.Linux.Services;

namespace Lanhang.Linux;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            CrashLog.Write("Program.Main", ex);
            throw;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // WM_CLASS 与桌面项文件名（lanhang-lite.desktop）保持一致：
            // GNOME 等桌面按 desktop 文件名当 app-id 匹配窗口，不设置会显示成通用图标、
            // dock 上也不会和固定图标合并
            .With(new X11PlatformOptions { WmClass = "lanhang-lite" })
            .WithInterFont()
            .LogToTrace();
}
