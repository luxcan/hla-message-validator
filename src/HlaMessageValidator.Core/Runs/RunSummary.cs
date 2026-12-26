namespace HlaMessageValidator.Core.Runs;

/// <summary>A saved run without its messages.</summary>
/// <param name="EndedAt">When it ended; null for the live run, and for one that was interrupted.</param>
public sealed record RunSummary(long Id, RunDescription Description, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, RunTotals Totals);
