using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The Past runs screen.</summary>
public sealed class RunsViewModel : ObservableObject {
    private const string AllConnections = "All connections";
    private static readonly string[] s_results = ["Any result", "With errors", "No errors found"];

    private readonly IReadOnlyList<RunRow> _runs;
    private string _connection = AllConnections;
    private string _result = s_results[0];

    public RunsViewModel(IReadOnlyList<RunRow> runs, string problem, Action<RunRow> open, Action<RunRow> delete) {
        _runs = runs;
        Problem = problem;
        Connections = [AllConnections, .. runs.Select(run => run.Connection).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];
        OpenCommand = new RelayCommand<RunRow>(row => open(row!));
        DeleteCommand = new RelayCommand<RunRow>(row => delete(row!), row => row is { IsLive: false });
    }

    /// <summary>Why the saved runs can't be read; empty when they can.</summary>
    public string Problem { get; }

    public IReadOnlyList<string> Connections { get; }

    public IReadOnlyList<string> Results => s_results;

    public string Connection {
        get => _connection;
        set {
            if (SetProperty(ref _connection, value)) {
                OnPropertyChanged(nameof(Runs));
                OnPropertyChanged(nameof(Footer));
            }
        }
    }

    public string Result {
        get => _result;
        set {
            if (SetProperty(ref _result, value)) {
                OnPropertyChanged(nameof(Runs));
                OnPropertyChanged(nameof(Footer));
            }
        }
    }

    public IReadOnlyList<RunRow> Runs =>
    [
        .. _runs.Where(run => (Connection == AllConnections || run.Connection == Connection)
            && (Result == s_results[0] || (Result == s_results[1] ? run.Totals.HasErrors : run.Totals is { HasErrors: false, NothingWasChecked: false, Ignored: 0 }))),
    ];

    public string Footer =>
        Problem.Length > 0 ? ""
        : _runs.Count == 0 ? "No runs yet. Connect to a federation and its run is saved here."
        : Runs.Count == 0 ? "No runs match these filters."
        : Counted.Of(Runs.Count, "run", "runs");

    public RelayCommand<RunRow> OpenCommand { get; }

    public RelayCommand<RunRow> DeleteCommand { get; }
}
