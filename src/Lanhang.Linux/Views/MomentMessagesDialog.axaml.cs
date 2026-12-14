using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class MomentMessagesDialog : Window
{
    private readonly MomentMessagesViewModel _viewModel;

    public MomentMessagesDialog()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<MomentMessagesViewModel>();
        DataContext = _viewModel;

        Opened += async (_, _) => await _viewModel.LoadAsync();
    }
}
