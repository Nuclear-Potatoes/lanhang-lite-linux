using System;
using System.Diagnostics;
using System.IO;

namespace Lanhang.Linux.Services;

/// <summary>
/// 桌面通知（Linux 版）：走 freedesktop 的 <c>notify-send</c>，GNOME / KDE / XFCE 都认。
/// 系统没装 libnotify 时退回写 crash 日志目录下的 notify.log，不让提醒静默消失。
/// </summary>
public sealed class NotificationService
{
    private readonly string _logPath;

    public NotificationService()
    {
        _logPath = Path.Combine(Lanhang.Core.Services.StoragePaths.DefaultRoot(), "notify.log");
    }

    private static string? IconPath
    {
        get
        {
            var candidate = Path.Combine(AppContext.BaseDirectory, "Assets", "app-64.png");
            return File.Exists(candidate) ? candidate : null;
        }
    }

    /// <summary>接口与原实现保持一致；notify-send 不需要注册</summary>
    public bool TryRegister() => true;

    public void Show(string title, string body)
    {
        try
        {
            var start = new ProcessStartInfo("notify-send")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("-a");
            start.ArgumentList.Add("蓝航 Lite");
            start.ArgumentList.Add("-t");
            start.ArgumentList.Add("8000");
            if (IconPath is { } icon)
            {
                start.ArgumentList.Add("-i");
                start.ArgumentList.Add(icon);
            }
            start.ArgumentList.Add(title);
            start.ArgumentList.Add(body);

            using var process = Process.Start(start);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[notify] notify-send 不可用：{ex.Message}");
            AppendFallbackLog(title, body, ex.Message);
        }
    }

    private void AppendFallbackLog(string title, string body, string reason)
    {
        try
        {
            var directory = Path.GetDirectoryName(_logPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.AppendAllText(_logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {title} | {body} | {reason}\n");
        }
        catch
        {
            // 提醒失败不能再抛
        }
    }
}
