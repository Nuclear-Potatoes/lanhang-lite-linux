using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;

namespace Lanhang.Linux.Views;

/// <summary>
/// 工作圈配图的大图查看：黑底、按原图比例铺满可用区域，Esc 或右上角关闭。
/// </summary>
public partial class ImageViewerWindow : Window
{
    public ImageViewerWindow()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
    }

    public ImageViewerWindow(Bitmap bitmap) : this()
    {
        PreviewImage.Source = bitmap;
        Title = $"{bitmap.PixelSize.Width} × {bitmap.PixelSize.Height}";
        FitToImage(bitmap);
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

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;

        Close();
        e.Handled = true;
    }
}
