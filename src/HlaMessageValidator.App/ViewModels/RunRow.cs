using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>One saved run in a table.</summary>
public sealed class RunRow(RunSummary run, bool isLive) {
    public RunSummary Run => run;

    public bool IsLive => isLive;

    public string Connection => run.Description.ConnectionName;

    public string Started => RunText.Date(run.StartedAt.LocalDateTime, DateTime.Now);

    public string Duration => isLive ? "Listening now" : run.EndedAt is { } ended ? RunText.Length(ended - run.StartedAt) : "Interrupted";

    public RunTotals Totals => run.Totals;

    /// <summary>What the columns leave out; null when that is nothing.</summary>
    public string? Tip => run.Totals.Ignored > 0 ? $"{Counted.Of(run.Totals.Ignored, "message", "messages")} ignored" : null;

    public string Description => $"{Connection} run, {Started}";
}
