using System.Collections.Concurrent;
using HlaMessageValidator.Core.Checking;
using Microsoft.Data.Sqlite;

namespace HlaMessageValidator.Core.Runs;

/// <summary>
/// Saves the live run as it goes, on a task of its own so that a slow disk never holds up the federation.
/// </summary>
public sealed class RunWriter {
    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(1);

    private readonly SqliteConnection _connection;
    private readonly ConcurrentQueue<CheckedMessage> _messages = new();
    private readonly ConcurrentQueue<(long Sequence, MessageStatus Status)> _newStatuses = new();
    private readonly ConcurrentQueue<RunNotice> _notices = new();
    private readonly CancellationTokenSource _ending = new();
    private readonly Lock _totalsLock = new();
    private readonly Task _loop;
    private readonly IgnoredTally _ignored;
    private int _savedIgnoredVersion;
    private RunTotals _totals;
    private volatile bool _hasFailed;

    internal RunWriter(SqliteConnection connection, long runId, IgnoredTally ignored) {
        _connection = connection;
        RunId = runId;
        _ignored = ignored;
        _loop = Task.Run(SaveUntilEndingAsync);
    }

    /// <summary>Raised at most once, on a background thread, when saving has stopped because of an error.</summary>
    public event Action<string>? Failed;

    /// <summary>The run being written.</summary>
    public long RunId { get; }

    /// <summary>Queues a message to save.</summary>
    public void Add(CheckedMessage message) {
        if (!_hasFailed) {
            _messages.Enqueue(message);
        }
    }

    /// <summary>Queues a change in what an added message counts as.</summary>
    public void CountAs(long sequence, MessageStatus status) {
        if (!_hasFailed) {
            _newStatuses.Enqueue((sequence, status));
        }
    }

    /// <summary>Queues a notice to save.</summary>
    public void Add(RunNotice notice) {
        if (!_hasFailed) {
            _notices.Enqueue(notice);
        }
    }

    /// <summary>Sets the totals to save next.</summary>
    public void SetTotals(RunTotals totals) {
        lock (_totalsLock) {
            _totals = totals;
        }
    }

    /// <summary>Saves what is left, marks the run as ended and closes the database.</summary>
    public async Task EndAsync(DateTimeOffset endedAt) {
        await _ending.CancelAsync();
        await _loop;
        Save(endedAt);
        await _connection.DisposeAsync();
        _ending.Dispose();
    }

    private async Task SaveUntilEndingAsync() {
        using var timer = new PeriodicTimer(s_interval);
        try {
            while (await timer.WaitForNextTickAsync(_ending.Token)) {
                Save(endedAt: null);
            }
        } catch (OperationCanceledException) {
            // The run is ending. EndAsync saves the rest.
        }
    }

    private void Save(DateTimeOffset? endedAt) {
        if (_hasFailed) {
            return;
        }

        try {
            using SqliteTransaction transaction = _connection.BeginTransaction();
            // Taken before the messages: a message is always added before its status changes, so it is there by then.
            var newStatuses = new List<(long Sequence, MessageStatus Status)>();
            while (_newStatuses.TryDequeue(out (long Sequence, MessageStatus Status) change)) {
                newStatuses.Add(change);
            }

            while (_messages.TryDequeue(out CheckedMessage? message)) {
                Insert(message);
            }

            foreach ((long sequence, MessageStatus status) in newStatuses) {
                RunStore.Execute(_connection, "UPDATE message SET counted_as = $status WHERE run_id = $run AND sequence = $sequence",
                    ("$status", status.ToString()), ("$run", RunId), ("$sequence", sequence));
            }

            while (_notices.TryDequeue(out RunNotice? notice)) {
                RunStore.Execute(_connection, "INSERT INTO notice (run_id, at_utc, text) VALUES ($run, $at, $text)",
                    ("$run", RunId), ("$at", RunStore.Text(notice.At)), ("$text", notice.Text));
            }

            RunTotals totals;
            lock (_totalsLock) {
                totals = _totals;
            }

            RunStore.Execute(_connection,
                "UPDATE run SET checked = $checked, malformed = $malformed, missing = $missing, not_checked = $notChecked, ignored = $ignored, minor = $minor, values_not_in_fom = $values, ended_utc = $ended WHERE id = $run",
                ("$checked", totals.Checked), ("$malformed", totals.Malformed), ("$missing", totals.MissingParameters), ("$notChecked", totals.NotChecked), ("$ignored", totals.Ignored), ("$minor", totals.Minor), ("$values", totals.ValuesNotInFom),
                ("$ended", endedAt is { } ended ? RunStore.Text(ended) : null), ("$run", RunId));
            int ignoredVersion = SaveIgnored();
            transaction.Commit();
            _savedIgnoredVersion = ignoredVersion;
        } catch (Exception ex) when (ex is SqliteException or IOException or InvalidOperationException) {
            _hasFailed = true;
            _messages.Clear();
            _newStatuses.Clear();
            _notices.Clear();
            string what = endedAt is null ? "This run is no longer being saved, but messages are still checked" : "The end of this run wasn't saved";
            Failed?.Invoke($"{what}: {ex.Message} Check that you can write to the app's folder and that the disk isn't full.");
        }
    }

