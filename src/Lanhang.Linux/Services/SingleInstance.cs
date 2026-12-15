using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Services;

/// <summary>
/// 单实例控制。
///
/// 托盘常驻时用户从启动器再点一次图标，不应该再起一个进程（第二个实例会和第一个抢托盘、
/// 抢数据目录），而应该把已有的窗口唤回前台。
///
/// 判定用独占文件锁（Linux 上落到 flock，跨进程可靠；命名 Mutex 在部分环境下
/// createdNew 判断并不可靠，实测第二个进程仍会当成首实例）；
/// 唤回通过 Unix 域套接字发一个 "show"。
/// </summary>
public static class SingleInstance
{
    private static FileStream? _lock;

    private static string Root => StoragePaths.DefaultRoot();

    private static string LockPath => Path.Combine(Root, "instance.lock");

    private static string SocketPath => Path.Combine(Root, "instance.sock");

    /// <summary>当前进程是否是首实例；返回 false 时调用方应唤回已有实例并退出</summary>
    public static bool Claim()
    {
        try
        {
            _lock = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite,
                FileShare.None, 1);
            return true;
        }
        catch (IOException)
        {
            // 文件被另一个进程持有：已有实例在跑
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>请已有实例显示主窗口；返回 false 表示它还没开始监听（例如刚启动）</summary>
    public static bool SignalShow()
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(SocketPath));
            socket.Send(Encoding.UTF8.GetBytes("show"));
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>首实例在窗口就绪后开始监听唤回请求</summary>
    public static void ListenForShow(Action onShow)
    {
        Task.Run(() =>
        {
            Socket? listener = null;
            try
            {
                if (File.Exists(SocketPath)) File.Delete(SocketPath);

                listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
                listener.Listen(8);

                while (true)
                {
                    using var client = listener.Accept();
                    client.Receive(new byte[16]);
                    onShow();
                }
            }
            catch (Exception ex)
            {
                CrashLog.Write("SingleInstance.ListenForShow", ex);
            }
            finally
            {
                listener?.Dispose();
            }
        });
    }
}
