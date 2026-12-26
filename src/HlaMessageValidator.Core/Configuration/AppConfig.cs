namespace HlaMessageValidator.Core.Configuration;

/// <summary>Everything the app remembers apart from the runs.</summary>
public sealed record AppConfig {
    /// <summary>The fewest and most messages the user can choose to keep for a run.</summary>
    public const int LowestMessageLimit = 1, HighestMessageLimit = 1_000_000;

    public IReadOnlyList<Connection> Connections { get; init; } = [];

    public AppTheme Theme { get; init; }

    /// <summary>How many messages with errors are kept for one run before only new faults are.</summary>
    public int MessageLimit { get; init; } = 10_000;

    /// <summary>This configuration with <paramref name="connection"/> added, or in place of the one with the same id. It gets a unique name, and keeps that for as long as it is for the same federation.</summary>
    public AppConfig With(Connection connection) {
        ArgumentNullException.ThrowIfNull(connection);

        Connection? before = Connections.FirstOrDefault(existing => existing.Id == connection.Id);
        bool keepsName = before is { Name.Length: > 0 } && before.FederationName == connection.FederationName;
        Connection named = connection with { Name = keepsName ? before!.Name : UniqueName(connection) };
        return this with {
            Connections = before is not null
                ? [.. Connections.Select(existing => existing.Id == connection.Id ? named : existing)]
                : [.. Connections, named],
        };
    }

    /// <summary>This configuration without the connection that has <paramref name="id"/>.</summary>
    public AppConfig Without(string id) => this with { Connections = [.. Connections.Where(connection => connection.Id != id)] };

    private string UniqueName(Connection connection) {
        var taken = Connections.Where(existing => existing.Id != connection.Id).Select(existing => existing.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = connection.FederationName;
        for (int number = 2; taken.Contains(name); number++) {
            name = $"{connection.FederationName} ({number})";
        }

        return name;
    }
}
