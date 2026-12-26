using System.Windows;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.Views;

/// <summary>Asks what to ignore, and why.</summary>
public partial class IgnoreWindow : Window {
    private IgnoreWindow() {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Asks, and returns the rule to add; null when the user cancels.</summary>
    /// <param name="message">The message that has the error.</param>
    /// <param name="finding">The error.</param>
    public static IgnoredIssue? Ask(FederationMessage message, MessageFinding finding) {
        IgnoredIssue issue = IgnoredIssue.For(message, finding);
        IgnoredIssue anyValue = issue with { Value = null };
        var window = new IgnoreWindow { Owner = Application.Current.MainWindow };

        // Only a value the FOM doesn't list leaves something to choose.
        bool hasChoice = issue != anyValue;
        window.Choices.Visibility = hasChoice ? Visibility.Visible : Visibility.Collapsed;
        window.OnlyChoice.Visibility = hasChoice ? Visibility.Collapsed : Visibility.Visible;
        window.OnlyChoice.Text = window.ThisValueText.Text = issue.Describe();
        window.AnyValueText.Text = anyValue.Describe();
        System.Windows.Automation.AutomationProperties.SetName(window.ThisValue, window.ThisValueText.Text);
        System.Windows.Automation.AutomationProperties.SetName(window.AnyValue, window.AnyValueText.Text);
        if (window.ShowDialog() != true) {
            return null;
        }

        return (window.AnyValue.IsChecked == true ? anyValue : issue) with { Note = window.Note.Text.Trim(), AddedAt = DateTimeOffset.Now };
    }

    private void OnIgnore(object sender, RoutedEventArgs e) => DialogResult = true;
}
