using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Runs;

/// <summary>How many messages of a run were checked, and with what result. Counts every message once, kept or not.</summary>
public readonly record struct RunTotals(long Checked, long Malformed, long MissingParameters, long NotChecked, long Ignored = 0, long Minor = 0, long ValuesNotInFom = 0) {
    /// <summary>These totals with one more message.</summary>
    public RunTotals With(MessageStatus status) => Add(status, 1);

    /// <summary>These totals after a counted message has been judged again.</summary>
    public RunTotals Rejudged(MessageStatus from, MessageStatus to) => Add(from, -1).Add(to, 1);

    /// <summary>Whether there was nothing to judge: no message, or none the FOM describes well enough.</summary>
    public bool NothingWasChecked => Checked == NotChecked;

    /// <summary>How many messages had an error. Minor problems aren't errors.</summary>
    public long Errors => Malformed + ValuesNotInFom + MissingParameters;

    /// <summary>Whether any message had an error.</summary>
    public bool HasErrors => Errors > 0;

    private RunTotals Add(MessageStatus status, int count) => new(
        Checked + count,
        Malformed + (status == MessageStatus.Malformed ? count : 0),
        MissingParameters + (status == MessageStatus.Incomplete ? count : 0),
        NotChecked + (status == MessageStatus.NotChecked ? count : 0),
        Ignored + (status == MessageStatus.Ignored ? count : 0),
        Minor + (status == MessageStatus.Minor ? count : 0),
        ValuesNotInFom + (status == MessageStatus.ValueNotInFom ? count : 0));
}
