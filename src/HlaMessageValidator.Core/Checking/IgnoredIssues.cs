namespace HlaMessageValidator.Core.Checking;

/// <summary>A connection's ignored issues, ready to apply to messages. Never changes, so any thread may use it.</summary>
public sealed class IgnoredIssues {
    private readonly Dictionary<string, IgnoredIssue[]> _byCode;

    public IgnoredIssues(IReadOnlyList<IgnoredIssue> issues) {
        ArgumentNullException.ThrowIfNull(issues);

        Issues = issues;
        _byCode = issues.GroupBy(issue => issue.Code).ToDictionary(group => group.Key, group => group.ToArray());
    }

    public IReadOnlyList<IgnoredIssue> Issues { get; }

    /// <summary>Marks what is ignored in <paramref name="message"/>, and clears marks that no longer hold.</summary>
    public CheckedMessage Apply(CheckedMessage message) {
        ArgumentNullException.ThrowIfNull(message);

        MessageFinding[]? changed = null;
        for (int i = 0; i < message.Findings.Count; i++) {
            MessageFinding finding = message.Findings[i];
            IgnoredIssue? ignoredBy = finding.CanBeIgnored
                ? Find(message.Message.ClassName, finding)
                : null;
            if (!ReferenceEquals(ignoredBy, finding.IgnoredBy)) {
                changed ??= [.. message.Findings];
                changed[i] = finding with { IgnoredBy = ignoredBy };
            }
        }

        return changed is null ? message : new CheckedMessage(message.Message, changed);
    }

    private IgnoredIssue? Find(string className, MessageFinding finding) {
        if (!_byCode.TryGetValue(finding.Code, out IgnoredIssue[]? candidates)) {
            return null;
        }

        string anyPosition = FaultKey.AnyPosition(finding.FieldPath);
        return Array.Find(candidates, issue => issue.Covers(className, finding, anyPosition));
    }
}
