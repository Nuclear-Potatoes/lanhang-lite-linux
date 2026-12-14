using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Lanhang.Core.Services;
using Lanhang.Linux.Helpers;
using Lanhang.Linux.Services;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class SchedulePage : UserControl
{
    private readonly ScheduleViewModel _viewModel;
    private readonly ReminderService _reminder;

    public SchedulePage()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<ScheduleViewModel>();
        _reminder = App.Services.GetRequiredService<ReminderService>();
        DataContext = _viewModel;

        _viewModel.GridInvalidated += (_, _) => RenderGrid();

        // 窗口尺寸变化时按可用空间重新拉伸列宽/行高（与上游一致的「撑满」行为）
        var scroll = this.FindControl<ScrollViewer>("GridScroll");
        if (scroll is not null)
        {
            scroll.SizeChanged += (_, _) => RenderGrid();
        }

        Loaded += async (_, _) =>
        {
            await _viewModel.InitializeAsync();
            if (_viewModel.Data is { } data)
            {
                _reminder.UpdateSchedule(data);
                App.Services.GetRequiredService<FloatingScheduleService>().UpdateSchedule(data);
            }
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F5) _ = _viewModel.RefreshCommand.ExecuteAsync(null);
        };
    }

    private void RenderGrid()
    {
        var host = this.FindControl<Grid>("GridHost");
        if (host is null) return;

        var scroll = this.FindControl<ScrollViewer>("GridScroll");
        var width = scroll?.Bounds.Width ?? 0;
        var height = scroll?.Bounds.Height ?? 0;

        ScheduleGridRenderer.Render(host, _viewModel.Days, Math.Max(0, width - 24), Math.Max(0, height));
    }

    private void OnAddCourseClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new AddCourseDialog(_viewModel);

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            _ = dialog.ShowDialog<bool?>(owner);
        }
        else
        {
            dialog.Show();
        }
    }

    private async void OnExportIcsClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            await ExportAsync("ics", "日历文件", "ics", "text/calendar",
                ctx => ScheduleExporter.BuildIcs(ctx));
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("导出失败", ex.Message);
        }
    }

    private async void OnExportCsvClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            await ExportAsync("csv", "表格文件", "csv", "text/csv",
                ctx => ScheduleExporter.BuildCsv(ctx));
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("导出失败", ex.Message);
        }
    }

    private async Task ExportAsync(
        string extension, string typeName, string pattern, string mime,
        Func<ScheduleExporter.Context, string> build)
    {
        var ctx = _viewModel.BuildExportContext();
        if (ctx is null)
        {
            await ShowMessageAsync("暂时无法导出", "课表还没有加载完成，或缺少第 1 周的日期锚点。请先刷新课表再试。");
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null) return;

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"导出{typeName}",
            SuggestedFileName = $"蓝航课表-{DateTime.Now:yyyyMMdd}",
            DefaultExtension = extension,
            FileTypeChoices =
            [
                new FilePickerFileType(typeName) { Patterns = [$"*.{pattern}"], MimeTypes = [mime] },
            ],
        });

        if (file is null) return;

        var text = build(ctx);

        // CSV 带 BOM，Excel 才认中文；ICS 用纯 UTF-8 即可
        var encoding = extension == "csv" ? new UTF8Encoding(true) : new UTF8Encoding(false);

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, encoding);
        await writer.WriteAsync(text);
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var dialog = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };

        var text = new TextBlock
        {
            Text = message,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(20, 20, 20, 8),
        };

        var ok = new Button { Content = "知道了", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
        ok.Click += (_, _) => dialog.Close();

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(text);
        panel.Children.Add(ok);
        panel.Margin = new Avalonia.Thickness(0, 0, 20, 16);

        dialog.Content = panel;
        await dialog.ShowDialog(owner);
    }
}
