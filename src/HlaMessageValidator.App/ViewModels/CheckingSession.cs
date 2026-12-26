using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Threading;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Configuration;
using HlaMessageValidator.Core.Federation;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>
/// A live run: joins the federation, checks what it hears, and saves the messages with errors. It goes on while the user
/// looks at other screens.
/// </summary>
/// <remarks>
/// Messages are counted, judged and handed to the writer on the listener's thread. The screen takes them from a queue on a
/// timer, so a burst can't freeze it.
/// </remarks>
public sealed class CheckingSession : ObservableObject {
    private const int MostNotices = 1000;
    private static readonly TimeSpan s_refreshInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_slowJoin = TimeSpan.FromSeconds(15);

    private readonly string _runsFolder;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer;
    private readonly ConcurrentQueue<(CheckedMessage Message, IgnoredIssues JudgedWith)> _newMessages = new();
    private readonly KeepPolicy _keep;
    private readonly IgnoredTally _tally = new();
    private readonly Lock _totalsLock = new();
    private readonly TaskCompletionSource _finished = new();

    private FederationListener? _listener;
    private RunWriter? _writer;
    private RunTotals _countedTotals;
    private long _sequence;
    private volatile IgnoredIssues _ignored;
    private volatile bool _hasJoined;
    private volatile bool _hasSavingFailed;
    private string _failure = "";

    private SessionState _state = SessionState.Joining;
    private string _status;
    private string _rtiLog = "";
    private RunTotals _totals;
    private DateTimeOffset _startedAt = DateTimeOffset.Now;
    private FomMessageChecker? _checker;

    public CheckingSession(Connection connection, string runsFolder, int messageLimit) {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(runsFolder);

        Connection = connection;
        _runsFolder = runsFolder;
        _keep = new KeepPolicy(messageLimit);
        _ignored = new IgnoredIssues(connection.IgnoredIssues);
        _tally.Use(connection.IgnoredIssues);
        _status = $"Joining {connection.FederationName}";
        _timer = new DispatcherTimer(s_refreshInterval, DispatcherPriority.Background, (_, _) => Refresh(), _dispatcher);
    }

    /// <summary>Raised on the UI thread once the run is over and saved.</summary>
    public event EventHandler? Finished;

    /// <summary>Raised on the UI thread, with the reason, when the run can't be saved or can't be saved any further.</summary>
    public event Action<string>? SavingFailed;

    public Connection Connection { get; }

    /// <summary>The kept messages, newest first.</summary>
    public MessageRows Messages { get; } = new([]);

    public ObservableCollection<string> Notices { get; } = [];

    /// <summary>The run being saved; null before it has joined, or when it can't be saved.</summary>
    public long? RunId => _writer?.RunId;

    /// <summary>The issues being ignored now.</summary>
    public IReadOnlyList<IgnoredIssue> IgnoredIssues => _ignored.Issues;

    /// <summary>How many messages had each issue that has been ignored in this run.</summary>
    public IReadOnlyList<IgnoredCount> IgnoredCounts => _tally.Snapshot(out _);

    /// <summary>Whether the run so far is saved.</summary>
    public bool IsSaved => _writer is not null && !_hasSavingFailed;

    /// <summary>Checks and decodes with the run's FOM; null until that has been read.</summary>
    public FomMessageChecker? Checker {
        get => _checker;
        private set => SetProperty(ref _checker, value);
    }

    public SessionState State {
        get => _state;
        private set {
            if (SetProperty(ref _state, value)) {
                OnPropertyChanged(nameof(IsActive));
            }
        }
    }

    /// <summary>Whether it is joined or on its way in or out.</summary>
    public bool IsActive => State is SessionState.Joining or SessionState.Listening or SessionState.Leaving;

