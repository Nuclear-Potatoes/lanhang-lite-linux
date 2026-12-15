using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lanhang.Linux.Services;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class MomentsPage : UserControl
{
    private readonly MomentsViewModel _viewModel;

    public MomentsPage()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<MomentsViewModel>();
        DataContext = _viewModel;

        Loaded += async (_, _) =>
        {
            if (_viewModel.Feeds.Count == 0) await _viewModel.LoadFirstPageAsync();
        };

        this.FindControl<ScrollViewer>("FeedScroll")!.ScrollChanged += OnScrollChanged;
    }

    private async void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer scroll) return;
        if (scroll.Offset.Y + scroll.Viewport.Height < scroll.Extent.Height - 240) return;

        await _viewModel.LoadMoreIfNeededAsync();
    }

    /// <summary>双击配图看大图：带上这条动态的全部图片，支持左右翻页</summary>
    private void OnMediaDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { Tag: string url } control || string.IsNullOrWhiteSpace(url)) return;
        e.Handled = true;

        try
        {
            // 最近的 ItemsControl 是配图列表，它的 DataContext 就是这条动态
            var feed = control.FindAncestorOfType<ItemsControl>()?.DataContext as MomentFeedItem;
            var urls = feed?.MediaUrls;
            var index = urls is null ? 0 : Math.Max(0, urls.ToList().IndexOf(url));

            urls ??= [url];

            var viewer = new ImageViewerWindow(urls, index);
            if (TopLevel.GetTopLevel(this) is Window owner) viewer.Show(owner);
            else viewer.Show();
        }
        catch (Exception ex)
        {
            CrashLog.Write("MomentsPage.OpenImage", ex);
        }
    }

    private MomentFeedItem? Find(string? feedId) =>
        feedId is null ? null : _viewModel.Feeds.FirstOrDefault(f => f.FeedId == feedId);

    private void OnLikeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id } && Find(id) is { } item)
        {
            _viewModel.ToggleLikeCommand.Execute(item);
        }
    }

    private async void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id } && Find(id) is { } item)
        {
            await _viewModel.DeletePostCommand.ExecuteAsync(item);
        }
    }

    private async void OnCommentClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id } || Find(id) is not { } item) return;

        var window = await PromptWindow.CreateAsync(this, $"评论 · {item.Author.Name}", "说点什么…");
        if (window is null || string.IsNullOrWhiteSpace(window.Result)) return;

        await _viewModel.AddCommentCommand.ExecuteAsync(
            new MomentsViewModel.AddCommentRequest(id, window.Result.Trim()));
    }

    private async void OnPublishClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new PublishMomentDialog();
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var published = await dialog.ShowDialog<bool>(owner);
        if (published) await _viewModel.LoadFirstPageAsync();
    }

    private async void OnSearchClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await new MomentSearchDialog().ShowDialog(owner);
        }
    }

    private async void OnFilterClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await new MomentsFilterDialog().ShowDialog(owner);
            await _viewModel.LoadFirstPageAsync();
        }
    }

    private async void OnMessagesClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await new MomentMessagesDialog().ShowDialog(owner);
        }
    }

    private async void OnProfileClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await new MomentProfileDialog(_viewModel.SelfUserId).ShowDialog(owner);
        }
    }
}
