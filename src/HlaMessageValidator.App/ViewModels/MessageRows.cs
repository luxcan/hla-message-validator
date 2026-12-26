using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The messages in the list, newest first.</summary>
public sealed class MessageRows : ObservableCollection<MessageRow> {
    public MessageRows(IEnumerable<MessageRow> rows)
        : base(rows) {
    }

    /// <summary>Puts <paramref name="rows"/> in place of all there are, as one change: thousands of them would freeze the screen.</summary>
    public void Replace(IReadOnlyList<MessageRow> rows) {
        ArgumentNullException.ThrowIfNull(rows);
        CheckReentrancy();
        Items.Clear();
        foreach (MessageRow row in rows) {
            Items.Add(row);
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
