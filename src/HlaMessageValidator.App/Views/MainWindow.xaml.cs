using System.ComponentModel;
using System.Windows;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.App.ViewModels;

namespace HlaMessageValidator.App.Views;

/// <summary>The app's window: the top bar and the open screen.</summary>
public partial class MainWindow : Window {
    private bool _hasLeft;

    public MainWindow() {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Leaves the federation before closing, so that the RTI isn't left with a dead federate.</summary>
    protected override async void OnClosing(CancelEventArgs e) {
        base.OnClosing(e);
        if (_hasLeft || DataContext is not MainViewModel { Session: not null } viewModel) {
            return;
        }

        e.Cancel = true;
        IsEnabled = false;
        await viewModel.ShutDownAsync();
        _hasLeft = true;
        Close();
    }
}
