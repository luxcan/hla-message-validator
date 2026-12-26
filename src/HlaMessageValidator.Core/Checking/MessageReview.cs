using System.Globalization;
using System.Text;
using Lxn.Hla.Fom.Model;
using Lxn.Hla.Fom.Wire;

namespace HlaMessageValidator.Core.Checking;

/// <summary>A whole message with each attribute or parameter decoded and judged.</summary>
public sealed class MessageReview {
    private const int MostFields = 1000;

    /// <summary>Reviews <paramref name="message"/> with the checker that checked it.</summary>
    public MessageReview(FomMessageChecker checker, CheckedMessage message) {
        ArgumentNullException.ThrowIfNull(checker);
        ArgumentNullException.ThrowIfNull(message);

        Message = message;
        FederationMessage received = message.Message;
        Problem = message.Findings.FirstOrDefault(finding => finding.Category == FindingCategory.Malformed && finding.Member.Length == 0);
        Members =
        [
            .. received.Members.Select(member => Review(checker, message, member)),
            .. message.Findings
                .Where(finding => finding.Category == FindingCategory.MissingParameter)
                .Select(finding => new ReviewedMember(finding.Member, checker.DatatypeOf(received, finding.Member), finding.IsError ? ReviewResult.Missing : ReviewResult.Ignored, [], [], [finding])),
        ];
    }

    /// <summary>The message.</summary>
    public CheckedMessage Message { get; }

    /// <summary>What is wrong with the message as a whole, such as a class the FOM doesn't have; null when only its values are judged.</summary>
    public MessageFinding? Problem { get; }

    /// <summary>The values it carried, in order, then the parameters it should have carried too.</summary>
    public IReadOnlyList<ReviewedMember> Members { get; }

    /// <summary>The last part of a class's full name.</summary>
    public static string ShortName(string className) {
        ArgumentNullException.ThrowIfNull(className);
        return className[(className.LastIndexOf('.') + 1)..];
    }

    /// <summary>What is wrong with <paramref name="message"/>, in one line for a list. Ignored issues are left out.</summary>
    public static string Summarise(CheckedMessage message) {
        ArgumentNullException.ThrowIfNull(message);

        List<MessageFinding> wrong = message.Status == MessageStatus.Minor
            ? [.. message.Findings.Where(finding => finding.IsMinor)]
            // The most serious first, for when one attribute has both.
            : [.. message.Findings.Where(finding => finding.IsError && finding.Category != FindingCategory.MissingParameter).OrderByDescending(finding => finding.Category)];
        List<string> members = [.. wrong.Select(finding => finding.Member).Distinct()];
        if (members.Count == 1) {
            string headline = FindingText.For(wrong[0]).Headline;
            return members[0].Length == 0 ? headline : $"{members[0]}: {headline}";
        }

        if (members.Count > 0) {
            string noun = message.Message.Kind == MessageKind.Interaction ? "parameters" : "attributes";
            return $"{members.Count} {noun}: {string.Join(", ", members)}";
        }

        return "Missing " + string.Join(", ", message.Findings.Where(finding => finding.IsError && finding.Category == FindingCategory.MissingParameter).Select(finding => finding.Member));
    }

    /// <summary>The review as text, for pasting into a report.</summary>
    public string ToText() {
        FederationMessage received = Message.Message;
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Message #{received.Sequence}, {received.ReceivedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss.fff}, {received.ClassName}");
        text.Append(received.ObjectName.Length > 0 ? $", object {received.ObjectName}" : "").AppendLine(received.Sender.Length > 0 ? $", from {received.Sender}" : "");
        if (Problem is not null) {
            text.AppendLine(TextOf(Problem, FindingText.For(Problem)));
        }

        foreach (ReviewedMember member in Members) {
            string value = string.Join(", ", member.Fields.Select(field => field.Name.Length > 0 ? $"{field.Name} {field.Value}" : field.Value));
            text.AppendLine().Append(member.Name).Append(member.Datatype.Length > 0 ? $" ({member.Datatype})" : "").AppendLine(value.Length > 0 ? $": {value}" : "");
            foreach (RepeatedFinding repeated in RepeatedFinding.Group(member.Findings)) {
                text.Append("  ").AppendLine(TextOf(repeated.Finding, repeated.Words));
            }

            if (member.Bytes.Length > 0) {
                text.AppendLine($"  {Convert.ToHexStringLower(member.Bytes)}");
            }
        }

        return text.ToString();
    }

    private static string TextOf(MessageFinding finding, FindingText words) =>
        $"{(finding.IgnoredBy is not null ? "Ignored: " : finding.IsMinor ? "Minor: " : "")}{words.Headline}.{(words.Reason.Length > 0 ? " " : "")}{words.Reason} [{finding.Code}]";

    private static ReviewedMember Review(FomMessageChecker checker, CheckedMessage message, MessageMember member) {
        List<MessageFinding> findings = [.. message.Findings.Where(finding => finding.Member == member.Name && finding.Category != FindingCategory.Note)];
        ReviewResult result = findings.Any(finding => finding.IsError && !finding.IsValueNotInFom) ? ReviewResult.Malformed
            : findings.Any(finding => finding.IsValueNotInFom) ? ReviewResult.ValueNotInFom
            : findings.Any(finding => finding.IsMinor) ? ReviewResult.Minor
            : findings.Any(finding => finding.IgnoredBy is not null) ? ReviewResult.Ignored
            : findings.Count > 0 || message.Findings.Any(finding => finding.Code == FindingCodes.ClassNotInFom) ? ReviewResult.NotChecked
            : ReviewResult.Valid;

        var fields = new List<ReviewedField>();
        if (checker.Decode(message.Message, member) is { } decoded) {
            Add(decoded.Value, member.Name, findings, fields);
        }

        return new ReviewedMember(member.Name, checker.DatatypeOf(message.Message, member.Name), result, fields, member.Value, findings);
    }

    private static void Add(WireValue value, string member, List<MessageFinding> findings, List<ReviewedField> fields) {
        if (fields.Count >= MostFields) {
            return;
        }

        bool hasFields = value.Children.Count > 0 && !value.TryGetText(out _);
        if (hasFields) {
            foreach (WireValue child in value.Children) {
                Add(child, member, findings, fields);
            }

            return;
        }

        string name = value.FieldPath.Length > member.Length ? value.FieldPath[member.Length..].TrimStart('.') : "";
        List<MessageFinding> faults = [.. findings.Where(finding => finding.Category is FindingCategory.Malformed or FindingCategory.ValueNotInFom && finding.FieldPath == value.FieldPath
            // Extra bytes are beside the value, not in it.
            && finding.Code != "WIRE2002")];
        fields.Add(new ReviewedField(name, TextOf(value, faults.FirstOrDefault()), faults.Any(fault => fault.IsError),
            faults.Any(fault => fault.IsValueNotInFom) && !faults.Any(fault => fault.IsError && !fault.IsValueNotInFom)));
    }

    private static string TextOf(WireValue value, MessageFinding? fault) {
        if (value.IsOpaque) {
            return value.Length == 0 && fault is not null ? "missing" : fault is not null ? "can't be read" : "not decoded";
        }

        // An empty text would look like a value that was forgotten.
        string text = value.GetDisplayText();
        return value.Enumerator is EnumeratorValue enumerator ? $"{enumerator.Name} ({text})"
            : fault?.Code == FindingCodes.ValueNotInFom ? $"{text} (not in the FOM)"
            : text.Length == 0 ? "empty" : text;
    }
}