    /// <summary>Saves the count of ignored issues if it has changed, and returns the version that is now saved.</summary>
    private int SaveIgnored() {
        IReadOnlyList<IgnoredCount> counts = _ignored.Snapshot(out int version);
        if (version == _savedIgnoredVersion) {
            return version;
        }

        RunStore.Execute(_connection, "DELETE FROM run_ignored_issue WHERE run_id = $run", ("$run", RunId));
        for (int i = 0; i < counts.Count; i++) {
            IgnoredIssue issue = counts[i].Issue;
            RunStore.Execute(_connection, """
                INSERT INTO run_ignored_issue (run_id, ord, class_name, field_path, code, value, note, added_utc, messages)
                VALUES ($run, $ord, $class, $field, $code, $value, $note, $added, $messages)
                """,
                ("$run", RunId), ("$ord", i), ("$class", issue.ClassName), ("$field", issue.FieldPath), ("$code", issue.Code), ("$value", issue.Value),
                ("$note", issue.Note), ("$added", RunStore.Text(issue.AddedAt)), ("$messages", counts[i].Messages));
        }

        return version;
    }

    private void Insert(CheckedMessage message) {
        FederationMessage received = message.Message;
        using SqliteCommand insert = RunStore.Command(_connection, """
            INSERT INTO message (run_id, sequence, received_utc, kind, class_name, object_name, sender, logical_time, counted_as)
            VALUES ($run, $sequence, $received, $kind, $class, $object, $sender, $time, $status) RETURNING id
            """,
            ("$run", RunId), ("$sequence", received.Sequence), ("$received", RunStore.Text(received.ReceivedAt)), ("$kind", received.Kind.ToString()),
            ("$class", received.ClassName), ("$object", received.ObjectName), ("$sender", received.Sender), ("$time", received.LogicalTime),
            ("$status", message.Status.ToString()));
        long id = (long)insert.ExecuteScalar()!;

        for (int i = 0; i < received.Members.Count; i++) {
            RunStore.Execute(_connection, "INSERT INTO message_member (message_id, ord, name, value) VALUES ($message, $ord, $name, $value)",
                ("$message", id), ("$ord", i), ("$name", received.Members[i].Name), ("$value", received.Members[i].Value));
        }

        for (int i = 0; i < message.Findings.Count; i++) {
            MessageFinding finding = message.Findings[i];
            RunStore.Execute(_connection, """
                INSERT INTO message_finding (message_id, ord, category, code, member, field_path, first_byte, byte_count, text, expected, actual)
                VALUES ($message, $ord, $category, $code, $member, $field, $first, $count, $text, $expected, $actual)
                """,
                ("$message", id), ("$ord", i), ("$category", finding.Category.ToString()), ("$code", finding.Code), ("$member", finding.Member),
                ("$field", finding.FieldPath), ("$first", finding.Offset), ("$count", finding.Length), ("$text", finding.Text),
                ("$expected", finding.Expected), ("$actual", finding.Actual));
        }
    }
}
