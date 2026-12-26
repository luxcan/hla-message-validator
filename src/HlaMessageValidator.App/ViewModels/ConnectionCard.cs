using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Configuration;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>One connection on the Connections screen.</summary>
public sealed class ConnectionCard(Connection connection, RunSummary? lastRun, bool isLive, Action connect, Action edit) {
    public string Name => connection.Name;

    public string HlaVersion => connection.HlaVersion;

    public bool IsLive => isLive;

    public string ConnectText => isLive ? "Open" : "Connect";

    public string ConnectDescription => $"{ConnectText} {Name}";

    public string EditDescription => $"Edit {Name}";

    public string EditTip => isLive ? "Disconnect to edit this connection" : "Edit";

    public string LastResult =>
        lastRun is null ? "Not run yet"
        : lastRun.Totals.Malformed > 0 ? $"{lastRun.Totals.Malformed:N0} malformed"
        : lastRun.Totals.ValuesNotInFom > 0 ? $"{lastRun.Totals.ValuesNotInFom:N0} with values not in FOM"
        : lastRun.Totals.MissingParameters > 0 ? $"{lastRun.Totals.MissingParameters:N0} with missing parameters"
        : lastRun.Totals.Checked == 0 ? "No messages"
        : lastRun.Totals.NothingWasChecked ? "Not fully checked"
        : lastRun.Totals.Minor > 0 ? $"{lastRun.Totals.Minor:N0} minor"
        : lastRun.Totals.Ignored > 0 ? "Only ignored errors"
        : "No errors found";

    public string LastResultTip => LastResult + (lastRun is { Totals.Ignored: > 0 and var ignored } ? $", {Counted.Of(ignored, "message", "messages")} ignored" : "");

    /// <summary>Bad, Value, Warn, Minor, Ok or None: which colour goes beside the result.</summary>
    public string Tone =>
        lastRun is null || lastRun.Totals.NothingWasChecked ? "None"
        : lastRun.Totals.Malformed > 0 ? "Bad"
        : lastRun.Totals.ValuesNotInFom > 0 ? "Value"
        : lastRun.Totals.MissingParameters > 0 ? "Warn"
        : lastRun.Totals.Minor > 0 ? "Minor"
        : lastRun.Totals.Ignored > 0 ? "None"
        : "Ok";

    public string When => lastRun is null ? "" : RunText.Date(lastRun.StartedAt.LocalDateTime, DateTime.Now);

    public RelayCommand ConnectCommand { get; } = new(connect);

    public RelayCommand EditCommand { get; } = new(edit, () => !isLive);
}
