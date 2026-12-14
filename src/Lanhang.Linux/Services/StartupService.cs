using System;
using System.IO;

namespace Lanhang.Linux.Services;

/// <summary>
/// 开机自启（Linux 版）：写 XDG autostart 的 <c>~/.config/autostart/lanhang-lite.desktop</c>。
/// 不需要 root，删除文件即取消；比 Windows 的 Run 键更好排查。
/// </summary>
public static class StartupService
{
    private const string FileName = "lanhang-lite.desktop";

    private static string DesktopFile =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config", "autostart", FileName);

    public static string? CurrentExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Lanhang.Linux");

    public static bool IsEnabled()
    {
        try
        {
            return File.Exists(DesktopFile);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>@return 是否成功（目录不可写时不要静默当成功）</summary>
    public static bool Apply(bool enabled)
    {
        try
        {
            var path = DesktopFile;
            if (!enabled)
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var exe = CurrentExecutablePath ?? "";
            var content =
                "[Desktop Entry]\n" +
                "Type=Application\n" +
                "Name=蓝航 Lite\n" +
                "Comment=南昌航空大学第三方客户端\n" +
                $"Exec=\"{exe}\" --tray\n" +
                "Terminal=false\n" +
                "X-GNOME-Autostart-enabled=true\n";

            File.WriteAllText(path, content);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[startup] 写 autostart 失败：{ex.Message}");
            return false;
        }
    }
}
