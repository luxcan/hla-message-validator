using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>One reason an attribute is wrong.</summary>
/// <param name="repeated">The finding, and how many times the attribute has it.</param>
/// <param name="canIgnore">Whether there is a connection to ignore it for.</param>
public sealed class ProblemRow(RepeatedFinding repeated, bool canIgnore) {
    private readonly FindingText _words = repeated.Words;

    public MessageFinding Finding { get; } = repeated.Finding;

    public bool IsIgnored => Finding.IgnoredBy is not null;

    public bool CanIgnore => canIgnore && Finding.CanBeIgnored && !IsIgnored;

    public bool CanStopIgnoring => canIgnore && IsIgnored;

    public bool IsMinor => Finding.IsMinor;

    public bool IsValueNotInFom => Finding.IsValueNotInFom;

    /// <summary>What a screen reader says for the action.</summary>
    public string IgnoreDescription => $"Ignore: {_words.Headline}";

    /// <summary>The whole rule that stops, which also ignores the error in other messages.</summary>
    public string StopDescription => $"Stop ignoring: {Finding.IgnoredBy?.Describe()}";

    /// <summary>What is wrong. Empty for a missing parameter, whose value already says so.</summary>
    public string Headline => IsIgnored ? "Ignored. " : Finding.Code == FindingCodes.MissingParameter ? "" : _words.Headline + ". ";

    public string Reason => IsIgnored ? $"{_words.Headline}. {_words.Reason}" : _words.Reason;

    public string Code => Finding.Code;

    /// <summary>The decoder's own words, for whoever wants the detail, with every value the FOM allows.</summary>
    public string Detail => (Finding.IgnoredBy is { Note.Length: > 0 } issue ? $"{issue.Note}\n\n" : "") + FindingText.InBytes(Finding.Text)
        + (IsMinor ? "\n\nMost systems ignore these bytes, but a strict one may reject the message." : "")
        + (Finding is { Code: FindingCodes.ValueNotInFom, Expected: { } expected } ? $"\n\nThe FOM lists {expected}." : "");
}
