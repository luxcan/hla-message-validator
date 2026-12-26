using System.Windows;
using HlaMessageValidator.App.Infrastructure;

namespace HlaMessageValidator.App.Views;

/// <summary>Asks before something that can't simply be undone.</summary>
public partial class ConfirmWindow : Window {
    private ConfirmWindow() {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Asks, and returns true when the user confirms.</summary>
    /// <param name="title">The question, in a few words.</param>
    /// <param name="message">What will happen.</param>
    /// <param name="action">The confirming button's text.</param>
    /// <param name="isDestructive">Whether something is lost. Cancel then answers the Enter key.</param>
    public static bool Ask(string title, string message, string action, bool isDestructive = false) {
        var window = new ConfirmWindow { Title = title, Owner = Application.Current.MainWindow };
        window.Message.Text = message;
        window.ConfirmButton.Content = action;
        window.ConfirmButton.IsDefault = !isDestructive;
        if (isDestructive) {
            window.ConfirmButton.SetResourceReference(BackgroundProperty, "ResultBad");
            window.ConfirmButton.SetResourceReference(BorderBrushProperty, "ResultBad");
        }

        return window.ShowDialog() == true;
    }

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
