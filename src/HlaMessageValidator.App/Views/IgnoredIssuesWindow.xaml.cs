using System.Windows;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.App.ViewModels;

namespace HlaMessageValidator.App.Views;

/// <summary>Lists what is ignored on the Checking screen, and lets the user stop it.</summary>
public partial class IgnoredIssuesWindow : Window {
    private IgnoredIssuesWindow() {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Shows the ignored issues of <paramref name="checking"/> until the user closes the window.</summary>
    public static void Show(CheckingViewModel checking) =>
        new IgnoredIssuesWindow { DataContext = checking, Owner = Application.Current.MainWindow }.ShowDialog();
}
