using System;
using System.IO;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Services;

/// <summary>
/// 崩溃与未处理异常的落盘记录。
/// Linux 下如果启动阶段抛异常，进程会直接退出、什么也看不到，
/// 所以三条未处理异常路径都写进 <c>~/.local/share/LanhangLite/crash.log</c>。
/// </summary>
public static class CrashLog
{
    public static string FilePath => Path.Combine(StoragePaths.DefaultRoot(), "crash.log");

    public static void Write(string context, Exception? exception)
    {
        try
        {
            var directory = StoragePaths.DefaultRoot();
            Directory.CreateDirectory(directory);

            var text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}\n{exception}\n\n";
            File.AppendAllText(FilePath, text);
        }
        catch
        {
            // 记日志失败不能再抛，否则就成死循环了
        }
    }
}
