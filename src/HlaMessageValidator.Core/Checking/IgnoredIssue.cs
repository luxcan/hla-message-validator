using System.Text.Json.Serialization;

namespace HlaMessageValidator.Core.Checking;

/// <summary>An error the user knows about and has accepted in one class, so that it no longer hides new ones.</summary>
public sealed record IgnoredIssue {
    /// <summary>The full name of the class it is ignored in.</summary>
    public string ClassName { get; init; } = "";

    /// <summary>The field, with <c>[]</c> for any position in a list; empty when the error is on the whole message.</summary>
    public string FieldPath { get; init; } = "";

    /// <summary>The code of the finding.</summary>
    public string Code { get; init; } = "";

    /// <summary>The one value to ignore of those the FOM doesn't list; null for all of them, and for any other kind of error.</summary>
    public string? Value { get; init; }

    /// <summary>Why it is accepted, in the user's words.</summary>
    public string Note { get; init; } = "";

    public DateTimeOffset AddedAt { get; init; }

    /// <summary>The error in a few words, without its field: <c>Value is 99</c>.</summary>
    [JsonIgnore]
    public string Error => FindingText.Kind(Code, FieldPath, Value).Error;

    /// <summary>The rule that ignores <paramref name="finding"/> and nothing else, in the class of <paramref name="message"/>.</summary>
    public static IgnoredIssue For(FederationMessage message, MessageFinding finding) {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(finding);

        return new IgnoredIssue {
            ClassName = message.ClassName,
            FieldPath = FaultKey.AnyPosition(finding.FieldPath),
            Code = finding.Code,
            Value = finding.Code == FindingCodes.ValueNotInFom ? finding.Actual : null,
        };
    }

    /// <summary>What it ignores, in words: <c>MainCargo is 99 in Vessel</c>.</summary>
    public string Describe() {
        string className = MessageReview.ShortName(ClassName);
        return Code == FindingCodes.ClassNotInFom ? $"{className} isn't in the FOM" : $"{FindingText.Kind(Code, FieldPath, Value).Sentence} in {className}";
    }

    /// <summary>Whether it ignores a finding that has its code.</summary>
    internal bool Covers(string className, MessageFinding finding, string anyPosition) =>
        ClassName == className && FieldPath == anyPosition && (Value is null || Value == finding.Actual);
}
