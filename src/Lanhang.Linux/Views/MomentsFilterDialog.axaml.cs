using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class MomentsFilterDialog : Window
{
    private readonly MomentsFilterViewModel _viewModel;

    public MomentsFilterDialog()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<MomentsFilterViewModel>();
        DataContext = _viewModel;

        _viewModel.Load();
    }

    private void OnRemoveKeywordClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string keyword })
        {
            _viewModel.RemoveKeywordCommand.Execute(keyword);
        }
    }

    private void OnUnblockClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: BlockedPersonItem person })
        {
            _viewModel.UnblockCommand.Execute(person);
        }
    }
}
