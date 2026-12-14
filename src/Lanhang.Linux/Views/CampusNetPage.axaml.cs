using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class CampusNetPage : UserControl
{
    private readonly CampusNetViewModel _viewModel;

    public CampusNetPage()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<CampusNetViewModel>();
        DataContext = _viewModel;

        var passwordBox = this.FindControl<TextBox>("PasswordBox")!;
        passwordBox.TextChanged += (_, _) => _viewModel.Password = passwordBox.Text ?? "";

        // 已保存的密码回填（ViewModel 构造时从 CredentialStore 取）
        passwordBox.Text = _viewModel.Password;

        Loaded += async (_, _) =>
        {
            if (string.IsNullOrEmpty(_viewModel.StatusDetail) || _viewModel.StatusTitle == "尚未检测")
            {
                await _viewModel.RefreshCommand.ExecuteAsync(null);
            }
        };
    }

    private void OnConnectClick(object? sender, RoutedEventArgs e)
    {
        _ = _viewModel.ConnectCommand.ExecuteAsync(null);
    }
}
