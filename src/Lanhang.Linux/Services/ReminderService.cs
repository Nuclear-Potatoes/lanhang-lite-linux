using System;
using Avalonia.Threading;
using Lanhang.Core.Domain;
using Lanhang.Core.Models;
using Lanhang.Core.Repositories;
using Lanhang.Core.Services;

namespace Lanhang.Linux.Services;

/// <summary>
/// 课前提醒：常驻进程每 20 秒轮询一次今天的课。
///
/// 两条沿用原实现的规则：
/// 1. 睡眠唤醒后只补 5 分钟内的触发点，更早的算错过（补发一堆早八提醒只会更烦）；
/// 2. 假期用 <see cref="ScheduleWeek.RawWeekOf"/>（不钳制），学期外直接不响。
/// </summary>
public sealed class ReminderService
{
    private readonly Session _session;
    private readonly ScheduleRepository _repository;
    private readonly ScheduleWeek _week;
    private readonly NotificationService _notify;
    private readonly LocalCourseStore _localCourses;
    private readonly DispatcherTimer _timer;

    private ScheduleData? _data;

    public ReminderService(Session session, ScheduleRepository repository, ScheduleWeek week,
        NotificationService notify, LocalCourseStore localCourses)
    {
        _session = session;
        _repository = repository;
        _week = week;
        _notify = notify;
        _localCourses = localCourses;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timer.Tick += (_, _) => Check();
    }

    /// <summary>课表刷新后由 ViewModel 推过来，避免每次轮询都读盘</summary>
    public void UpdateSchedule(ScheduleData data) => _data = data;

    public void ApplyEnabledState()
    {
        if (_session.ReminderEnabled && _session.IsLoggedIn)
        {
            Start();
        }
        else
        {
            Stop();
        }
    }

    public void Start()
    {
        if (!_timer.IsEnabled) _timer.Start();
    }

    public void Stop() => _timer.Stop();

    private void Check()
    {
        if (!_session.IsLoggedIn || !_session.ReminderEnabled) return;

        var data = _data ?? _repository.TryLoadCached(null);
        if (data?.WeekInfo is not { } info) return;

        var now = DateTime.Now;
        var startWeek = info.StartWeekNumber;
        var endWeek = info.EndWeekNumber;

        // 学期外返回 null → 整个假期不排提醒
        var week = _week.RawWeekOf(now, info.CurrentWeekNumber, startWeek, endWeek);
        if (week is null) return;

        var dayIndex = ((int)now.DayOfWeek + 6) % 7;
        // 自建课程同样进提醒：用户自己排的课也应该上课前响
        var blocks = DayCourses.Of(data, dayIndex, week.Value, _localCourses.BlocksFor(week.Value));
        if (blocks.Count == 0) return;

        var lead = Math.Clamp(_session.ReminderLeadMinutes, 0, 30);

        foreach (var block in blocks)
        {
            var start = PeriodClock.Start(block.Start);
            if (start is null) continue;

            var trigger = now.Date + start.Value.ToTimeSpan() - TimeSpan.FromMinutes(lead);
            var elapsed = now - trigger;

            if (elapsed < TimeSpan.Zero || elapsed > TimeSpan.FromMinutes(5)) continue;

            var key = $"{now:yyyyMMdd}|{block.Name}|{block.Start}";
            if (_session.WasReminderFired(key)) continue;
            _session.MarkReminderFired(key);

            var when = lead > 0 ? $"还有 {lead} 分钟上课" : "现在上课";
            var room = string.IsNullOrWhiteSpace(block.Room) ? "" : $" · {block.Room}";
            _notify.Show($"{when}：{block.Name}", $"{PeriodClock.StartText(block.Start)}{room}");
        }
    }
}
