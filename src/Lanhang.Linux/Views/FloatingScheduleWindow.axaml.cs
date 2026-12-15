using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Lanhang.Core.Domain;
using Lanhang.Core.Models;
using Lanhang.Core.Repositories;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Views;

/// <summary>
/// 桌面悬浮课表：无边框、置顶、可拖动的小窗。
///
/// 两种状态：
/// - 紧凑（默认）：只显示下一节课，并提示「双击展开全天课程」；
/// - 展开：显示目标日的全部课程，双击收起。
///
/// 目标日：今天有课看今天；今天无课自动看明天（跨周时读该周缓存）。
/// 位置只在拖动结束后写回 Session，避免每帧写盘。
/// </summary>
public partial class FloatingScheduleWindow : Window
{
    private readonly Session _session;
    private readonly ScheduleWeek _week;
    private readonly LocalCourseStore _localCourses;
    private readonly ScheduleRepository _repository;

    private ScheduleData? _data;
    private bool _expanded;
    private bool _restoring;

    public FloatingScheduleWindow()
    {
        InitializeComponent();
        _session = null!;
        _week = null!;
        _localCourses = null!;
        _repository = null!;
    }

    public FloatingScheduleWindow(Session session, ScheduleWeek week,
        LocalCourseStore localCourses, ScheduleRepository repository)
    {
        InitializeComponent();
        _session = session;
        _week = week;
        _localCourses = localCourses;
        _repository = repository;

        CloseButton.Click += (_, _) => HideFloating();
        PositionChanged += OnPositionChanged;
        DoubleTapped += (_, _) => ToggleExpanded();
    }

    public void ShowFloating()
    {
        RestorePosition();
        Show();
        Render();
    }

    public void HideFloating()
    {
        // 只隐藏，不改设置：开关状态由设置页与 Session 统一维护
        Hide();
    }

    public void UpdateSchedule(ScheduleData data)
    {
        _data = data;
        Render();
    }

    // ------------------------------------------------------------- 展开 / 收起

    private void ToggleExpanded()
    {
        _expanded = !_expanded;

        CompactPanel.IsVisible = !_expanded;
        ExpandedPanel.IsVisible = _expanded;
        HintText.Text = _expanded ? "双击收起" : "双击展开全天课程";

        Render();
    }

    // ------------------------------------------------------------- 渲染

    private void Render()
    {
        var data = _data ?? _repository.TryLoadCached(null);
        if (data?.WeekInfo is not { } info)
        {
            TitleText.Text = "课表未加载";
            StageText.Text = "";
            NextName.Text = "登录并加载课表后显示";
            NextDetail.Text = "";
            CourseList.ItemsSource = Array.Empty<object>();
            return;
        }

        var now = DateTime.Now;
        var todayWeek = _week.RawWeekOf(now, info.CurrentWeekNumber,
            info.StartWeekNumber, info.EndWeekNumber);

        var todayIndex = ((int)now.DayOfWeek + 6) % 7;
        var today = todayWeek is { } tw ? BlocksOf(data, todayIndex, tw) : [];

        // 今天有课且还有没上完的 → 今天；今天没课或已全部上完 → 明天
        // （晚上最后一节下课后就不该再顶着今天过期的课了）
        var nowMinute = MinuteOfDay();
        var dayFinished = today.Count > 0 && !today.Any(b => EndsAtOrAfter(b, nowMinute));
        var isTomorrow = today.Count == 0 || dayFinished;
        var dayIndex = todayIndex;
        var week = todayWeek;
        var source = data;

        if (isTomorrow)
        {
            var tomorrow = now.AddDays(1);
            week = _week.RawWeekOf(tomorrow, info.CurrentWeekNumber,
                info.StartWeekNumber, info.EndWeekNumber);
            dayIndex = ((int)tomorrow.DayOfWeek + 6) % 7;

            if (week is { } nextWeek && nextWeek != todayWeek)
            {
                source = _repository.TryLoadCached(nextWeek) ?? data;
            }
        }

        TitleText.Text = week is { } w ? $"第 {w} 周" : "课表未加载";

        var blocks = week is { } validWeek ? BlocksOf(source, dayIndex, validWeek) : [];

        // 状态行顺带给出当天的课程节数：显示明天时提示「明天共几节」
        var count = blocks.Count;
        StageText.Text = count == 0
            ? (isTomorrow
                ? (dayFinished ? "今天已上完 · 明天没有课" : "今天没有课 · 明天也没有课")
                : "今天没有课")
            : isTomorrow
                ? (dayFinished ? $"明天 · 共 {count} 节课 · 今天已上完" : $"明天 · 共 {count} 节课 · 今天没课")
                : $"今天 · 共 {count} 节课";

        RenderCompact(blocks, isTomorrow);
        RenderExpanded(blocks, isTomorrow);
    }

