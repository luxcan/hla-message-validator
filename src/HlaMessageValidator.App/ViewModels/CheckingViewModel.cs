using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Data;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.App.Views;
using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Runs;
using Microsoft.Win32;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The Checking screen, over a live run or a finished one.</summary>
public sealed class CheckingViewModel : ObservableObject {
    private readonly ListCollectionView _view;
    private readonly SavedRun? _saved;
    private readonly Func<IReadOnlyList<IgnoredIssue>, bool>? _saveIgnored;
    private IReadOnlyList<IgnoredIssue> _ignored = [];
    private RunTotals _savedTotals;
    private string _filter = "";
    private ResultFilter _shown = ResultFilter.Errors;
    private MessageRow? _selected;
    private MessageDetails? _details;
    private string _exportResult = "";

    /// <summary>Shows a live run.</summary>
    /// <param name="saveIgnored">Saves the connection's ignored issues, and says whether that worked.</param>
    public CheckingViewModel(CheckingSession session, Action goBack, Func<Task> disconnect, Action tryAgain, Action edit, Func<IReadOnlyList<IgnoredIssue>, bool> saveIgnored)
        : this(session?.Messages ?? throw new ArgumentNullException(nameof(session)), session.Notices, goBack, saveIgnored) {
        Session = session;
        _ignored = session.IgnoredIssues;
        Name = session.Connection.Name;
        HlaVersion = session.Connection.HlaVersion;
        session.PropertyChanged += OnSessionChanged;
        DisconnectCommand = new AsyncRelayCommand(disconnect, () => session.IsActive && session.State != SessionState.Leaving);
        TryAgainCommand = new RelayCommand(tryAgain);
        EditCommand = new RelayCommand(edit);
        RefreshTabs();
    }

    /// <summary>Shows a finished run, judged by what its connection ignores now.</summary>
    /// <param name="ignored">The connection's ignored issues; null when the connection has been deleted, and then those of the run are used.</param>
    /// <param name="saveIgnored">Saves the connection's ignored issues, and says whether that worked.</param>
    public CheckingViewModel(SavedRun run, IReadOnlyList<IgnoredIssue>? ignored, Func<IReadOnlyList<IgnoredIssue>, bool> saveIgnored, Action goBack)
        : this(
            new MessageRows([]),
            new ObservableCollection<string>((run ?? throw new ArgumentNullException(nameof(run))).Notices.Select(notice => notice.Text)),
            goBack,
            ignored is null ? null : saveIgnored) {
        RunSummary summary = run.Summary;
        Name = summary.Description.ConnectionName;
        HlaVersion = summary.Description.HlaVersion;
        string length = summary.EndedAt is { } ended ? RunText.Length(ended - summary.StartedAt) : "interrupted";
        When = $"{RunText.Date(summary.StartedAt.LocalDateTime, DateTime.Now)}, {length}";
        _saved = run;
        _ignored = ignored ?? [.. run.Ignored.Select(count => count.Issue)];
        JudgeSaved(run);
        Selected = _view.Cast<MessageRow>().FirstOrDefault();
    }

