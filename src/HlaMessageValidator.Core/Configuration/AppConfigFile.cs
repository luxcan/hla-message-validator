using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace HlaMessageValidator.Core.Configuration;

/// <summary>Reads and writes <c>config.json</c>.</summary>
public sealed class AppConfigFile(string path) {
    private static readonly JsonSerializerOptions s_options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>The folder the file is in: the app's own, which holds <c>runs.db</c> too.</summary>
    public string Folder { get; } = Path.GetDirectoryName(Path.GetFullPath(path))!;

    /// <summary>
    /// Reads the configuration, or gives the defaults when there is no file. A file that can't be understood is kept
    /// beside the new one as <c>config.damaged.json</c>, so that nothing the user entered is lost.
    /// </summary>
    /// <exception cref="IOException">The file exists but can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not read the file.</exception>
    public AppConfig Load() {
        if (!File.Exists(path)) {
            return new AppConfig();
        }

        string text = File.ReadAllText(path);
        try {
            JsonObject content = JsonNode.Parse(text) as JsonObject ?? throw new JsonException("The file isn't a JSON object.");
            AppConfig config = content.ContainsKey(nameof(AppConfig.Connections)) || !content.ContainsKey(nameof(Connection.FederationName))
                ? content.Deserialize<AppConfig>(s_options)!
                : FromSingleConnection(content);
            return config with { MessageLimit = Math.Clamp(config.MessageLimit, AppConfig.LowestMessageLimit, AppConfig.HighestMessageLimit) };
        } catch (JsonException) {
            File.Move(path, Path.ChangeExtension(path, ".damaged.json"), overwrite: true);
            return new AppConfig();
        }
    }

    /// <summary>Writes the configuration. A crash part-way leaves the old file as it was.</summary>
    /// <exception cref="IOException">The file can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder is read-only for this user.</exception>
    public void Save(AppConfig config) {
        string temporary = path + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(config, s_options));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Reads the file of the first version, which held the settings of one connection and nothing else.</summary>
    private static AppConfig FromSingleConnection(JsonObject content) {
        Connection connection = content.Deserialize<Connection>(s_options)!;
        return connection.FederationName.Length == 0 ? new AppConfig() : new AppConfig().With(connection);
    }
}
