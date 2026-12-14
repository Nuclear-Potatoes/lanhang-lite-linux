using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Lanhang.Core.Domain;

namespace Lanhang.Linux.Helpers;

/// <summary>
/// 把「每天有哪些课」画成 7×12 网格（Avalonia 版）。
///
/// 与原 WinUI 实现同一套几何：左侧 60px 节次列 + 7 个 146px 天列，
/// 表头 34px、每节 46px；连堂块用 RowSpan 覆盖多行。每门课是真正的 Button，
/// 悬停、焦点、Tab 可达全部由控件模板自带。
/// </summary>
public static class ScheduleGridRenderer
{
    public const double TimeColumnWidth = 60;
    public const double DayColumnWidth = 146;
    public const double MinDayColumnWidth = 110;
    public const double MaxDayColumnWidth = 240;
    public const double HeaderHeight = 34;
    public const double PeriodRowHeight = 46;
    public const double MinPeriodRowHeight = 40;
    public const double MaxPeriodRowHeight = 96;

    /// <summary>8 个中等明度色相，亮/暗主题下都能压在卡片底上读得清</summary>
    private static readonly Color[] CourseColors =
    [
        Color.FromArgb(255, 0x2B, 0x7A, 0xB8),
        Color.FromArgb(255, 0x2E, 0x8B, 0x74),
        Color.FromArgb(255, 0xC2, 0x61, 0x2F),
        Color.FromArgb(255, 0x6B, 0x5A, 0xA6),
        Color.FromArgb(255, 0xB8, 0x47, 0x7E),
        Color.FromArgb(255, 0xB0, 0x80, 0x20),
        Color.FromArgb(255, 0x4F, 0x8A, 0x3A),
        Color.FromArgb(255, 0xB0, 0x4A, 0x4A),
    ];

