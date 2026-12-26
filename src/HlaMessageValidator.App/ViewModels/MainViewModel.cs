using System.IO;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.App.Views;
using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Configuration;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The window: which screen is open, the live run and the configuration.</summary>
public sealed class MainViewModel : ObservableObject {
    private const int RecentRuns = 3;

    private readonly AppConfigFile _file;
    private AppConfig _config;
    private object _screen;
    private Section _section;
    private CheckingSession? _session;
    private string _problem = "";

    public MainViewModel(AppConfigFile file, AppConfig config) {
        _file = file;
        _config = config;
        ConnectionsCommand = new RelayCommand(ShowConnections);
        RunsCommand = new RelayCommand(ShowRuns);
        SettingsCommand = new RelayCommand(ShowSettings);
        LiveCommand = new RelayCommand(ShowLive);
        DismissProblemCommand = new RelayCommand(() => Problem = "");
        _screen = this;
        ShowConnections();
    }

    public RelayCommand ConnectionsCommand { get; }

    public RelayCommand RunsCommand { get; }

    public RelayCommand SettingsCommand { get; }

    public RelayCommand LiveCommand { get; }

    public RelayCommand DismissProblemCommand { get; }

    /// <summary>The view model of the open screen.</summary>
    public object Screen {
        get => _screen;
        private set {
            (_screen as CheckingViewModel)?.Detach();
            SetProperty(ref _screen, value);
        }
    }

    public Section Section {
        get => _section;
        private set => SetProperty(ref _section, value);
    }

    /// <summary>The live run; null when there is none.</summary>
    public CheckingSession? Session {
        get => _session;
        private set => SetProperty(ref _session, value);
    }

    /// <summary>Something that went wrong outside any one screen; empty for nothing.</summary>
    public string Problem {
        get => _problem;
        private set => SetProperty(ref _problem, value);
    }

    /// <summary>Ends the live run before the window closes, so that the RTI isn't left with a dead federate.</summary>
    public Task ShutDownAsync() => Session?.StopAsync() ?? Task.CompletedTask;

    private void ShowConnections() {
        IReadOnlyList<RunSummary> runs = ReadRuns(out string problem);
        List<ConnectionCard> cards = [.. _config.Connections.Select(connection => new ConnectionCard(
            connection,
            runs.FirstOrDefault(run => run.Description.ConnectionId == connection.Id && run.Id != Session?.RunId),
            IsLive(connection),
            () => _ = ConnectAsync(connection),
            () => ShowSetup(connection)))];
        Section = Section.Connections;
        Screen = new ConnectionsViewModel(cards, [.. runs.Take(RecentRuns).Select(ToRow)], problem, () => ShowSetup(null), ShowRuns, OpenRun);
    }

    private void ShowRuns() {
        IReadOnlyList<RunSummary> runs = ReadRuns(out string problem);
        Section = Section.PastRuns;
        Screen = new RunsViewModel([.. runs.Select(ToRow)], problem, OpenRun, DeleteRun);
    }

    private void ShowSettings() {
        Section = Section.Settings;
        Screen = new SettingsViewModel(_config, change => SaveConfig(change(_config)));
    }

    private void ShowSetup(Connection? connection) {
        // A new connection most likely uses the same RTI as the last one.
        Connection start = connection ?? new Connection {
            RtiFolder = _config.Connections.LastOrDefault()?.RtiFolder ?? Environment.GetEnvironmentVariable("MAK_RTIDIR") ?? "",
            RidFile = _config.Connections.LastOrDefault()?.RidFile ?? Environment.GetEnvironmentVariable("RTI_RID_FILE") ?? "",
        };
        Section = Section.Connections;
        Screen = new SetupViewModel(start, Save, ShowConnections, connection is null ? null : () => DeleteConnection(connection));

        void Save(Connection changed, bool connect) {
            AppConfig config = _config.With(changed);
            if (!SaveConfig(config)) {
                return;
            }

            if (connect) {
                _ = ConnectAsync(config.Connections.First(saved => saved.Id == changed.Id));
            } else {
                ShowConnections();
            }
        }
    }

    private void ShowLive() {
        if (Session is not { } session) {
            return;
        }

        Connection connection = session.Connection;
        Section = Section.Connections;
        Screen = new CheckingViewModel(
            session,
            ShowConnections,
            disconnect: () => DisconnectAsync(session),
            tryAgain: () => _ = ConnectAsync(ConnectionWith(connection.Id) ?? connection),
            edit: () => ShowSetup(ConnectionWith(connection.Id)),
            issues => SaveIgnored(connection.Id, issues));
    }

