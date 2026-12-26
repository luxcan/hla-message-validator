using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>One ignore rule in a table.</summary>
/// <param name="issue">What it ignores.</param>
/// <param name="detail">When it was added, or how many messages it ignored.</param>
/// <param name="detailOrder">What to sort <paramref name="detail"/> by.</param>
/// <param name="stop">Stops ignoring it; null when it isn't ignored any more.</param>
public sealed class IgnoredIssueRow(IgnoredIssue issue, string detail, IComparable detailOrder, Action? stop) : ObservableObject {
    private bool _isClassUnknown;

    public IgnoredIssue Issue => issue;

    public string Description { get; } = issue.Describe();

    public string Field => issue.FieldPath.Length > 0 ? issue.FieldPath : "Whole message";

    public string Error => issue.Error;

    public string Class => MessageReview.ShortName(issue.ClassName);

    public string ClassTip => issue.ClassName + (IsClassUnknown ? "\nThis class isn't in the FOM, so the rule has no effect." : "");

    /// <summary>Whether the connection's FOM no longer has the class, so that the rule has no effect.</summary>
    public bool IsClassUnknown {
        get => _isClassUnknown;
        set {
            if (SetProperty(ref _isClassUnknown, value)) {
                OnPropertyChanged(nameof(ClassTip));
            }
        }
    }

    public string Note => issue.Note;

    public string Detail => detail;

    public IComparable DetailOrder => detailOrder;

    public bool CanStop => stop is not null;

    public string StopDescription => $"Stop ignoring: {Description}";

    public RelayCommand StopCommand { get; } = new(stop ?? (() => { }));
}
