namespace HlaMessageValidator.Core.Checking;

/// <summary>A finding and how many times one value has it, as when every element of an array has the same fault.</summary>
/// <param name="Finding">The first of them.</param>
/// <param name="Count">How many there are.</param>
public sealed record RepeatedFinding(MessageFinding Finding, int Count) {
    /// <summary>The findings with those that read the same, at any position in a list, taken together. The order stays that of the first of each.</summary>
    public static IReadOnlyList<RepeatedFinding> Group(IEnumerable<MessageFinding> findings) {
        ArgumentNullException.ThrowIfNull(findings);
        return
        [
            .. findings
                .GroupBy(finding => (finding.Category, finding.Code, FaultKey.AnyPosition(finding.FieldPath), FindingText.For(finding), finding.IgnoredBy))
                .Select(group => new RepeatedFinding(group.First(), group.Count())),
        ];
    }

    /// <summary>The finding in plain words, with the number of places when there are several.</summary>
    public FindingText Words {
        get {
            FindingText words = FindingText.For(Finding);
            return Count == 1 ? words : words with { Reason = $"{words.Reason} Found in {Counted.Of(Count, "place", "places")}.".TrimStart() };
        }
    }
}
