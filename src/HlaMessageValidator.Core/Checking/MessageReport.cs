using System.Globalization;

namespace HlaMessageValidator.Core.Checking;

/// <summary>Writes messages with problems as CSV, one row for each thing that is wrong.</summary>
public static class MessageReport {
    private static readonly string[] s_header =
    [
        "Message number", "Time received", "Result", "Kind", "Class", "Object name", "Sender", "Attribute or parameter", "Field",
        "Code", "Problem", "Reason", "Expected", "Received value", "First byte", "Bytes affected", "Value (hex)",
    ];

    /// <summary>Writes a header, the rows of <paramref name="messages"/>, and a line for each of <paramref name="remarks"/>.</summary>
    public static void WriteCsv(TextWriter writer, IEnumerable<CheckedMessage> messages, params IEnumerable<string> remarks) {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(remarks);

        WriteRow(writer, s_header);
        foreach (CheckedMessage message in messages) {
            FederationMessage received = message.Message;
            foreach (MessageFinding finding in message.Findings.Where(finding => finding.CanBeIgnored)) {
                FindingText words = FindingText.For(finding);
                byte[]? value = received.Members.FirstOrDefault(member => member.Name == finding.Member)?.Value;
                WriteRow(writer,
                [
                    Number(received.Sequence), received.ReceivedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                    ResultOf(finding),
                    received.Kind == MessageKind.Interaction ? "Interaction" : "Object", received.ClassName, received.ObjectName, received.Sender,
                    finding.Member, finding.FieldPath, finding.Code, words.Headline, words.Reason, FindingText.InBytes(finding.Expected ?? ""), FindingText.InBytes(finding.Actual ?? ""),
                    Number(finding.Offset), Number(finding.Length), value is null ? "" : Convert.ToHexStringLower(value),
                ]);
            }
        }

        foreach (string remark in remarks) {
            WriteRow(writer, [remark]);
        }
    }

    private static string ResultOf(MessageFinding finding) =>
        finding.IgnoredBy is not null ? "Ignored"
        : finding.Category switch {
            FindingCategory.Malformed => "Malformed",
            FindingCategory.ValueNotInFom => "Value not in FOM",
            FindingCategory.MissingParameter => "Missing parameters",
            _ => "Minor",
        };

    private static string Number(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";

    private static void WriteRow(TextWriter writer, IEnumerable<string> cells) => writer.WriteLine(string.Join(',', cells.Select(Escape)));

    private static string Escape(string cell) {
        // Text from the federation must not run as a formula when the file is opened in a spreadsheet.
        string safe = cell.Length > 0 && cell[0] is ('=' or '+' or '-' or '@') ? "'" + cell : cell;
        return safe.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + safe.Replace("\"", "\"\"") + "\"" : safe;
    }
}
