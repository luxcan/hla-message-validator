using System.Text.RegularExpressions;

namespace HlaMessageValidator.Core.Federation;

/// <summary>The network settings in a MAK RID file.</summary>
/// <param name="Kind">Whether there is an rtiexec, or the file doesn't decide.</param>
/// <param name="Address">The rtiexec's address, or the multicast address without one; empty when it is found at run time or not decided.</param>
/// <param name="Port">The port that goes with <paramref name="Address"/>; empty when the file gives none.</param>
/// <param name="IsDiscovered">Whether the RTI looks for the rtiexec itself.</param>
public sealed partial record RidNetwork(RidNetworkKind Kind, string Address, string Port, bool IsDiscovered = false) {
    private static readonly RidNetwork s_leftToAssistant = new(RidNetworkKind.LeftToAssistant, "", "");

    /// <summary>Reads the settings from the file at <paramref name="path"/>.</summary>
    /// <exception cref="ListenerException">There is no file, or it can't be read.</exception>
    public static RidNetwork Read(string path) {
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ListenerException("No RID file is chosen. Choose Edit connection and select the one the federation uses.");
        }

        try {
            return Parse(File.ReadAllText(path));
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            throw new ListenerException($"The RID file can't be read: {ex.Message}");
        }
    }

    /// <summary>Reads the settings from the text of a RID file. Anything that isn't clear is left to the Assistant, never guessed.</summary>
    public static RidNetwork Parse(string text) {
        ArgumentNullException.ThrowIfNull(text);

        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in text.Split('\n')) {
            // The last setting of a name wins, as it does in the RTI.
            foreach (Match setting in Setting().Matches(WithoutComment(line))) {
                settings[setting.Groups["name"].Value] = setting.Groups["text"].Success ? setting.Groups["text"].Value : setting.Groups["value"].Value;
            }
        }

        if (!IsOn(settings, "RTI_configureConnectionWithRid")) {
            return s_leftToAssistant;
        }

        // Full compliance forces an rtiexec, whatever RTI_useRtiExec says.
        if (IsOn(settings, "RTI_forceFullCompliance") || IsOn(settings, "RTI_useRtiExec")) {
            return IsOn(settings, "RTI_mcastDiscoveryEnabled")
                ? new RidNetwork(RidNetworkKind.Rtiexec, "", "", IsDiscovered: true)
                : new RidNetwork(RidNetworkKind.Rtiexec, Value(settings, "RTI_tcpForwarderAddr"), Value(settings, "RTI_tcpPort"));
        }

        return settings.ContainsKey("RTI_useRtiExec")
            ? new RidNetwork(RidNetworkKind.NoRtiexec, Value(settings, "RTI_destAddrString"), Value(settings, "RTI_udpPort"))
            : s_leftToAssistant;
    }

    /// <summary>The settings in a few words, such as <c>rtiexec on 192.0.2.24, port 4000</c>.</summary>
    public string Describe() => Kind switch {
        RidNetworkKind.Rtiexec when IsDiscovered => "rtiexec, found automatically",
        RidNetworkKind.Rtiexec when Address.Length == 0 => "rtiexec, but the file gives no address",
        RidNetworkKind.Rtiexec when Address is "127.0.0.1" or "localhost" or "::1" => "rtiexec on this computer" + PortText,
        RidNetworkKind.Rtiexec => $"rtiexec on {Address}{PortText}",
        RidNetworkKind.NoRtiexec => $"no rtiexec{(Address.Length > 0 ? $", multicast {Address}" : "")}{PortText}",
        _ => "left to the RTI Assistant",
    };

    private string PortText => Port.Length > 0 ? $", port {Port}" : "";

    private static bool IsOn(Dictionary<string, string> settings, string name) => Value(settings, name) == "1";

    private static string Value(Dictionary<string, string> settings, string name) => settings.GetValueOrDefault(name, "");

    private static string WithoutComment(string line) {
        bool isQuoted = false;
        for (int i = 0; i < line.Length; i++) {
            if (line[i] == '"') {
                isQuoted = !isQuoted;
            } else if (line[i] == ';' && !isQuoted) {
                return line[..i];
            }
        }

        return line;
    }

    [GeneratedRegex("""\(\s*setqb?\s+(?<name>RTI_\w+)\s+(?:"(?<text>[^"]*)"|(?<value>[^\s()"]+))\s*\)""")]
    private static partial Regex Setting();
}
