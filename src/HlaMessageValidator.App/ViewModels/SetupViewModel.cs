using System.Collections.ObjectModel;
using System.IO;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Configuration;
using HlaMessageValidator.Core.Federation;
using HlaMessageValidator.Core.Runs;
using Microsoft.Win32;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The screen that sets up a connection.</summary>
public sealed class SetupViewModel : ObservableObject {
    private readonly Connection _original;
    private readonly Action<Connection, bool> _save;
    private string _federationName;
    private string _federateName;
    private string _rtiFolder;
    private string _ridFile;
    private bool _hasRtiexec;
    private bool _requestCurrentValues;
    private string _hlaVersion;
    private string _fomSummary = "";
    private string _fomProblem = "";
    private string _network = "";
    private bool _asksForRtiexec;
    private bool _showsProblems;
    private bool _isReadingFom;
    private bool _showsRules;

    /// <param name="connection">The connection to change, or a new one.</param>
    /// <param name="save">Saves the connection, and connects when the second argument is true.</param>
    /// <param name="cancel">Goes back without saving.</param>
    /// <param name="delete">Asks, then deletes; null for a new connection.</param>
    public SetupViewModel(Connection connection, Action<Connection, bool> save, Action cancel, Action? delete) {
        ArgumentNullException.ThrowIfNull(connection);

        _original = connection;
        _save = save;
        _federationName = connection.FederationName;
        _federateName = connection.FederateName;
        _rtiFolder = connection.RtiFolder;
        _ridFile = connection.RidFile;
        _hasRtiexec = connection.HasRtiexec;
        _requestCurrentValues = connection.RequestCurrentValues;
        _hlaVersion = connection.HlaVersion;
        FomFiles = new ObservableCollection<string>(connection.FomFiles);
        IgnoredIssues = [.. connection.IgnoredIssues.Select(ToRow)];
        IgnoredIssues.CollectionChanged += (_, _) => OnPropertyChanged(nameof(RulesHint));
        CanDelete = delete is not null;

        ShowConfigurationCommand = new RelayCommand(() => ShowsRules = false);
        ShowRulesCommand = new RelayCommand(() => ShowsRules = true);
        AddFilesCommand = new AsyncRelayCommand(AddFilesAsync);
        RemoveFileCommand = new RelayCommand<string>(RemoveFile);
        BrowseRidCommand = new RelayCommand(BrowseRid);
        BrowseRtiCommand = new RelayCommand(BrowseRti);
        CancelCommand = new RelayCommand(cancel);
        SaveCommand = new RelayCommand(() => Save(connect: false), () => !_isReadingFom);
        SaveAndConnectCommand = new RelayCommand(() => Save(connect: true), () => !_isReadingFom);
        DeleteCommand = new RelayCommand(delete ?? (() => { }));

        ReadRid();
        _ = ReadFomAsync();
    }

    public string Title => CanDelete ? _original.Name : "Set up a connection";

    public bool CanDelete { get; }

    public ObservableCollection<string> FomFiles { get; }

    /// <summary>What stays ignored once the connection is saved.</summary>
    public ObservableCollection<IgnoredIssueRow> IgnoredIssues { get; }

    public string RulesHint => IgnoredIssues.Count == 0
        ? "No rules yet. To add one, choose Ignore beside an error while checking or in a past run."
        : "Errors you accept, for this connection only. Messages with only these errors are counted, but not listed or saved. To add a rule, choose Ignore beside an error.";

    /// <summary>Whether the Ignore Rules tab is open, and not Configuration.</summary>
    public bool ShowsRules {
        get => _showsRules;
        private set => SetProperty(ref _showsRules, value);
    }

    public RelayCommand ShowConfigurationCommand { get; }

    public RelayCommand ShowRulesCommand { get; }

    public AsyncRelayCommand AddFilesCommand { get; }

    public RelayCommand<string> RemoveFileCommand { get; }

    public RelayCommand BrowseRidCommand { get; }

