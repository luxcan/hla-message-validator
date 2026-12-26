using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Runs;

/// <summary>
/// Counts how many messages of a run had each ignored issue. An issue stays in the count after the user stops ignoring
/// it, because it did hide messages. Any thread may use it.
/// </summary>
public sealed class IgnoredTally {
    private readonly Lock _lock = new();
    private readonly Dictionary<IgnoredIssue, long> _counts = [];
    private int _version;

    /// <summary>Starts counting <paramref name="issues"/>, at 0 for the new ones.</summary>
    public void Use(IEnumerable<IgnoredIssue> issues) {
        ArgumentNullException.ThrowIfNull(issues);
        lock (_lock) {
            foreach (IgnoredIssue issue in issues) {
                _counts.TryAdd(issue, 0);
            }

            _version++;
        }
    }

    /// <summary>Counts one message that had <paramref name="issues"/>.</summary>
    public void Add(IEnumerable<IgnoredIssue> issues) {
        ArgumentNullException.ThrowIfNull(issues);
        lock (_lock) {
            foreach (IgnoredIssue issue in issues) {
                _counts[issue] = _counts.GetValueOrDefault(issue) + 1;
                _version++;
            }
        }
    }

    /// <summary>The counts so far, in the order the issues were first used.</summary>
    /// <param name="version">Changes whenever a count does.</param>
    public IReadOnlyList<IgnoredCount> Snapshot(out int version) {
        lock (_lock) {
            version = _version;
            return [.. _counts.Select(count => new IgnoredCount(count.Key, count.Value))];
        }
    }
}
