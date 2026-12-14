using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class MomentProfileDialog : Window
{
    private readonly MomentProfileViewModel _viewModel;
    private readonly string _userId;

    public MomentProfileDialog()
        : this("")
    {
    }

    public MomentProfileDialog(string userId)
    {
        _userId = userId;

        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<MomentProfileViewModel>();
        DataContext = _viewModel;

        Opened += async (_, _) => await _viewModel.LoadAsync(_userId);
    }
}
