using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class LoginPage : UserControl
{
    private readonly LoginViewModel _viewModel;

    public LoginPage()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<LoginViewModel>();
        DataContext = _viewModel;

        // 密码不进绑定：由 View 在提交前把明文塞进 ViewModel（与 Windows 版一致），
        // 这样也避开了 PasswordChar 控件在某些输入法下的绑定同步问题。
        PasswordBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Submit();
        };

        AccountBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) PasswordBox.Focus();
        };

        _viewModel.SignedIn += OnSignedIn;
        Unloaded += (_, _) => _viewModel.SignedIn -= OnSignedIn;
    }

    private void OnLoginClick(object? sender, RoutedEventArgs e) => Submit();

    private void Submit()
    {
        _viewModel.Account = AccountBox.Text?.Trim() ?? "";
        _viewModel.Password = PasswordBox.Text ?? "";
        _ = _viewModel.SignInCommand.ExecuteAsync(null);
    }

    private void OnSignedIn(object? sender, EventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window)
        {
            window.OnSignedIn();
        }
    }
}
