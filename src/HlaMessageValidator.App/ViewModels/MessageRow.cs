using System.Globalization;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>One message in the list.</summary>
public sealed class MessageRow {
    public MessageRow(CheckedMessage message) {
        ArgumentNullException.ThrowIfNull(message);

        FederationMessage received = message.Message;
        Message = message;
        IsInteraction = received.Kind == MessageKind.Interaction;
        string className = MessageReview.ShortName(received.ClassName);
        Number = "#" + received.Sequence.ToString("N0", CultureInfo.InvariantCulture);
        Name = IsInteraction ? className : received.ObjectName.Length > 0 ? received.ObjectName : "(no name)";
        Kind = IsInteraction ? "Interaction" : className;
        FullClassName = received.ClassName;
        Time = received.ReceivedAt.LocalDateTime.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        Summary = MessageReview.Summarise(message);
    }

    public CheckedMessage Message { get; }

    public bool IsInteraction { get; }

    public string Number { get; }

    /// <summary>The object's name, or the interaction's class.</summary>
    public string Name { get; }

    /// <summary>The object's class, or "Interaction".</summary>
    public string Kind { get; }

    public string FullClassName { get; }

    public string Time { get; }

    /// <summary>The most serious thing wrong with it.</summary>
    public MessageStatus Status => Message.Status;

    public string Summary { get; }

    /// <summary>What a screen reader says for the row.</summary>
    public string Description => $"{Number} {Name}, {Kind}, {Time}, {Severity}{Summary}";

    private string Severity => Status switch {
        MessageStatus.Malformed => "malformed: ",
        MessageStatus.ValueNotInFom => "value not in FOM: ",
        MessageStatus.Minor => "minor: ",
        _ => "",
    };

    /// <summary>Whether <paramref name="text"/> is in its name, class, or an attribute or parameter that is wrong or arrived.</summary>
    public bool Matches(string text) =>
        Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || FullClassName.Contains(text, StringComparison.OrdinalIgnoreCase)
        || Message.Message.Members.Any(member => member.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
        || Message.Findings.Any(finding => finding.Member.Contains(text, StringComparison.OrdinalIgnoreCase));
}