    private IReadOnlyList<Block> BlocksOf(ScheduleData data, int dayIndex, int week)
    {
        var locals = _localCourses.BlocksFor(week);
        return DayCourses.Of(data, dayIndex, week, locals);
    }

    private void RenderCompact(IReadOnlyList<Block> blocks, bool isTomorrow)
    {
        if (blocks.Count == 0)
        {
            NextName.Text = isTomorrow ? "明天也没有课" : "今天没有课";
            NextDetail.Text = "";
            return;
        }

        // 紧凑态只显示「下一节」：今天取还没结束的第一节，明天直接取第一节
        var block = isTomorrow
            ? blocks[0]
            : blocks.FirstOrDefault(b => EndsAtOrAfter(b, MinuteOfDay())) ?? blocks[^1];

        NextName.Text = block.Name;
        NextDetail.Text = $"{PeriodClock.RangeText(block.Start, block.End)}" +
                          (string.IsNullOrWhiteSpace(block.Room) ? "" : $" · {block.Room}") +
                          (isTomorrow ? " · 明天" : "");
    }

    private void RenderExpanded(IReadOnlyList<Block> blocks, bool isTomorrow)
    {
        if (blocks.Count == 0)
        {
            CourseList.ItemsSource = new[] { new FloatingItem("", isTomorrow ? "明天没有课" : "今天没有课", "") };
            return;
        }

        CourseList.ItemsSource = blocks
            .Select(b => new FloatingItem(
                $"{b.Start}-{b.End}",
                b.Name,
                string.Join(" · ", new[] { b.Room, b.Teacher }.Where(s => !string.IsNullOrWhiteSpace(s)))))
            .ToList();
    }

    /// <summary>当天分钟数（0-1439）</summary>
    private static int MinuteOfDay()
    {
        var now = DateTime.Now;
        return now.Hour * 60 + now.Minute;
    }

    /// <summary>
    /// 这一块是否还没上完（下课钟点不早于当前时刻）。
    /// 必须比钟点，不能比节次号：晚上 22:28 时「当前节次」会算出 12，
    /// 而当天最后一块若是 9-10 节（20:40 下课），比节次号会误判成还没结束。
    /// </summary>
    private static bool EndsAtOrAfter(Block block, int nowMinute) =>
        PeriodClock.EndMinute(block.End) >= nowMinute;

    private sealed record FloatingItem(string Period, string Name, string Detail);

    // ------------------------------------------------------------- 拖动 / 位置

    private void OnDragAreaPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_restoring) return;

        _session.FloatingLeft = e.Point.X;
        _session.FloatingTop = e.Point.Y;
    }

    private void RestorePosition()
    {
        var screens = Screens;
        if (screens.Primary is not { } screen) return;

        var area = screen.WorkingArea;
        var width = (int)Bounds.Width;
        var height = (int)Bounds.Height;

        var left = _session.FloatingLeft;
        var top = _session.FloatingTop;

        if (left < 0 || top < 0 || !area.Contains(new PixelPoint(left, top)))
        {
            left = area.Right - Math.Max(width, 320) - 24;
            top = area.Bottom - Math.Max(height, 200) - 24;
        }

        _restoring = true;
        Position = new PixelPoint(left, top);
        _restoring = false;
    }
}
