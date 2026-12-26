using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Runs;

/// <summary>
/// Decides which messages of a run are kept: every one with an error up to a limit, and after that only those with a
/// fault that has rarely been kept, so that one repeated fault can't hide a later, different one. Of minor problems only
/// the first messages of each are kept, and they use none of the limit. Not thread-safe.
/// </summary>
public sealed class KeepPolicy(int limit) {
    /// <summary>How many messages of each fault are kept whatever the limit.</summary>
    public const int KeptPerFault = 100;

    // Apart for minor messages and those with errors, so that neither uses up the other's share of the same fault.
    private readonly Dictionary<(FaultKey Fault, bool IsMinor), int> _keptByFault = [];
    private int _kept;

    /// <summary>Whether messages with problems have been left out.</summary>
    public bool HasLeftOut { get; private set; }

    /// <summary>Whether to keep <paramref name="message"/>. Counts it as kept when the answer is yes.</summary>
    public bool Keep(CheckedMessage message) {
        ArgumentNullException.ThrowIfNull(message);
        if (!message.HasProblems) {
            return false;
        }

        bool isMinor = !message.HasErrors;
        List<(FaultKey, bool)> faults = [.. message.Findings
            .Where(finding => finding.IsError || finding.IsMinor)
            .Select(finding => (FaultKey.For(message.Message, finding), isMinor))
            .Distinct()];
        if ((isMinor || _kept >= limit) && faults.All(fault => _keptByFault.GetValueOrDefault(fault) >= KeptPerFault)) {
            HasLeftOut = true;
            return false;
        }

        _kept += isMinor ? 0 : 1;
        foreach ((FaultKey, bool) fault in faults) {
            _keptByFault[fault] = _keptByFault.GetValueOrDefault(fault) + 1;
        }

        return true;
    }
}
