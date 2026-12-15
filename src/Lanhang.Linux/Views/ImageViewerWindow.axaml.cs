using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Lanhang.Linux.Controls;

namespace Lanhang.Linux.Views;

/// <summary>
/// 工作圈配图的大图查看：黑底、按原图比例铺满，可左右翻页。
///
/// 同一动态的多张图放在一起，翻到边界时给出「已经到第一页 / 最后一页」的提示。
/// Esc 关闭，← → 翻页。
/// </summary>
public partial class ImageViewerWindow : Window
{
    private IReadOnlyList<string> _urls = Array.Empty<string>();
    private int _index;
    private bool _sized;
    private DispatcherTimer? _hintTimer;

    public ImageViewerWindow()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
    }

    public ImageViewerWindow(IReadOnlyList<string> urls, int index) : this()
    {
        _urls = urls;
        _index = Math.Clamp(index, 0, Math.Max(0, urls.Count - 1));

        // 只有一张图时不显示翻页控件
        var multiple = urls.Count > 1;
        PrevButton.IsVisible = multiple;
        NextButton.IsVisible = multiple;
        Counter.IsVisible = multiple;

        LoadCurrent();
    }

    private async void LoadCurrent()
    {
        if (_urls.Count == 0) return;

        Bitmap? bitmap;
        try
        {
            bitmap = await RemoteImage.GetBitmapAsync(_urls[_index]);
        }
        catch
        {
            bitmap = null;
        }

        if (bitmap is null)
        {
            ShowHint("图片加载失败");
            return;
        }

        PreviewImage.Source = bitmap;
        Title = $"{bitmap.PixelSize.Width} × {bitmap.PixelSize.Height}";
        Counter.Text = $"{_index + 1} / {_urls.Count}";

        // 只在首次按图片比例定窗口大小：翻页时尺寸不来回跳
        if (_sized) return;

        _sized = true;
        FitToImage(bitmap);
    }

    private void Go(int delta)
    {
        var next = _index + delta;

        if (next < 0)
        {
            ShowHint("已经到第一页");
            return;
        }

        if (next >= _urls.Count)
        {
            ShowHint("已经到最后一页");
            return;
        }

        _index = next;
        LoadCurrent();
    }

    private void ShowHint(string text)
    {
        HintText.Text = text;
        HintPanel.IsVisible = true;

        _hintTimer?.Stop();
        _hintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
        _hintTimer.Tick += (_, _) =>
        {
            HintPanel.IsVisible = false;
            _hintTimer?.Stop();
        };
        _hintTimer.Start();
    }

    /// <summary>窗口按图片比例取尺寸，避免竖图被拉成一个大横窗</summary>
    private void FitToImage(Bitmap bitmap)
    {
        var screen = Screens.Primary;
        if (screen is null) return;

        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var availableWidth = screen.WorkingArea.Width / scale * 0.9;
        var availableHeight = screen.WorkingArea.Height / scale * 0.9;

        var imageWidth = bitmap.PixelSize.Width / scale;
        var imageHeight = bitmap.PixelSize.Height / scale;

        var ratio = Math.Min(1.0, Math.Min(availableWidth / imageWidth, availableHeight / imageHeight));
        Width = Math.Max(320, imageWidth * ratio + 24);
        Height = Math.Max(240, imageHeight * ratio + 24);
    }

    private void OnPrevClick(object? sender, RoutedEventArgs e) => Go(-1);

    private void OnNextClick(object? sender, RoutedEventArgs e) => Go(1);

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.Left:
            case Key.PageUp:
                Go(-1);
                e.Handled = true;
                break;
            case Key.Right:
            case Key.PageDown:
                Go(1);
                e.Handled = true;
                break;
        }
    }
}