    private CheckingViewModel(MessageRows messages, ObservableCollection<string> notices, Action goBack, Func<IReadOnlyList<IgnoredIssue>, bool>? saveIgnored) {
        _saveIgnored = saveIgnored;
        Messages = messages;
        Notices = notices;
        Notices.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NoticeCount));
        _view = new ListCollectionView(messages) { Filter = row => Shows((MessageRow)row) };

        // After the view, which has to have counted the change first.
        Messages.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty), nameof(EmptyText), nameof(ListFooter));
        BackCommand = new RelayCommand(goBack);
        PreviousCommand = new RelayCommand(() => Move(-1), () => Selected is not null && _view.IndexOf(Selected) > 0);
        NextCommand = new RelayCommand(() => Move(1), () => Selected is not null && _view.IndexOf(Selected) < _view.Count - 1);
        CopyCommand = new RelayCommand(Copy, () => Details is not null);
        ExportCommand = new RelayCommand(Export, () => Messages.Count > 0);
        IgnoreCommand = new RelayCommand<ProblemRow>(problem => Ignore(problem!), problem => problem is { CanIgnore: true });
        StopIgnoringCommand = new RelayCommand<ProblemRow>(problem => StopIgnoring(problem!.Finding.IgnoredBy!), problem => problem is { CanStopIgnoring: true });
        ShowIgnoredCommand = new RelayCommand(() => IgnoredIssuesWindow.Show(this));
        ShowCommand = new RelayCommand<ResultFilter>(shown => Shown = shown);
    }

    /// <summary>The live run; null for a finished one.</summary>
    public CheckingSession? Session { get; }

    public bool IsLive => Session is not null;

    public string Name { get; } = "";

    public string HlaVersion { get; } = "";

    /// <summary>When a finished run was, and for how long.</summary>
    public string When { get; } = "";

    public MessageRows Messages { get; }

    public ObservableCollection<string> Notices { get; }

    public ICollectionView MessagesView => _view;

    public RelayCommand BackCommand { get; }

    public AsyncRelayCommand? DisconnectCommand { get; }

    public RelayCommand? TryAgainCommand { get; }

    public RelayCommand? EditCommand { get; }

    public RelayCommand PreviousCommand { get; }

    public RelayCommand NextCommand { get; }

    public RelayCommand CopyCommand { get; }

    public RelayCommand ExportCommand { get; }

    public RelayCommand<ProblemRow> IgnoreCommand { get; }

    public RelayCommand<ProblemRow> StopIgnoringCommand { get; }

    /// <summary>Lists what is ignored.</summary>
    public RelayCommand ShowIgnoredCommand { get; }

    public RelayCommand<ResultFilter> ShowCommand { get; }

    /// <summary>The kinds of result, the most serious first.</summary>
    public IReadOnlyList<ResultTab> Tabs { get; } =
    [
        new(ResultFilter.Errors, "Errors", "Every message with an error. Minor problems aren't errors."),
        new(ResultFilter.Malformed, "Malformed", "The bytes don't fit the FOM."),
        new(ResultFilter.ValuesNotInFom, "Values not in FOM", "The value reads correctly, but the FOM doesn't list it."),
        new(ResultFilter.MissingParameters, "Missing parameters", "An interaction arrived without a parameter its class defines."),
        new(ResultFilter.Minor, "Minor", "The values read correctly, but padding isn't zero. Most systems ignore that, but a strict one may reject the message."),
    ];

    /// <summary>Whether anything is or was ignored, so that its total has to be in sight.</summary>
    public bool HasIgnored => Totals.Ignored > 0 || _ignored.Count > 0;

    /// <summary>What is ignored now, and then what was ignored earlier in the run, with how many messages had each.</summary>
    public IReadOnlyList<IgnoredIssueRow> IgnoredRows {
        get {
            Dictionary<IgnoredIssue, long> counts = CountIgnored();
            return
            [
                .. _ignored.Concat(counts.Keys.Except(_ignored)).Select(issue => new IgnoredIssueRow(
                    issue,
                    counts.GetValueOrDefault(issue).ToString("N0", CultureInfo.InvariantCulture),
                    counts.GetValueOrDefault(issue),
                    _saveIgnored is not null && _ignored.Contains(issue) ? () => StopIgnoring(issue) : null)),
            ];
        }
    }

    public RunTotals Totals => Session?.Totals ?? _savedTotals;

    /// <summary>How many messages of the chosen kind there were, kept or not.</summary>
    private long CountedOfShown => CountOf(Shown);

    public string NoticeCount => Notices.Count switch {
        0 => "RTI log",
        int count => Counted.Of(count, "notice", "notices") + (RtiLog.Length > 0 ? " and the RTI log" : ""),
    };

    public string RtiLog => Session?.RtiLog ?? "";

    public string DisconnectText => Session?.State == SessionState.Joining ? "Cancel" : "Disconnect";

    /// <summary>Whether joining is under way or has failed, so there is nothing to show but that.</summary>
    public bool IsJoining => Session?.State is SessionState.Joining or SessionState.Failed || (Session?.State == SessionState.Leaving && Session.RunId is null);

    public bool HasFailed => Session?.State == SessionState.Failed;

    /// <summary>Whether a live run ended for a reason the user should know.</summary>
    public bool HasEndedEarly => Session is { State: SessionState.Ended, Status: not "Disconnected" };

    public string EndedEarlyText => Session is null ? "" : $"The run has ended{(Session.IsSaved ? " and is saved" : "")}. {Session.Status}";

    /// <summary>Whether the chosen kind has no messages, whatever the filter text.</summary>
    public bool IsEmpty => !IsJoining && _view.Count == 0 && (Messages.Count == 0 || Filter.Length == 0);

    public string EmptyText =>
        Totals.Checked == 0 ? Session?.State == SessionState.Listening ? "Listening. No messages yet." : "No messages were received."
        // A FOM without datatypes checks nothing, and that must not read as good news.
        : Totals is { NothingWasChecked: true, Checked: 1 } ? "1 message received. It couldn't be fully checked, because the FOM doesn't fully describe its values."
        : Totals.NothingWasChecked ? $"{CountMessages(Totals.Checked)} received. None could be fully checked, because the FOM doesn't fully describe their values."
        : CountedOfShown > 0 ? $"{CountMessages(CountedOfShown)} {(CountedOfShown == 1 ? "was" : "were")} only counted, not kept, so there is nothing to show here."
        : Shown == ResultFilter.Minor || Totals.HasErrors ? $"{NoneOfShown}."
        : (Totals.Ignored > 0 ? $"{CountMessages(Totals.Checked)} checked. The only errors are the ones you ignore." : $"{CountMessages(Totals.Checked)} checked, no errors found.")
            + (Totals.Minor > 0 ? $" {Counted.Of(Totals.Minor, "has a minor problem", "have minor problems")}: choose Minor to see {(Totals.Minor == 1 ? "it" : "them")}." : "")
            + (Totals.NotChecked > 0 ? $" {Totals.NotChecked.ToString("N0", CultureInfo.InvariantCulture)} couldn't be fully checked." : "");

    public string ListFooter {
        get {
            if (_view.Count == 0) {
                return Messages.Count > 0 && Filter.Length > 0 ? "No messages match the filter"
                    : Totals.NothingWasChecked ? ""
                    : CountedOfShown > 0 ? $"{CountMessages(CountedOfShown)} counted, none kept"
                    : Totals.Ignored > 0 && Shown == ResultFilter.Errors ? "No other messages with errors"
                    : NoneOfShown;
            }

            string kept = $"{CountMessages(_view.Count)} kept";
            return Filter.Length == 0 && CountedOfShown > _view.Count
                    ? Shown == ResultFilter.Minor ? $"{kept}: the first of each kind. The rest are only counted." : $"{kept}. The rest are only counted, except new kinds of error."
                : InWords(_view.Count.ToString("N0", CultureInfo.InvariantCulture), _view.Count == 1) + (_view.Count == 1 ? "" : ", newest first");
        }
    }

    private string NoneOfShown => InWords("No", isOne: false);

    /// <summary>So many messages of the chosen kind, such as <c>61 messages with values not in FOM</c>.</summary>
    private string InWords(string count, bool isOne) {
        string messages = isOne ? "message" : "messages";
        return Shown switch {
            ResultFilter.Malformed => $"{count} malformed {messages}",
            ResultFilter.ValuesNotInFom => $"{count} {messages} with values not in FOM",
            ResultFilter.MissingParameters => $"{count} {messages} with missing parameters",
            ResultFilter.Minor => $"{count} {messages} with minor problems",
            _ => $"{count} {messages} with errors",
        };
    }

    public string Filter {
        get => _filter;
        set {
            if (SetProperty(ref _filter, value)) {
                RefreshList();
            }
        }
    }

    public ResultFilter Shown {
        get => _shown;
        private set {
            if (SetProperty(ref _shown, value)) {
                RefreshTabs();
                RefreshList();
            }
        }
    }

    public MessageRow? Selected {
        get => _selected;
        set {
            if (SetProperty(ref _selected, value)) {
                Details = value is not null && (Session?.Checker ?? _saved?.Fom.Checker) is { } checker ? new MessageDetails(checker, value, _saveIgnored is not null) : null;
            }
        }
    }

    public MessageDetails? Details {
        get => _details;
        private set => SetProperty(ref _details, value);
    }

    /// <summary>What came of the last export; empty before one.</summary>
    public string ExportResult {
        get => _exportResult;
        private set => SetProperty(ref _exportResult, value);
    }

    /// <summary>Lets go of the live run, which outlives this screen.</summary>
    public void Detach() {
        if (Session is { } session) {
            session.PropertyChanged -= OnSessionChanged;
        }
    }

    private static string CountMessages(long count) => Counted.Of(count, "message", "messages");

    private bool Shows(MessageRow row) =>
        Shown switch {
            ResultFilter.Malformed => row.Status == MessageStatus.Malformed,
            ResultFilter.ValuesNotInFom => row.Status == MessageStatus.ValueNotInFom,
            ResultFilter.MissingParameters => row.Status == MessageStatus.Incomplete,
            ResultFilter.Minor => row.Status == MessageStatus.Minor,
            _ => row.Message.HasErrors,
        }
        && (Filter.Length == 0 || row.Matches(Filter));

    private void Ignore(ProblemRow problem) {
        FederationMessage message = Selected!.Message.Message;
        if (IgnoreWindow.Ask(message, problem.Finding) is { } issue) {
            SetIgnored([.. _ignored, issue]);
        }
    }

    private void StopIgnoring(IgnoredIssue issue) => SetIgnored([.. _ignored.Where(ignored => ignored != issue)]);

    private void SetIgnored(IReadOnlyList<IgnoredIssue> issues) {
        long? sequence = Selected?.Message.Message.Sequence;
        int index = Selected is null ? -1 : _view.IndexOf(Selected);
        if (!_saveIgnored!(issues)) {
            return;
        }

        _ignored = issues;
        if (_saved is not null) {
            JudgeSaved(_saved);
        } else if (!ReferenceEquals(Session!.IgnoredIssues, issues)) {
            Session.Ignore(issues);   // the run is over, so nobody else keeps it up to date
        }

        // The rows are new. Stay on the message, or on its place in the list when it is gone.
        Selected = _view.Cast<MessageRow>().FirstOrDefault(row => row.Message.Message.Sequence == sequence)
            ?? (index >= 0 && _view.Count > 0 ? (MessageRow)_view.GetItemAt(Math.Min(index, _view.Count - 1)) : null);
        RefreshTabs();
        OnPropertyChanged(nameof(Totals), nameof(HasIgnored), nameof(IgnoredRows), nameof(IsEmpty), nameof(EmptyText), nameof(ListFooter));
    }

    /// <summary>Judges the saved messages by what is ignored now, starting from what each was counted as.</summary>
    private void JudgeSaved(SavedRun run) {
        var ignored = new IgnoredIssues(_ignored);
        RunTotals totals = run.Summary.Totals;
        var rows = new List<MessageRow>();
        foreach (SavedMessage saved in run.Messages.Reverse()) {
            CheckedMessage message = ignored.Apply(saved.Message);
            totals = totals.Rejudged(saved.CountedAs, message.Status);
            if (message.HasProblems) {
                rows.Add(new MessageRow(message));
            }
        }

        _savedTotals = totals;
        RefreshTabs();
        Messages.Replace(rows);
    }

    private Dictionary<IgnoredIssue, long> CountIgnored() {
        Dictionary<IgnoredIssue, long> counts = (Session?.IgnoredCounts ?? _saved!.Ignored).Where(count => count.Messages > 0).ToDictionary(count => count.Issue, count => count.Messages);
        if (_saved is not null) {
            // An issue ignored since the run has a count only in the saved messages. One ignored during it was counted then.
            var ignored = new IgnoredIssues(_ignored);
            foreach (IGrouping<IgnoredIssue, IgnoredIssue> found in _saved.Messages.SelectMany(saved => ignored.Apply(saved.Message).IgnoredIssues).GroupBy(issue => issue)) {
                counts[found.Key] = Math.Max(counts.GetValueOrDefault(found.Key), found.Count());
            }
        }

        return counts;
    }

    private long CountOf(ResultFilter kind) => kind switch {
        ResultFilter.Malformed => Totals.Malformed,
        ResultFilter.ValuesNotInFom => Totals.ValuesNotInFom,
        ResultFilter.MissingParameters => Totals.MissingParameters,
        ResultFilter.Minor => Totals.Minor,
        _ => Totals.Errors,
    };

    private void RefreshTabs() {
        foreach (ResultTab tab in Tabs) {
            tab.Count = CountOf(tab.Kind);
            tab.IsCurrent = tab.Kind == Shown;
        }
    }

    private void RefreshList() {
        _view.Refresh();
        OnPropertyChanged(nameof(IsEmpty), nameof(EmptyText), nameof(ListFooter));
    }

    private void Move(int by) {
        int index = Selected is null ? -1 : _view.IndexOf(Selected) + by;
        if (index >= 0 && index < _view.Count) {
            Selected = (MessageRow)_view.GetItemAt(index);
        }
    }

    private void Copy() {
        try {
            Clipboard.SetText(Details!.ToText());
        } catch (System.Runtime.InteropServices.COMException) {
            ExportResult = "Another program is using the clipboard. Try again.";
        }
    }

    private void Export() {
        var dialog = new SaveFileDialog { Title = "Export all kept messages", Filter = "CSV files (*.csv)|*.csv", FileName = $"{Name} errors.csv" };
        if (dialog.ShowDialog() != true) {
            return;
        }

        try {
            // With a byte order mark, which Excel needs to read the file as UTF-8.
            using var writer = new StreamWriter(dialog.FileName, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            string ignored = $"Not listed: {CountMessages(Totals.Ignored)} with only ignored errors ({string.Join("; ", CountIgnored().Keys.Select(issue => issue.Describe()))})";
            MessageReport.WriteCsv(writer, Messages.Select(row => row.Message), Totals.Ignored > 0 ? [ignored] : []);
            ExportResult = $"Exported {CountMessages(Messages.Count)}.";
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            ExportResult = $"Not exported: {ex.Message}";
        }
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e) {
        switch (e.PropertyName) {
            case nameof(CheckingSession.Totals):
                RefreshTabs();
                OnPropertyChanged(nameof(Totals), nameof(HasIgnored), nameof(EmptyText), nameof(ListFooter));
                break;
            case nameof(CheckingSession.State):
                OnPropertyChanged(nameof(IsJoining), nameof(HasFailed), nameof(HasEndedEarly), nameof(EndedEarlyText), nameof(IsEmpty), nameof(EmptyText), nameof(DisconnectText));
                DisconnectCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(CheckingSession.RtiLog):
                OnPropertyChanged(nameof(RtiLog), nameof(NoticeCount));
                break;
        }
    }
}