    /// <summary>What it is doing, or why it ended.</summary>
    public string Status {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string RtiLog {
        get => _rtiLog;
        private set => SetProperty(ref _rtiLog, value);
    }

    public RunTotals Totals {
        get => _totals;
        private set => SetProperty(ref _totals, value);
    }

    /// <summary>How long it has been listening.</summary>
    public string Elapsed => RunText.Length(DateTimeOffset.Now - _startedAt);

    /// <summary>Reads the FOM and starts joining. Failures end up in <see cref="Status"/>.</summary>
    public async Task StartAsync() {
        _timer.Start();
        try {
            LoadedFom fom = await Task.Run(() => LoadedFom.Load(Connection.FomFiles));
            if (State != SessionState.Joining) {
                return;   // cancelled meanwhile
            }

            foreach (string notice in FomNotices(fom)) {
                AddNotice(notice);
            }

            RidNetwork network = await Task.Run(() => RidNetwork.Read(Connection.RidFile));
            var settings = new ListenerSettings(
                Connection.FederationName, Connection.FederateName, Connection.RtiFolder, Connection.RidFile,
                HasRtiexec: network.Kind == RidNetworkKind.LeftToAssistant ? Connection.HasRtiexec : network.Kind == RidNetworkKind.Rtiexec,
                AddModules: false, Connection.RequestCurrentValues);
            if (State != SessionState.Joining) {
                return;
            }

            Checker = fom.Checker;
            _listener = FederationListener.Create(Path.Combine(AppContext.BaseDirectory, "listeners"), fom, settings);
            _listener.Reported += reported => OnReported(fom, reported);
            _listener.Ended += OnListenerEnded;
            _startedAt = DateTimeOffset.Now;
            _listener.Start();
        } catch (Exception ex) when (ex is FomLoadException or ListenerException or IOException or UnauthorizedAccessException) {
            _listener?.Dispose();
            _listener = null;
            _failure = ex.Message;
            Finish(SessionState.Failed);
        }
    }

    /// <summary>
    /// Ignores <paramref name="issues"/> from now on, and nothing else. Messages in the list are judged again; those that
    /// were only counted can't be.
    /// </summary>
    public void Ignore(IReadOnlyList<IgnoredIssue> issues) {
        ArgumentNullException.ThrowIfNull(issues);

        IReadOnlyList<IgnoredIssue> before = _ignored.Issues;
        _tally.Use(issues);
        var ignored = new IgnoredIssues(issues);
        _ignored = ignored;
        TakeNewMessages();
        Messages.Replace([.. Messages.Select(row => JudgeAgain(row.Message, ignored) is var message && ReferenceEquals(message, row.Message) ? row : new MessageRow(message))
            .Where(row => row.Message.HasProblems)]);
        ShowTotals();

        if (IsActive) {
            string now = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            foreach (IgnoredIssue issue in issues.Except(before)) {
                Report($"Ignored from {now}: {issue.Describe()}.");
            }

            foreach (IgnoredIssue issue in before.Except(issues)) {
                Report($"No longer ignored from {now}: {issue.Describe()}.");
            }
        }
    }

    /// <summary>Leaves the federation, or gives up joining it, and waits until the run is saved.</summary>
    public async Task StopAsync() {
        if (!IsActive) {
            return;
        }

        bool hadJoined = State == SessionState.Listening;
        State = SessionState.Leaving;
        Status = hadJoined ? "Leaving the federation" : "Cancelling";
        if (_listener is { } listener) {
            await listener.StopAsync();
            await _finished.Task;
        } else {
            _failure = "Cancelled.";
            Finish(SessionState.Failed);
        }
    }

    private void OnReported(LoadedFom fom, ListenerEvent reported) {
        switch (reported) {
            case ListenerEvent.Joined:
                _hasJoined = true;
                BeginRun(fom);
                break;
            case ListenerEvent.Listening:
                _dispatcher.BeginInvoke(() => {
                    if (State == SessionState.Joining) {
                        State = SessionState.Listening;
                        Status = "Listening";
                    }
                });
                break;
            case ListenerEvent.Received received:
                OnReceived(fom.Checker, received);
                break;
            case ListenerEvent.NotInFederation absent:
                Report(absent.Member.Length == 0
                    ? $"The federation's FOM has no class {absent.ClassName}, so there is nothing to check for it."
                    : $"The federation's FOM has no {absent.Member} in {absent.ClassName}, so it won't be received.");
                break;
            case ListenerEvent.Problem problem:
                Report(problem.Text);
                if (problem.IsFatal) {
                    _failure = problem.Text;
                }

                break;
        }
    }

    private void BeginRun(LoadedFom fom) {
        try {
            string version = fom.Version == HlaVersion.Hla13 ? "HLA 1.3" : "HLA Evolved";
            RunWriter writer = RunStore.Open(_runsFolder).Begin(
                new RunDescription(Connection.Id, Connection.Name, Connection.FederationName, version, Connection.RidFile), fom, _startedAt, _tally);
            writer.Failed += ReportSavingFailed;
            _writer = writer;

            // Shown before there was a run to save them with.
            foreach (string notice in FomNotices(fom)) {
                writer.Add(new RunNotice(_startedAt, notice));
            }
        } catch (RunStoreException ex) {
            ReportSavingFailed($"This run isn't being saved, but messages are still checked. {ex.Message}");
        }
    }

    private void OnReceived(FomMessageChecker checker, ListenerEvent.Received received) {
        IgnoredIssues ignored = _ignored;
        CheckedMessage message = ignored.Apply(checker.Check(new FederationMessage(
            ++_sequence, DateTimeOffset.Now, received.Kind, received.ClassName, received.ObjectName, received.Sender, received.LogicalTime, received.Members)));
        _tally.Add(message.IgnoredIssues);
        Count(totals => totals.With(message.Status));
        if (_keep.Keep(message)) {
            _writer?.Add(message);
            _newMessages.Enqueue((message, ignored));
        }
    }

    /// <summary>Changes the totals, from any thread, and hands them to the writer.</summary>
    private void Count(Func<RunTotals, RunTotals> change) {
        lock (_totalsLock) {
            _countedTotals = change(_countedTotals);
            _writer?.SetTotals(_countedTotals);
        }
    }

    /// <summary>Judges a kept message by other rules. Once the run is over that changes the screen, not what was saved.</summary>
    private CheckedMessage JudgeAgain(CheckedMessage message, IgnoredIssues ignored) {
        CheckedMessage judged = ignored.Apply(message);
        if (!ReferenceEquals(judged, message)) {
            _tally.Add(judged.IgnoredIssues.Except(message.IgnoredIssues));
            Count(totals => totals.Rejudged(message.Status, judged.Status));
            _writer?.CountAs(message.Message.Sequence, judged.Status);
        }

        return judged;
    }

    private void TakeNewMessages() {
        while (_newMessages.TryDequeue(out (CheckedMessage Message, IgnoredIssues JudgedWith) added)) {
            // The rules may have changed while it was in the queue.
            CheckedMessage message = ReferenceEquals(added.JudgedWith, _ignored) ? added.Message : JudgeAgain(added.Message, _ignored);
            if (message.HasProblems) {
                Messages.Insert(0, new MessageRow(message));
            }
        }
    }

    private void ShowTotals() {
        lock (_totalsLock) {
            Totals = _countedTotals;
        }
    }

    /// <summary>Adds a notice from any thread, and saves it with the run.</summary>
    private void Report(string text) {
        _writer?.Add(new RunNotice(DateTimeOffset.Now, text));
        _dispatcher.BeginInvoke(() => AddNotice(text));
    }

    private static IEnumerable<string> FomNotices(LoadedFom fom) => fom.Problems.Take(MostNotices).Select(problem => "FOM: " + problem);

    private void ReportSavingFailed(string text) {
        _hasSavingFailed = true;
        Report(text);
        _dispatcher.BeginInvoke(() => SavingFailed?.Invoke(text));
    }

    private void AddNotice(string text) {
        if (Notices.Count < MostNotices) {
            Notices.Add(text);
        }
    }

    private async void OnListenerEnded() {
        if (_writer is { } writer) {
            await writer.EndAsync(DateTimeOffset.Now);
        }

        await _dispatcher.InvokeAsync(() => {
            RtiLog = _listener?.Log ?? "";
            _listener?.Dispose();
            _listener = null;
            Finish(_hasJoined ? SessionState.Ended : SessionState.Failed);
        });
    }

    private void Finish(SessionState state) {
        Refresh();
        _timer.Stop();
        Status = _failure.Length > 0 ? _failure : state == SessionState.Failed ? "Cancelled." : "Disconnected";
        State = state;
        _finished.TrySetResult();
        Finished?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh() {
        TakeNewMessages();
        ShowTotals();

        if (_listener is { } listener) {
            RtiLog = listener.Log;
        }

        OnPropertyChanged(nameof(Elapsed));
        if (State == SessionState.Joining && DateTimeOffset.Now - _startedAt > s_slowJoin) {
            Status = $"Still joining {Connection.FederationName}. The RTI Assistant may be waiting for you to choose a connection, or the licence server may not be answering.";
        }
    }
}
