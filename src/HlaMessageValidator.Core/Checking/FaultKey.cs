using System.Text.RegularExpressions;

namespace HlaMessageValidator.Core.Checking;

/// <summary>Identifies a fault, so that the same one in many messages can be recognised.</summary>
public sealed partial record FaultKey(MessageKind Kind, string ClassName, string Sender, string Code, string FieldPath) {
    /// <summary>The key of <paramref name="finding"/> in <paramref name="message"/>.</summary>
    public static FaultKey For(FederationMessage message, MessageFinding finding) {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(finding);
        return new FaultKey(message.Kind, message.ClassName, message.Sender, finding.Code, AnyPosition(finding.FieldPath));
    }

    /// <summary><paramref name="fieldPath"/> with <c>[]</c> for each position in a list.</summary>
    internal static string AnyPosition(string fieldPath) => ArrayIndex().Replace(fieldPath, "[]");

    // The same fault in elements 3 and 7 of an array is one fault.
    [GeneratedRegex(@"\[\d+\]")]
    private static partial Regex ArrayIndex();
}