    private bool IsLive(Connection connection) => Session is { IsActive: true } session && session.Connection.Id == connection.Id;

    private async Task ConnectAsync(Connection connection) {
        if (IsLive(connection)) {
            ShowLive();
            return;
        }

        if (Session is { IsActive: true } other) {
            if (!ConfirmWindow.Ask("Switch connection?", $"Disconnect from {other.Connection.Name} and connect to {connection.Name}?{(other.IsSaved ? " The run so far is saved." : "")}", "Switch connection")) {
                return;
            }

            await other.StopAsync();
        }

        var session = new CheckingSession(connection, _file.Folder, _config.MessageLimit);
        session.Finished += OnSessionFinished;
        session.SavingFailed += reason => Problem = reason;
        Session = session;
        ShowLive();
        await session.StartAsync();
    }

    private async Task DisconnectAsync(CheckingSession session) {
        await session.StopAsync();

        // The user may have gone to another screen while the federation was being left.
        if (Screen is CheckingViewModel checking && ReferenceEquals(checking.Session, session)) {
            ShowConnections();
        }
    }

    private void OnSessionFinished(object? sender, EventArgs e) {
        if (!ReferenceEquals(sender, Session)) {
            return;
        }

        // The screen that shows the run, if it is open, keeps it. The top bar no longer needs it.
        Session = null;
        if (Screen is ConnectionsViewModel) {
            ShowConnections();
        }
    }

    private void OpenRun(RunRow row) {
        if (row.IsLive) {
            ShowLive();
            return;
        }

        try {
            if (RunStore.Open(_file.Folder).Load(row.Run.Id) is not { } run) {
                Problem = "That run no longer exists.";
                ShowRuns();
                return;
            }

            Section = Section.PastRuns;
            string id = run.Summary.Description.ConnectionId;
            Screen = new CheckingViewModel(run, ConnectionWith(id)?.IgnoredIssues, issues => SaveIgnored(id, issues), ShowRuns);
        } catch (Exception ex) when (ex is RunStoreException or FomLoadException) {
            Problem = $"The run can't be opened. {ex.Message}";
        }
    }

    private void DeleteRun(RunRow row) {
        if (!ConfirmWindow.Ask("Delete run?", $"Delete the {row.Connection} run ({row.Started})? Its saved messages are deleted too, and this can't be undone.", "Delete run", isDestructive: true)) {
            return;
        }

        try {
            RunStore.Open(_file.Folder).Delete(row.Run.Id);
        } catch (RunStoreException ex) {
            Problem = $"The run wasn't deleted. {ex.Message}";
        }

        ShowRuns();
    }

    private void DeleteConnection(Connection connection) {
        if (ConfirmWindow.Ask("Delete connection?", $"Delete {connection.Name}? Its past runs are kept.", "Delete connection", isDestructive: true)
            && SaveConfig(_config.Without(connection.Id))) {
            ShowConnections();
        }
    }

    private RunRow ToRow(RunSummary run) {
        bool isLive = Session is { IsActive: true } session && session.RunId == run.Id;
        return new RunRow(isLive ? run with { Totals = Session!.Totals } : run, isLive);
    }

    private IReadOnlyList<RunSummary> ReadRuns(out string problem) {
        problem = "";
        if (!File.Exists(Path.Combine(_file.Folder, "runs.db"))) {
            return [];   // nothing saved yet, so nothing to create either
        }

        try {
            return RunStore.Open(_file.Folder).List();
        } catch (RunStoreException ex) {
            problem = ex.Message;
            return [];
        }
    }

    private Connection? ConnectionWith(string id) => _config.Connections.FirstOrDefault(connection => connection.Id == id);

    private bool SaveIgnored(string id, IReadOnlyList<IgnoredIssue> issues) {
        if (ConnectionWith(id) is not { } connection || !SaveConfig(_config.With(connection with { IgnoredIssues = issues }))) {
            return false;
        }

        if (Session is { } session && session.Connection.Id == id) {
            session.Ignore(issues);
        }

        return true;
    }

    private bool SaveConfig(AppConfig config) {
        try {
            _file.Save(config);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Problem = $"The change wasn't saved: {ex.Message} Check that you can write to the app's folder.";
            return false;
        }

        _config = config;
        return true;
    }
}
