using System;
using System.IO;
using System.Threading.Tasks;
using SkiaSharp;

namespace Lanhang.Linux.Helpers;

/// <summary>
/// 图片压缩（Linux 版，替代 WinRT BitmapEncoder）。
///
/// 走 SkiaSharp：先按 EXIF 旋转摆正，再把最长边限制到 2048px，
/// 最后编码成 JPEG。返回压缩后的字节数，供调用方判断是否超过服务端上限。
/// </summary>
public static class ImageCompressor
{
    private const int MaxEdge = 2048;

    public static Task<long> CompressToJpegAsync(string sourcePath, string targetPath, float quality)
    {
        return Task.Run(() =>
        {
            using var input = File.OpenRead(sourcePath);
            using var codec = SKCodec.Create(input)
                              ?? throw new InvalidOperationException("无法解码这张图片");

            var origin = codec.EncodedOrigin;
            var info = codec.Info;

            var scale = Math.Min(1.0, (double)MaxEdge / Math.Max(info.Width, info.Height));
            var targetWidth = Math.Max(1, (int)Math.Round(info.Width * scale));
            var targetHeight = Math.Max(1, (int)Math.Round(info.Height * scale));

            using var decoded = SKBitmap.Decode(codec, new SKImageInfo(targetWidth, targetHeight))
                                ?? throw new InvalidOperationException("图片解码失败");

            using var rotated = ApplyOrigin(decoded, origin);
            using var image = SKImage.FromBitmap(rotated);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, (int)Math.Clamp(quality * 100, 1, 100))
                             ?? throw new InvalidOperationException("图片编码失败");

            using (var output = File.Create(targetPath))
            {
                data.SaveTo(output);
            }

            return new FileInfo(targetPath).Length;
        });
    }

    /// <summary>按 EXIF Orientation 把照片摆正（手机竖拍常见 6 / 8 两种）</summary>
    private static SKBitmap ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return source.Copy();

        var width = source.Width;
        var height = source.Height;
        var swapped = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

        var target = new SKBitmap(swapped ? height : width, swapped ? width : height);
        using var canvas = new SKCanvas(target);

        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, width / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, width / 2f, height / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, 0, height / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(target.Width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(target.Width, target.Height);
                canvas.RotateDegrees(-90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, target.Height);
                canvas.RotateDegrees(-90);
                break;
        }

        canvas.DrawBitmap(source, 0, 0);
        canvas.Flush();
        return target;
    }
}
