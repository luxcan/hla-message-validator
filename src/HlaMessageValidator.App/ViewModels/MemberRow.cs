using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>One attribute or parameter in the table.</summary>
public sealed class MemberRow : ObservableObject {
    private const int FieldsShownAtFirst = 30;
    private const int ArrayFieldsShownAtFirst = 8;

    private readonly ReviewedMember _member;
    private IReadOnlyList<ReviewedField> _fields;

    public MemberRow(ReviewedMember member, bool canIgnore) {
        ArgumentNullException.ThrowIfNull(member);

        _member = member;
        Findings = [.. member.Findings.Where(finding => finding.IgnoredBy is null)];
        Problems = [.. RepeatedFinding.Group(member.Findings).Select(repeated => new ProblemRow(repeated, canIgnore))];
        int shown = member.Fields.Any(field => field.Name.Contains('[')) ? ArrayFieldsShownAtFirst : FieldsShownAtFirst;
        _fields = member.Fields.Count > shown ? [.. member.Fields.Take(shown)] : member.Fields;
        ShowAllCommand = new RelayCommand(ShowAll);
    }

    public string Name => _member.Name;

    public string Datatype => _member.Datatype.Length > 0 ? _member.Datatype : "Not in the FOM";

    public ReviewResult Result => _member.Result;

    public bool IsMissing => Result == ReviewResult.Missing;

    public IReadOnlyList<ProblemRow> Problems { get; }

    public byte[] Bytes => _member.Bytes;

    /// <summary>Whether to show the bytes: only where there is something to see in them, or nothing else to show.</summary>
    public bool ShowsBytes => Bytes.Length > 0 && (Findings.Count > 0 || _member.Fields.Count == 0);

    /// <summary>What to mark in the bytes: what was found, ignored issues left out.</summary>
    public IReadOnlyList<MessageFinding> Findings { get; }

    public IReadOnlyList<ReviewedField> Fields {
        get => _fields;
        private set => SetProperty(ref _fields, value);
    }

    public string MoreText => $"and {_member.Fields.Count - _fields.Count:N0} more";

    public bool HasMore => _fields.Count < _member.Fields.Count;

    public RelayCommand ShowAllCommand { get; }

    private void ShowAll() {
        Fields = _member.Fields;
        OnPropertyChanged(nameof(HasMore));
    }
}
