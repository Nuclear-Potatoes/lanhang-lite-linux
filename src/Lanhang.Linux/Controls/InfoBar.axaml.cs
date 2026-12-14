using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace Lanhang.Linux.Controls;

public enum InfoBarSeverity
{
    Error,
    Warning,
    Success,
    Informational,
}

/// <summary>
/// 轻量 InfoBar：替代 WinUI 的 InfoBar（Avalonia 没有内置）。
/// 只负责「一条带图标与标题的提示条」，显隐由 IsOpen 控制。
/// </summary>
public partial class InfoBar : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<InfoBar, string?>(nameof(Title));

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<InfoBar, string?>(nameof(Message));

    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<InfoBar, bool>(nameof(IsOpen), defaultValue: false);

    public static readonly StyledProperty<InfoBarSeverity> SeverityProperty =
        AvaloniaProperty.Register<InfoBar, InfoBarSeverity>(nameof(Severity), InfoBarSeverity.Error);

    public InfoBar()
    {
        AvaloniaXamlLoader.Load(this);
        UpdateState();
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public InfoBarSeverity Severity
    {
        get => GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsOpenProperty || change.Property == SeverityProperty ||
            change.Property == TitleProperty || change.Property == MessageProperty)
        {
            UpdateState();
        }
    }

    private void UpdateState()
    {
        IsVisible = IsOpen;

        if (this.FindControl<TextBlock>("TitleText") is { } title) title.Text = Title;
        if (this.FindControl<TextBlock>("MessageText") is { } message) message.Text = Message;
        if (this.FindControl<TextBlock>("IconText") is { } icon)
        {
            icon.Text = Severity switch
            {
                InfoBarSeverity.Success => "✓",
                InfoBarSeverity.Warning => "!",
                InfoBarSeverity.Informational => "i",
                _ => "✕",
            };
        }

        if (this.FindControl<Border>("Root") is { } root)
        {
            var key = Severity switch
            {
                InfoBarSeverity.Warning => "InfoBarWarningBackground",
                InfoBarSeverity.Success => "InfoBarSuccessBackground",
                InfoBarSeverity.Informational => "SubtleFillBrush",
                _ => "InfoBarErrorBackground",
            };

            if (this.TryFindResource(key, out var brush) && brush is IBrush typed)
            {
                root.Background = typed;
            }
        }
    }
}
