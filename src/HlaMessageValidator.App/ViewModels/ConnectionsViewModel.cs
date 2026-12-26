using HlaMessageValidator.App.Infrastructure;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The Connections screen.</summary>
public sealed class ConnectionsViewModel(
    IReadOnlyList<ConnectionCard> cards, IReadOnlyList<RunRow> recentRuns, string runsProblem, Action add, Action showRuns, Action<RunRow> open) {
    public IReadOnlyList<ConnectionCard> Cards => cards;

    public bool IsFirstStart => cards.Count == 0;

    public IReadOnlyList<RunRow> RecentRuns => recentRuns;

    public bool HasRuns => recentRuns.Count > 0;

    /// <summary>Why the saved runs can't be read; empty when they can.</summary>
    public string RunsProblem => runsProblem;

    public RelayCommand AddCommand { get; } = new(add);

    public RelayCommand ShowRunsCommand { get; } = new(showRuns);

    public RelayCommand<RunRow> OpenCommand { get; } = new(row => open(row!));
}