    /// <param name="availableWidth">可用宽度；0 表示未知，用兜底列宽</param>
    /// <param name="availableHeight">可用高度；0 表示未知，用兜底行高</param>
    public static void Render(Grid host, IReadOnlyList<IReadOnlyList<Block>> days,
        double availableWidth = 0, double availableHeight = 0)
    {
        host.Children.Clear();
        host.ColumnDefinitions.Clear();
        host.RowDefinitions.Clear();

        var dayWidth = StretchDayWidth(availableWidth);
        var rowHeight = StretchRowHeight(availableHeight);

        host.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(TimeColumnWidth)));
        for (var i = 0; i < 7; i++)
        {
            host.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(dayWidth)));
        }

        host.RowDefinitions.Add(new RowDefinition(new GridLength(HeaderHeight)));
        for (var i = 0; i < PeriodClock.Count; i++)
        {
            host.RowDefinitions.Add(new RowDefinition(new GridLength(rowHeight)));
        }

        var today = TodayIndex();

        AddDayHeaders(host, today);
        AddTodayTint(host, today);
        AddTimeColumn(host);
        AddGridLines(host);
        AddCourses(host, days);
    }

    private static int TodayIndex() => ((int)DateTime.Now.DayOfWeek + 6) % 7;

    /// <summary>7 列平分可用宽度（窗口变大时撑满），太窄时保持最小列宽并横向滚动</summary>
    private static double StretchDayWidth(double availableWidth)
    {
        if (availableWidth <= 0) return DayColumnWidth;
        var stretched = (availableWidth - TimeColumnWidth) / 7.0;
        return Math.Clamp(stretched, MinDayColumnWidth, MaxDayColumnWidth);
    }

    /// <summary>12 节平分可用高度（窗口变高时撑满），太矮时保持最小行高并纵向滚动</summary>
    private static double StretchRowHeight(double availableHeight)
    {
        if (availableHeight <= 0) return PeriodRowHeight;
        var stretched = (availableHeight - HeaderHeight) / PeriodClock.Count;
        return Math.Clamp(stretched, MinPeriodRowHeight, MaxPeriodRowHeight);
    }

    private static IBrush Brush(Control host, string key, IBrush fallback) =>
        host.TryFindResource(key, out var value) && value is IBrush brush ? brush : fallback;

    private static void AddDayHeaders(Grid host, int today)
    {
        for (var d = 0; d < 7; d++)
        {
            var label = new TextBlock
            {
                Text = DayCourses.DayName(d),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
                FontWeight = d == today ? FontWeight.SemiBold : FontWeight.Normal,
                Foreground = d == today
                    ? Brush(host, "TextControlForeground", Brushes.Black)
                    : Brush(host, "SecondaryTextBrush", Brushes.Gray),
            };
            Grid.SetColumn(label, d + 1);
            Grid.SetRow(label, 0);
            host.Children.Add(label);
        }
    }

    private static void AddTodayTint(Grid host, int today)
    {
        var tint = new Border
        {
            Background = Brush(host, "SubtleFillBrush", Brushes.Transparent),
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(2),
        };
        Grid.SetColumn(tint, today + 1);
        Grid.SetRow(tint, 1);
        Grid.SetRowSpan(tint, PeriodClock.Count);
        host.Children.Add(tint);
    }

    private static void AddTimeColumn(Grid host)
    {
        var secondary = Brush(host, "SecondaryTextBrush", Brushes.Gray);

        for (var p = 0; p < PeriodClock.Count; p++)
        {
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 1,
            };
            stack.Children.Add(new TextBlock
            {
                Text = (p + 1).ToString("00"),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            stack.Children.Add(new TextBlock
            {
                Text = PeriodClock.StartText(p + 1) ?? "",
                FontSize = 10,
                Foreground = secondary,
                HorizontalAlignment = HorizontalAlignment.Center,
            });

            Grid.SetColumn(stack, 0);
            Grid.SetRow(stack, p + 1);
            host.Children.Add(stack);
        }
    }

    private static void AddGridLines(Grid host)
    {
        var lineBrush = Brush(host, "DividerBrush", Brushes.LightGray);

        for (var r = 1; r <= PeriodClock.Count; r++)
        {
            var line = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = lineBrush,
                Opacity = 0.7,
            };
            Grid.SetRow(line, r);
            Grid.SetColumn(line, 0);
            Grid.SetColumnSpan(line, 8);
            host.Children.Add(line);
        }

        for (var c = 1; c < 7; c++)
        {
            var line = new Border
            {
                Width = 1,
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = lineBrush,
                Opacity = 0.7,
            };
            Grid.SetColumn(line, c);
            Grid.SetRow(line, 0);
            Grid.SetRowSpan(line, PeriodClock.Count + 1);
            host.Children.Add(line);
        }
    }

    private static void AddCourses(Grid host, IReadOnlyList<IReadOnlyList<Block>> days)
    {
        for (var day = 0; day < days.Count; day++)
        {
            foreach (var block in days[day])
            {
                var button = new Button
                {
                    Classes = { "course" },
                    Margin = new Thickness(3, 2, 3, 2),
                    Content = BuildCourseContent(host, block),
                };

                AutomationProperties.SetName(button,
                    $"{block.Name}，{DayCourses.DayName(day)} 第 {block.Start} 至 {block.End} 节" +
                    (string.IsNullOrEmpty(block.Room) ? "" : $"，{block.Room}"));

                ToolTip.SetTip(button, BuildTooltip(block, day));

                Grid.SetColumn(button, day + 1);
                Grid.SetRow(button, block.Start);
                Grid.SetRowSpan(button, Math.Max(1, block.End - block.Start + 1));
                host.Children.Add(button);
            }
        }
    }

    private static string BuildTooltip(Block block, int day)
    {
        var parts = new List<string>
        {
            block.Name,
            $"{DayCourses.DayName(day)} {PeriodClock.RangeText(block.Start, block.End)}",
        };
        if (!string.IsNullOrEmpty(block.Room)) parts.Add(block.Room);
        if (!string.IsNullOrEmpty(block.Teacher)) parts.Add(block.Teacher);
        return string.Join("\n", parts);
    }

    /// <summary>左侧 5px 课程色条 + 课程名 + 教室</summary>
    private static Control BuildCourseContent(Grid host, Block block)
    {
        var root = new Grid
        {
            // 色条列给 7px、左边留 2px 空隙，实际可见 5px；
            // 原先是 3px 列扣掉 2px 只剩 1px，看起来只有一根发丝线
            ColumnDefinitions = new ColumnDefinitions("7,*"),
        };

        var bar = new Border
        {
            Background = new SolidColorBrush(ColorFor(block.Name)),
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(2, 4, 0, 4),
        };
        Grid.SetColumn(bar, 0);
        root.Children.Add(bar);

        var text = new StackPanel
        {
            Margin = new Thickness(8, 5, 6, 5),
            Spacing = 2,
        };
        text.Children.Add(new TextBlock
        {
            Text = block.Name,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        });
        if (!string.IsNullOrWhiteSpace(block.Room))
        {
            text.Children.Add(new TextBlock
            {
                Text = block.Room,
                FontSize = 10,
                Foreground = Brush(host, "SecondaryTextBrush", Brushes.Gray),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }

        Grid.SetColumn(text, 1);
        root.Children.Add(text);

        return root;
    }

    /// <summary>课程配色按课名哈希：同一门课在两端颜色一致（Android 侧也是这个规则）</summary>
    private static Color ColorFor(string name)
    {
        var hash = 0;
        foreach (var ch in name) hash = (hash * 31 + ch) & 0x7FFFFFFF;
        return CourseColors[hash % CourseColors.Length];
    }
}