    public RelayCommand BrowseRtiCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand SaveCommand { get; }

    public RelayCommand SaveAndConnectCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public string FederationName {
        get => _federationName;
        set => Set(ref _federationName, value, nameof(FederationNameProblem));
    }

    public string FederateName {
        get => _federateName;
        set => Set(ref _federateName, value, nameof(FederateNameProblem));
    }

    public string RtiFolder {
        get => _rtiFolder;
        set => Set(ref _rtiFolder, value, nameof(RtiFolderProblem));
    }

    public string RidFile {
        get => _ridFile;
        set {
            if (Set(ref _ridFile, value, nameof(RidFileProblem))) {
                ReadRid();
            }
        }
    }

    public bool HasRtiexec {
        get => _hasRtiexec;
        set => SetProperty(ref _hasRtiexec, value);
    }

    public bool RequestCurrentValues {
        get => _requestCurrentValues;
        set => SetProperty(ref _requestCurrentValues, value);
    }

    /// <summary>What was read from the FOM files.</summary>
    public string FomSummary {
        get => _fomSummary;
        private set => SetProperty(ref _fomSummary, value);
    }

    /// <summary>The network settings the RID file holds; empty when it doesn't decide them.</summary>
    public string Network {
        get => _network;
        private set => SetProperty(ref _network, value);
    }

    /// <summary>Whether the RID file leaves the network to the RTI Assistant, so the user has to say if there is an rtiexec.</summary>
    public bool AsksForRtiexec {
        get => _asksForRtiexec;
        private set => SetProperty(ref _asksForRtiexec, value);
    }

    // Problems stay quiet until the first try to save, so that an empty form doesn't greet the user in red.
    public string FederationNameProblem => Problem(FederationName.Trim().Length == 0, "Enter the federation name.");

    public string FederateNameProblem => Problem(FederateName.Trim().Length == 0, "Enter a federate name.");

    public string RtiFolderProblem => Problem(!Directory.Exists(Path.Combine(RtiFolder.Trim(), "bin")), "Choose the MAK RTI folder, the one that contains the bin folder.");

    public string RidFileProblem => Problem(!File.Exists(RidFile.Trim()), "Choose a RID file that exists.");

    public string FomProblem => _fomProblem.Length > 0 ? _fomProblem : Problem(FomFiles.Count == 0, "Add the FOM files the federation uses.");

    private string Problem(bool isWrong, string text) => _showsProblems && isWrong ? text : "";

    private bool Set(ref string field, string value, string problem, [System.Runtime.CompilerServices.CallerMemberName] string? name = null) {
        if (!SetProperty(ref field, value, name)) {
            return false;
        }

        OnPropertyChanged(problem);
        return true;
    }

    private void Save(bool connect) {
        _showsProblems = true;
        OnPropertyChanged(nameof(FederationNameProblem), nameof(FederateNameProblem), nameof(RtiFolderProblem), nameof(RidFileProblem), nameof(FomProblem));
        if (new[] { FederationNameProblem, FederateNameProblem, RtiFolderProblem, RidFileProblem, FomProblem }.Any(problem => problem.Length > 0)) {
            ShowsRules = false;   // the problems are on the other tab
            return;
        }

        _save(_original with {
            FederationName = FederationName.Trim(),
            FederateName = FederateName.Trim(),
            FomFiles = [.. FomFiles],
            HlaVersion = _hlaVersion,
            RtiFolder = RtiFolder.Trim(),
            RidFile = RidFile.Trim(),
            HasRtiexec = HasRtiexec,
            RequestCurrentValues = RequestCurrentValues,
            IgnoredIssues = [.. IgnoredIssues.Select(row => row.Issue)],
        }, connect);
    }

    private IgnoredIssueRow ToRow(IgnoredIssue issue) =>
        new(issue, RunText.Date(issue.AddedAt.LocalDateTime, DateTime.Now), issue.AddedAt, () => IgnoredIssues.Remove(IgnoredIssues.First(row => row.Issue == issue)));

