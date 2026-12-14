using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class MomentSearchDialog : Window
{
    private readonly MomentSearchViewModel _viewModel;

    public MomentSearchDialog()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<MomentSearchViewModel>();
        DataContext = _viewModel;
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _ = _viewModel.SearchCommand.ExecuteAsync(null);
        }
    }
}
