using Lanhang.Core;
using Lanhang.Core.Domain;
using Lanhang.Core.Repositories;
using Lanhang.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.SelfTest;

/// <summary>
/// 联网冒烟测试。
///
/// 三种用法：
///   dotnet run --project src/Lanhang.SelfTest              # 只测公开接口（不需要账号）
///   dotnet run ... -- --login                             # 读环境变量 LANHANG_USER / LANHANG_PASS 验证登录链路
///   dotnet run ... -- --moments                           # 用本机已保存的登录态验证工作圈
///
/// 账号密码只从环境变量读，不落盘、不回显。
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--media", StringComparison.OrdinalIgnoreCase)))
        {
            return MediaProbeAsync().GetAwaiter().GetResult();
        }

        if (args.Any(a => a.Equals("--moments", StringComparison.OrdinalIgnoreCase)))
        {
            return MomentsSmokeAsync().GetAwaiter().GetResult();
        }

        if (args.Any(a => a.Equals("--login", StringComparison.OrdinalIgnoreCase)))
        {
            return LoginSmokeAsync().GetAwaiter().GetResult();
        }

        return RunAsync().GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync()
    {
        Console.WriteLine("== 蓝航 Lite 联网冒烟测试 ==");
        Console.WriteLine();

        var root = Path.Combine(Path.GetTempPath(), "lanhang-smoke-" + Guid.NewGuid().ToString("N")[..6]);

        using var provider = new ServiceCollection()
            .AddLanhangCore(root)
            .BuildServiceProvider();

        var http = provider.GetRequiredService<LanhangHttp>();
        http.Log = line => Console.WriteLine($"   [http] {line}");

        var failed = 0;

        try
        {
            var config = await provider.GetRequiredService<RceApi>().ConfigurationAllAsync();

            Report(ref failed, config is not null, "GET /api/configuration/all");

            var key = config?.Features?.Security?.PasswordPublicKeyRsa;
            Report(ref failed, !string.IsNullOrEmpty(key), "下发 RSA 公钥",
                string.IsNullOrEmpty(key) ? null : $"{key[..16]}…");

            var workUrl = config?.Features?.Work?.Url;
            Report(ref failed, !string.IsNullOrEmpty(workUrl), "下发办事大厅地址", workUrl);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL  请求失败：{ex.GetType().Name}: {ex.Message}");
            Console.WriteLine("      先确认这台机器能访问 nginx-1.app.nchu.edu.cn（校内外均可）");
            failed++;
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }

        Console.WriteLine();
        Console.WriteLine(failed == 0 ? "联网检查通过。" : $"有 {failed} 项失败。");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>真实账号登录 → 拉当前周课表 → 拉学期与成绩。需要环境变量 LANHANG_USER / LANHANG_PASS。</summary>
    private static async Task<int> LoginSmokeAsync()
    {
        Console.WriteLine("== 登录链路冒烟 ==");
        Console.WriteLine();

        var user = Environment.GetEnvironmentVariable("LANHANG_USER");
        var pass = Environment.GetEnvironmentVariable("LANHANG_PASS");

        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(pass))
        {
            Console.WriteLine("FAIL  请先设置 LANHANG_USER 与 LANHANG_PASS 环境变量");
            return 1;
        }

        using var provider = new ServiceCollection().AddLanhangCore().BuildServiceProvider();

        var failed = 0;

        try
        {
            var auth = provider.GetRequiredService<AuthenticationService>();
            var error = await auth.SignInAsync(user, pass);

            if (error is not null)
            {
                Console.WriteLine($"FAIL  登录：{error}");
                return 1;
            }

            Report(ref failed, true, "登录成功");

            var session = provider.GetRequiredService<Session>();
            Report(ref failed, session.IsLoggedIn, "登录态落盘",
                string.IsNullOrEmpty(session.Name) ? null : session.Name);

            var alive = await auth.ProbeAsync();
            Report(ref failed, alive, "会话可用性探测（roster/current）");

            var repository = provider.GetRequiredService<ScheduleRepository>();
            var data = await repository.FetchAsync(null);
            Report(ref failed, data.WeekInfo is not null, "拉取当前周课表");

            if (data.WeekInfo is { } info)
            {
                Console.WriteLine($"       第 {info.CurrentWeekNumber} 周（{info.StartWeekNumber}-{info.EndWeekNumber}）");

                var week = provider.GetRequiredService<ScheduleWeek>()
                    .Current(info.CurrentWeekNumber, info.StartWeekNumber, info.EndWeekNumber);
                var days = Enumerable.Range(0, 7).Select(d => DayCourses.Of(data, d, week)).ToList();
                var total = days.Sum(d => d.Count);
                Report(ref failed, true, $"第 {week} 周课程块", $"{total} 节");

                for (var d = 0; d < 7; d++)
                {
                    foreach (var block in days[d])
                    {
                        Console.WriteLine($"       {DayCourses.DayName(d)} {block.Start}-{block.End}  {block.Name}  {block.Room}");
                    }
                }
            }

            var grades = provider.GetRequiredService<GradesRepository>();
            var terms = await grades.GetTermsAsync();
            Report(ref failed, terms.Count > 0, "学期列表", $"{terms.Count} 个");

            var current = terms.FirstOrDefault(t => t.IsCurrent) ?? terms.FirstOrDefault();
            if (current is not null)
            {
                var scores = await grades.GetScoresAsync(current.Id ?? "");
                Report(ref failed, true, $"{current.Name} 成绩", $"{scores.Count} 门");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL  {ex.GetType().Name}: {ex.Message}");
            failed++;
        }

        Console.WriteLine();
        Console.WriteLine(failed == 0 ? "登录链路正常。" : $"有 {failed} 项失败。");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>打印工作圈里实际拿到的图片 / 头像 URL，用于排查图片加载失败是地址问题还是网络权限问题。</summary>
    private static async Task<int> MediaProbeAsync()
    {
        using var provider = new ServiceCollection().AddLanhangCore().BuildServiceProvider();

        var session = provider.GetRequiredService<Session>();
        if (!session.IsLoggedIn)
        {
            Console.WriteLine("FAIL  未登录");
            return 1;
        }

        var rce = provider.GetRequiredService<RceApi>();
        var moments = provider.GetRequiredService<MomentsApi>();

        try
        {
            var self = await rce.StaffsBatchAsync([session.UserId]);
            if (self.Count > 0)
            {
                var staff = self[0];
                Console.WriteLine($"staffs/batch portrait_url      = {staff.PortraitUrl}");
                Console.WriteLine($"staffs/batch portrait_big_url  = {staff.PortraitBigUrl}");
            }

            var ids = await moments.GetTimeLineAsync(null);
            if (ids.Count > 0)
            {
                var feeds = await moments.GetFeedsAsync(ids);
                var withMedia = feeds.FirstOrDefault(f => !string.IsNullOrWhiteSpace(f.Content));
                if (withMedia is not null)
                {
                    var text = withMedia.Content!.Replace("\n", " ");
                    Console.WriteLine($"feed content 示例 = {(text.Length > 300 ? text[..300] : text)}");
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL  {ex.GetType().Name}: {ex.Message}");
            return 1;
        }

        return 0;
    }

    private static async Task<int> MomentsSmokeAsync()
    {
        Console.WriteLine("== 工作圈链路冒烟（使用本机真实登录态）==");
        Console.WriteLine();

        using var provider = new ServiceCollection().AddLanhangCore().BuildServiceProvider();

        var session = provider.GetRequiredService<Session>();
        if (!session.IsLoggedIn)
        {
            Console.WriteLine("FAIL  未登录：请先运行 --login 或在应用里登录一次");
            return 1;
        }

        Console.WriteLine($"账号：{session.Name}（{session.Username}）");

        var moments = provider.GetRequiredService<MomentsApi>();
        var failed = 0;

        try
        {
            var authToken = await moments.EnsureAuthorizedAsync();
            Console.WriteLine($"PASS  鉴权 authorization（{authToken.Length} 字符）");

            var ids = await moments.GetTimeLineAsync(null);
            Console.WriteLine($"PASS  timeline：{ids.Count} 条 feed_id");
            if (ids.Count == 0)
            {
                Console.WriteLine("      时间线为空（不是错误，可能确实没人发动态）");
                return 0;
            }

            var feeds = await moments.GetFeedsAsync(ids);
            Console.WriteLine($"PASS  feed/batch：{feeds.Count} 条正文");

            foreach (var feed in feeds.Take(3))
            {
                var text = feed.Content?.Replace("\n", " ") ?? "";
                if (text.Length > 60) text = text[..60] + "…";
                var likes = feed.Likes?.Count ?? 0;
                var comments = feed.Comments?.Count ?? 0;
                Console.WriteLine($"      · {feed.UserId}  赞{likes} 评{comments}  {text}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL  {ex.GetType().Name}: {ex.Message}");
            failed++;
        }

        Console.WriteLine();
        Console.WriteLine(failed == 0 ? "工作圈链路正常。" : "工作圈链路有失败项。");
        return failed == 0 ? 0 : 1;
    }

    private static void Report(ref int failed, bool ok, string name, string? detail = null)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail is null ? "" : $"  —  {detail}")}");
        if (!ok) failed++;
    }
}
