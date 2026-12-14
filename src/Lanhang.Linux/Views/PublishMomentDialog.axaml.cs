using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class PublishMomentDialog : Window
{
    private readonly PublishMomentViewModel _viewModel;

    public PublishMomentDialog()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<PublishMomentViewModel>();
        DataContext = _viewModel;

        _viewModel.Reset();
        _viewModel.Published += OnPublished;
        Closed += (_, _) => _viewModel.Published -= OnPublished;
    }

    private void OnPublished(object? sender, string feedId) => Close(true);

    private async void OnAddImagesClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择图片",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("图片")
                {
                    Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp", "*.gif"],
                },
            ],
        });

        var paths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrEmpty(p))
            .Cast<string>()
            .ToList();

        if (paths.Count > 0) await _viewModel.AddFilesAsync(paths);
    }

    private void OnRemoveImageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PublishImage image })
        {
            _viewModel.RemoveImageCommand.Execute(image);
        }
    }
}
