using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HlaMessageValidator.App.ViewModels;

namespace HlaMessageValidator.App.Views;

/// <summary>A table of runs, as on Connections and on Past runs.</summary>
public partial class RunsTable : UserControl {
    public static readonly DependencyProperty RunsProperty = DependencyProperty.Register(nameof(Runs), typeof(IEnumerable), typeof(RunsTable));

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(RunsTable));

    public static readonly DependencyProperty DeleteCommandProperty = DependencyProperty.Register(
        nameof(DeleteCommand), typeof(ICommand), typeof(RunsTable), new PropertyMetadata(null, OnDeleteCommandChanged));

    private RunRow? _pressed;

    public RunsTable() => InitializeComponent();

    public IEnumerable? Runs {
        get => (IEnumerable?)GetValue(RunsProperty);
        set => SetValue(RunsProperty, value);
    }

    public ICommand? OpenCommand {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    /// <summary>Deletes a run. Without it, the table offers no way to delete.</summary>
    public ICommand? DeleteCommand {
        get => (ICommand?)GetValue(DeleteCommandProperty);
        set => SetValue(DeleteCommandProperty, value);
    }

    private static void OnDeleteCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) {
        var table = (RunsTable)sender;
        var open = new MenuItem { Header = "Open" };
        open.Click += (_, _) => table.Run(table.OpenCommand);
        var delete = new MenuItem { Header = "Delete run", InputGestureText = "Del" };
        delete.Click += (_, _) => table.Run(table.DeleteCommand);
        var menu = new ContextMenu { Items = { open, delete } };
        menu.Opened += (_, _) => delete.IsEnabled = table.DeleteCommand?.CanExecute(table.Grid.SelectedItem) == true;
        table.Grid.ContextMenu = e.NewValue is null ? null : menu;
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _pressed = RowAt(e);

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
        // Letting go elsewhere, such as on another row or a heading, opens nothing.
        if (_pressed is { } row && row == RowAt(e) && OpenCommand?.CanExecute(row) == true) {
            OpenCommand.Execute(row);
        }

        _pressed = null;
    }

    /// <summary>Selects the row the menu is for, because a click on a row doesn't.</summary>
    private void OnContextMenuOpening(object sender, ContextMenuEventArgs e) {
        if (RowAt(e) is { } row) {
            Grid.SelectedItem = row;
        }
    }

    private static RunRow? RowAt(RoutedEventArgs e) => (e.OriginalSource as FrameworkElement)?.DataContext as RunRow;

    private void OnPreviewKeyDown(object sender, KeyEventArgs e) {
        if (e.Key is Key.Enter or Key.Delete) {
            Run(e.Key == Key.Enter ? OpenCommand : DeleteCommand);
            e.Handled = true;
        }
    }

    private void Run(ICommand? command) {
        // Tab reaches a row without selecting it.
        if ((Grid.SelectedItem ?? Grid.CurrentItem) is RunRow row && command?.CanExecute(row) == true) {
            command.Execute(row);
        }
    }
}
