using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Lanhang.Linux.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Lanhang.Linux.Views;

public partial class SettingsPage : UserControl
{
    private readonly SettingsViewModel _viewModel;

    public SettingsPage()
    {
        InitializeComponent();

        _viewModel = App.Services.GetRequiredService<SettingsViewModel>();
        DataContext = _viewModel;

        _viewModel.SignedOut += OnSignedOut;
        Unloaded += (_, _) => _viewModel.SignedOut -= OnSignedOut;

        Loaded += (_, _) => _viewModel.Load();
    }

    private void OnLogoutClick(object? sender, RoutedEventArgs e)
    {
        _viewModel.SignOutCommand.Execute(null);
    }

    private void OnSignedOut(object? sender, EventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window)
        {
            window.OnSignedOut();
        }
    }
}
