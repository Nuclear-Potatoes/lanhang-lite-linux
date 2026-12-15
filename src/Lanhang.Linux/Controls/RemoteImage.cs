using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Lanhang.Linux.Services;

namespace Lanhang.Linux.Controls;

/// <summary>
/// 网络图片（头像 / 动态配图）。Avalonia 的 Image 只认 IImage，
/// 这里补上「给一个 URL、异步下载并缓存」的能力。
/// 同一 URL 全进程只下载一次；下载失败保留占位，不抛到界面。
/// </summary>
public class RemoteImage : Image
{
    private static readonly HttpClient Http = CreateClient();

    private static readonly ConcurrentDictionary<string, Bitmap> Cache = new();

    private string _currentUrl = "";

    public static readonly StyledProperty<string?> SourceUrlProperty =
        AvaloniaProperty.Register<RemoteImage, string?>(nameof(SourceUrl));

    static RemoteImage()
    {
        SourceUrlProperty.Changed.AddClassHandler<RemoteImage>((control, args) =>
            control.OnUrlChanged(args.NewValue as string));
    }

    public string? SourceUrl
    {
        get => GetValue(SourceUrlProperty);
        set => SetValue(SourceUrlProperty, value);
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            // 校内图片服务用自签证书（nginx-1.app.nchu.edu.cn:1446），
            // 默认校验会让所有动态配图静默失败；只对校内域名放宽。
            ServerCertificateCustomValidationCallback = (request, _, _, errors) =>
            {
                var host = request.RequestUri?.Host ?? "";
                return errors == System.Net.Security.SslPolicyErrors.None
                       || host.EndsWith("nchu.edu.cn", StringComparison.OrdinalIgnoreCase);
            },
            AutomaticDecompression = DecompressionMethods.All,
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 Chrome/120 Safari/537.36");
        return client;
    }

    private void OnUrlChanged(string? url)
    {
        _currentUrl = url ?? "";
        Source = null;

        if (string.IsNullOrWhiteSpace(url)) return;

        if (Cache.TryGetValue(url, out var cached))
        {
            Source = cached;
            return;
        }

        _ = LoadAsync(url);
    }

    private async Task LoadAsync(string url)
    {
        try
        {
            var bitmap = await GetBitmapAsync(url);
            if (bitmap is null) return;

            // 赋值必须回到 UI 线程；期间控件也可能已经换了 URL
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_currentUrl == url) Source = bitmap;
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[image] 加载失败 {url}：{ex.GetType().Name} {ex.Message}");
            CrashLog.Write("RemoteImage", ex);
        }
    }

    /// <summary>
    /// 取图（优先用缓存）。大图查看器复用它，避免同一张图再下一遍。
    /// </summary>
    public static async Task<Bitmap?> GetBitmapAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (Cache.TryGetValue(url, out var cached)) return cached;

        Bitmap? bitmap;

        // 本地文件（发布页的预览图）直接读盘
        if (File.Exists(url))
        {
            bitmap = await Dispatcher.UIThread.InvokeAsync(() => new Bitmap(url));
        }
        else
        {
            using var response = await Http.GetAsync(url).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Console.Error.WriteLine($"[image] {(int)response.StatusCode} {url}");
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes.Length == 0) return null;

            bitmap = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                using var stream = new MemoryStream(bytes);
                return new Bitmap(stream);
            });
        }

        if (bitmap is not null) Cache[url] = bitmap;
        return bitmap;
    }
}
