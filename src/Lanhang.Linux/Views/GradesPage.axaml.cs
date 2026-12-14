using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class GradesPage : UserControl
{
    private readonly GradesViewModel _viewModel;

    public GradesPage()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<GradesViewModel>();
        DataContext = _viewModel;

        Loaded += async (_, _) => await _viewModel.InitializeAsync();
    }
}