    /// <summary>Points out the issues that can't occur, because the FOM has no such class.</summary>
    private void MarkUnknownClasses(FomMessageChecker checker) {
        HashSet<string> classes = [.. checker.ObjectClasses.Concat(checker.InteractionClasses).Select(known => known.Name)];
        foreach (IgnoredIssueRow row in IgnoredIssues) {
            row.IsClassUnknown = row.Issue.Code != FindingCodes.ClassNotInFom && !classes.Contains(row.Issue.ClassName);
        }
    }

    private async Task AddFilesAsync() {
        var dialog = new OpenFileDialog {
            Title = "Add FOM files",
            Filter = "FOM files (*.xml;*.fed;*.omt;*.omd)|*.xml;*.fed;*.omt;*.omd|All files|*.*",
            Multiselect = true,
        };
        if (dialog.ShowDialog() != true) {
            return;
        }

        foreach (string file in dialog.FileNames.Except(FomFiles, StringComparer.OrdinalIgnoreCase).ToList()) {
            FomFiles.Add(file);
        }

        await ReadFomAsync();
    }

    private void RemoveFile(string? file) {
        if (file is not null && FomFiles.Remove(file)) {
            _ = ReadFomAsync();
        }
    }

    private async Task ReadFomAsync() {
        string[] files = [.. FomFiles];
        SetFom("", "");
        if (files.Length == 0) {
            return;
        }

        _isReadingFom = true;
        FomSummary = "Reading the FOM";
        try {
            LoadedFom fom = await Task.Run(() => LoadedFom.Load(files));
            if (files.SequenceEqual(FomFiles)) {
                _hlaVersion = fom.Version == Core.Federation.HlaVersion.Hla13 ? "HLA 1.3" : "HLA Evolved";
                MarkUnknownClasses(fom.Checker);
                string problems = fom.Problems.Count switch {
                    0 => "",
                    1 => ". 1 FOM problem, shown as a notice when you connect",
                    int count => $". {count:N0} FOM problems, shown as notices when you connect",
                };
                SetFom($"{_hlaVersion}, {Counted.Of(fom.Checker.ObjectClasses.Count, "object class", "object classes")}, {Counted.Of(fom.Checker.InteractionClasses.Count, "interaction class", "interaction classes")}{problems}", "");
            }
        } catch (FomLoadException ex) {
            if (files.SequenceEqual(FomFiles)) {
                SetFom("", ex.Message);
            }
        } finally {
            if (files.SequenceEqual(FomFiles)) {
                _isReadingFom = false;
                SaveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private void SetFom(string summary, string problem) {
        FomSummary = summary;
        _fomProblem = problem;
        OnPropertyChanged(nameof(FomProblem));
    }

    private void ReadRid() {
        Network = "";
        AsksForRtiexec = false;
        string path = RidFile.Trim();
        if (!File.Exists(path)) {
            return;
        }

        try {
            RidNetwork network = RidNetwork.Read(path);
            AsksForRtiexec = network.Kind == RidNetworkKind.LeftToAssistant;
            Network = AsksForRtiexec ? "" : $"From this file: {network.Describe()}";
        } catch (ListenerException ex) {
            Network = ex.Message;
        }
    }

    private void BrowseRid() {
        var dialog = new OpenFileDialog { Title = "Choose the RID file", Filter = "RID files (*.mtl;*.rid)|*.mtl;*.rid|All files|*.*" };
        if (dialog.ShowDialog() == true) {
            RidFile = dialog.FileName;
        }
    }

    private void BrowseRti() {
        var dialog = new OpenFolderDialog { Title = "Choose the MAK RTI folder", InitialDirectory = Directory.Exists(RtiFolder) ? RtiFolder : "" };
        if (dialog.ShowDialog() == true) {
            RtiFolder = dialog.FolderName;
        }
    }
}
