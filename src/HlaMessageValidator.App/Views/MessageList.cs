using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HlaMessageValidator.App.Views;

/// <summary>
/// A list that grows at the top. Once the reader has scrolled down, new rows don't move what is on screen.
/// </summary>
public sealed class MessageList : ListBox {
    private ScrollViewer? _scroller;
    private int _addedAbove;

    public override void OnApplyTemplate() {
        base.OnApplyTemplate();
        _scroller = null;
    }

    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e) {
        base.OnItemsChanged(e);
        if (e is not { Action: NotifyCollectionChangedAction.Add, NewStartingIndex: 0 } || Scroller is not { VerticalOffset: > 0 }) {
            return;
        }

        // Rows arrive in batches; one correction after layout covers the whole batch. Offsets count rows, not pixels.
        _addedAbove += e.NewItems?.Count ?? 0;
        if (_addedAbove == (e.NewItems?.Count ?? 0)) {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => {
                Scroller?.ScrollToVerticalOffset(Scroller.VerticalOffset + _addedAbove);
                _addedAbove = 0;
            });
        }
    }

    protected override void OnSelectionChanged(SelectionChangedEventArgs e) {
        base.OnSelectionChanged(e);

        // Previous and next can select a row that is out of sight.
        if (SelectedItem is not null && e.AddedItems.Count > 0) {
            ScrollIntoView(SelectedItem);
        }
    }

    private ScrollViewer? Scroller => _scroller ??= Find(this);

    private static ScrollViewer? Find(DependencyObject parent) {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? Find(child)) is { } found) {
                return found;
            }
        }

        return null;
    }
}
