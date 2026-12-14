using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Lanhang.Linux.Views;

/// <summary>
/// 通用单行输入对话框（评论、关键词等）。用代码构建，避免为三行 UI 再建一套 XAML。
/// </summary>
public sealed class PromptWindow : Window
{
    public string Result { get; private set; } = "";

    private PromptWindow(string title, string placeholder)
    {
        Title = title;
        Width = 420;
        Height = 190;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var input = new TextBox
        {
            Watermark = placeholder,
            AcceptsReturn = false,
            Margin = new Thickness(0, 8),
        };

        var ok = new Button { Content = "确定", Classes = { "accent" }, MinWidth = 72 };
        var cancel = new Button { Content = "取消", MinWidth = 72 };

        ok.Click += (_, _) =>
        {
            Result = input.Text?.Trim() ?? "";
            Close(true);
        };
        cancel.Click += (_, _) => Close(false);

        Content = new StackPanel
        {
            Margin = new Thickness(20, 16),
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold },
                input,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 8, 0, 0),
                    Children = { ok, cancel },
                },
            },
        };

        Opened += (_, _) => input.Focus();
    }

    public static async Task<PromptWindow?> CreateAsync(Control anchor, string title, string placeholder)
    {
        if (TopLevel.GetTopLevel(anchor) is not Window owner) return null;

        var window = new PromptWindow(title, placeholder);
        var confirmed = await window.ShowDialog<bool>(owner);
        return confirmed ? window : null;
    }
}
