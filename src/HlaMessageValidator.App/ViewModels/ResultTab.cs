using System.Globalization;
using HlaMessageValidator.App.Infrastructure;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>One tab above the messages: a kind of result, and how many messages had it.</summary>
/// <param name="kind">Which messages it lists.</param>
/// <param name="label">Its name.</param>
/// <param name="tip">What the kind means.</param>
public sealed class ResultTab(ResultFilter kind, string label, string tip) : ObservableObject {
    private long _count;
    private bool _isCurrent;

    public ResultFilter Kind => kind;

    public string Label => label;

    public string Tip => tip;

    /// <summary>What a screen reader says.</summary>
    public string Description => string.Create(CultureInfo.InvariantCulture, $"{label}, {_count:N0}");

    /// <summary>How many messages there were, kept or not.</summary>
    public long Count {
        get => _count;
        set {
            if (SetProperty(ref _count, value)) {
                OnPropertyChanged(nameof(Description));
            }
        }
    }

    public bool IsCurrent {
        get => _isCurrent;
        set => SetProperty(ref _isCurrent, value);
    }
}
