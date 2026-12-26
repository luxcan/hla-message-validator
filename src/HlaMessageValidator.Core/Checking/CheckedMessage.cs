namespace HlaMessageValidator.Core.Checking;

/// <summary>A message and what the check found in it.</summary>
public sealed class CheckedMessage {
    /// <summary>Pairs <paramref name="message"/> with its findings and works out its status.</summary>
    public CheckedMessage(FederationMessage message, IReadOnlyList<MessageFinding> findings) {
        Message = message;
        Findings = findings;
        Status = StatusOf(findings);
    }

    /// <summary>The message as received.</summary>
    public FederationMessage Message { get; }

    /// <summary>Everything found, in member order.</summary>
    public IReadOnlyList<MessageFinding> Findings { get; }

    /// <summary>The most serious finding's meaning for the message.</summary>
    public MessageStatus Status { get; }

    /// <summary>Whether it is malformed, has a value that is not in the FOM or misses a parameter, ignored issues left out.</summary>
    public bool HasErrors => Status is MessageStatus.Malformed or MessageStatus.ValueNotInFom or MessageStatus.Incomplete;

    /// <summary>Whether there is something in it to show: an error or a minor problem that is not ignored.</summary>
    public bool HasProblems => HasErrors || Status == MessageStatus.Minor;

    /// <summary>The ignored issues found in it, each once.</summary>
    public IEnumerable<IgnoredIssue> IgnoredIssues => Findings.Select(finding => finding.IgnoredBy).OfType<IgnoredIssue>().Distinct();

    private static MessageStatus StatusOf(IReadOnlyList<MessageFinding> findings) {
        FindingCategory worst = findings.Where(finding => finding.IgnoredBy is null).Select(finding => finding.Category).DefaultIfEmpty(FindingCategory.Note).Max();
        return worst switch {
            FindingCategory.Malformed => MessageStatus.Malformed,
            FindingCategory.ValueNotInFom => MessageStatus.ValueNotInFom,
            FindingCategory.MissingParameter => MessageStatus.Incomplete,
            FindingCategory.Minor => MessageStatus.Minor,
            _ when findings.Any(finding => finding.IgnoredBy is not null) => MessageStatus.Ignored,
            FindingCategory.NotChecked => MessageStatus.NotChecked,
            _ => MessageStatus.Valid,
        };
    }
}
