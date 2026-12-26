using System.Text;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Federation;

/// <summary>
/// The line protocol between this app and a listener process: a verb and its fields, separated by tabs.
/// Backslash, tab and line breaks inside a field are escaped. The listeners' side is <c>listener_io.h</c>.
/// </summary>
public static class ListenerProtocol {
    /// <summary>Tells the listener to leave the federation and exit.</summary>
    public const string Quit = "QUIT";

    /// <summary>Tells the listener that every subscription has been sent.</summary>
    public const string Start = "START";

    /// <summary>The command that joins a federation.</summary>
    /// <param name="settings">What to join, and how.</param>
    /// <param name="fomFiles">With an rtiexec, the modules to offer on joining; without one, the FOM files that describe the federation.</param>
    public static string Join(ListenerSettings settings, IEnumerable<string> fomFiles) {
        ArgumentNullException.ThrowIfNull(settings);
        return Format(["JOIN", settings.FederationName, settings.FederateName, Flag(settings.RequestCurrentValues), Flag(!settings.HasRtiexec), .. fomFiles]);
    }

    /// <summary>The command that subscribes to a class and all its members.</summary>
    public static string Subscribe(CheckedClass checkedClass) {
        ArgumentNullException.ThrowIfNull(checkedClass);
        return Format([checkedClass.Kind == MessageKind.Interaction ? "INTERACTION" : "OBJECT", checkedClass.Name, .. checkedClass.MemberNames]);
    }

    /// <summary>Reads a line from a listener.</summary>
    /// <exception cref="FormatException">The line is not part of the protocol.</exception>
    public static ListenerEvent Parse(string line) {
        ArgumentNullException.ThrowIfNull(line);

        string[] fields = [.. line.Split('\t').Select(Unescape)];
        return fields switch {
            ["JOINED"] => new ListenerEvent.Joined(),
            ["LISTENING"] => new ListenerEvent.Listening(),
            ["ABSENT", "OBJECT", string name, string member] => new ListenerEvent.NotInFederation(MessageKind.ObjectUpdate, name, member),
            ["ABSENT", "INTERACTION", string name, string member] => new ListenerEvent.NotInFederation(MessageKind.Interaction, name, member),
            ["UPDATE", string name, string instance, string sender, string time, .. string[] members] =>
                new ListenerEvent.Received(MessageKind.ObjectUpdate, name, instance, sender, time, Members(members, line)),
            ["INTERACTION", string name, string sender, string time, .. string[] members] =>
                new ListenerEvent.Received(MessageKind.Interaction, name, "", sender, time, Members(members, line)),
            ["PROBLEM", string text] => new ListenerEvent.Problem(text, IsFatal: false),
            ["FATAL", string text] => new ListenerEvent.Problem(text, IsFatal: true),
            _ => throw Unreadable(line),
        };
    }

    private static MessageMember[] Members(string[] fields, string line) {
        if (fields.Length % 2 != 0) {
            throw Unreadable(line);
        }

        var members = new MessageMember[fields.Length / 2];
        for (int i = 0; i < members.Length; i++) {
            members[i] = new MessageMember(fields[2 * i], Convert.FromHexString(fields[(2 * i) + 1]));
        }

        return members;
    }

    private static FormatException Unreadable(string line) =>
        new($"Something the app received couldn't be read, so it was skipped: {(line.Length > 200 ? line[..200] + " (cut off)" : line)}");

    private static string Flag(bool value) => value ? "1" : "0";

    private static string Format(IEnumerable<string> fields) => string.Join('\t', fields.Select(Escape));

    private static string Escape(string field) =>
        field.Replace("\\", @"\\").Replace("\t", @"\t").Replace("\r", @"\r").Replace("\n", @"\n");

    private static string Unescape(string field) {
        if (!field.Contains('\\')) {
            return field;
        }

        var text = new StringBuilder(field.Length);
        for (int i = 0; i < field.Length; i++) {
            if (field[i] != '\\' || i == field.Length - 1) {
                text.Append(field[i]);
                continue;
            }

            i++;
            text.Append(field[i] switch { 't' => '\t', 'r' => '\r', 'n' => '\n', char other => other });
        }

        return text.ToString();
    }
}
