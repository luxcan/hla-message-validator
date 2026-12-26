using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Federation;

/// <summary>One line a listener process reported.</summary>
public abstract record ListenerEvent {
    private ListenerEvent() {
    }

    /// <summary>The federation was joined.</summary>
    public sealed record Joined : ListenerEvent;

    /// <summary>Every subscription is in place.</summary>
    public sealed record Listening : ListenerEvent;

    /// <summary>The federation's own FOM has no such class, or no such member when <paramref name="Member"/> is not empty.</summary>
    public sealed record NotInFederation(MessageKind Kind, string ClassName, string Member) : ListenerEvent;

    /// <summary>An object update or interaction arrived.</summary>
    public sealed record Received(
        MessageKind Kind,
        string ClassName,
        string ObjectName,
        string Sender,
        string LogicalTime,
        IReadOnlyList<MessageMember> Members) : ListenerEvent;

    /// <summary>Something failed; listening goes on unless <paramref name="IsFatal"/>.</summary>
    public sealed record Problem(string Text, bool IsFatal) : ListenerEvent;
}
