using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Lanhang.Core.Models;
using Lanhang.Linux.ViewModels;

namespace Lanhang.Linux.Views;

/// <summary>
/// 自建课程对话框：新建 + 查看/删除已添加。
/// 周次口径与学校课表一致（闭区间 + 单双周），渲染时由 DayCourses 统一合并。
/// </summary>
public partial class AddCourseDialog : Window
{
    private static readonly string[] DayNames =
        ["周一", "周二", "周三", "周四", "周五", "周六", "周日"];

    private static readonly string[] OddEvenNames = ["每周", "单周", "双周"];

    private readonly ScheduleViewModel _viewModel;
    private readonly ObservableCollection<string> _existing = [];
    private readonly List<string> _existingIds = [];

    public AddCourseDialog()
    {
        InitializeComponent();
        _viewModel = null!;
    }

    public AddCourseDialog(ScheduleViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;

        DayBox.ItemsSource = DayNames;
        DayBox.SelectedIndex = 0;
        OddEvenBox.ItemsSource = OddEvenNames;
        OddEvenBox.SelectedIndex = 0;

        ExistingList.ItemsSource = _existing;

        AddButton.Click += OnAdd;
        CancelButton.Click += (_, _) => Close(false);
        DeleteButton.Click += OnDelete;

        RefreshExisting();
    }

    private void RefreshExisting()
    {
        _existing.Clear();
        _existingIds.Clear();

        foreach (var course in _viewModel.LocalCourses)
        {
            _existingIds.Add(course.Id);
            var oddEven = course.OddEven switch
            {
                "odd" => "单周",
                "even" => "双周",
                _ => "每周",
            };
            var periods = course.Start == course.End
                ? $"{course.Start}"
                : $"{course.Start}-{course.End}";

            _existing.Add($"{course.Name} · {DayNames[Math.Clamp(course.DayIndex, 0, 6)]} " +
                          $"{periods} 节 · {course.WeekStart}-{course.WeekEnd} 周 {oddEven}" +
                          (string.IsNullOrWhiteSpace(course.Room) ? "" : $" · {course.Room}"));
        }

        DeleteButton.IsEnabled = _existing.Count > 0;
    }

    private void OnAdd(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim() ?? "";
        if (name.Length == 0)
        {
            NameBox.Watermark = "课程名称不能为空";
            return;
        }

        var start = (int)(StartBox.Value ?? 1);
        var end = (int)(EndBox.Value ?? 2);
        if (end < start) (start, end) = (end, start);

        var weekStart = (int)(WeekStartBox.Value ?? 1);
        var weekEnd = (int)(WeekEndBox.Value ?? 20);
        if (weekEnd < weekStart) (weekStart, weekEnd) = (weekEnd, weekStart);

        _viewModel.AddLocalCourse(new LocalCourse
        {
            Name = name,
            Teacher = TeacherBox.Text?.Trim() ?? "",
            Room = RoomBox.Text?.Trim() ?? "",
            DayIndex = Math.Clamp(DayBox.SelectedIndex, 0, 6),
            Start = Math.Clamp(start, 1, 12),
            End = Math.Clamp(end, 1, 12),
            WeekStart = Math.Max(1, weekStart),
            WeekEnd = Math.Max(1, weekEnd),
            OddEven = OddEvenBox.SelectedIndex switch { 1 => "odd", 2 => "even", _ => "" },
        });

        NameBox.Text = "";
        TeacherBox.Text = "";
        RoomBox.Text = "";
        RefreshExisting();
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        var index = ExistingList.SelectedIndex;
        if (index < 0 || index >= _existingIds.Count) return;

        _viewModel.RemoveLocalCourse(_existingIds[index]);
        RefreshExisting();
    }
}
