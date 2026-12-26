namespace HlaMessageValidator.Core.Checking;

/// <summary>One attribute or parameter value exactly as it arrived.</summary>
public sealed record MessageMember(string Name, byte[] Value);

/// <summary>One object update or interaction received from a federation.</summary>
/// <param name="Sequence">Its position in the order received, from 1.</param>
/// <param name="ReceivedAt">When this app received it.</param>
/// <param name="Kind">Object update or interaction.</param>
/// <param name="ClassName">The class's full name, as the RTI knows it.</param>
/// <param name="ObjectName">The object instance's name; empty for an interaction.</param>
/// <param name="Sender">The sending federate's name; empty when the RTI does not say.</param>
/// <param name="LogicalTime">The message's logical time; empty when it has none.</param>
/// <param name="Members">The attribute or parameter values it carries.</param>
public sealed record FederationMessage(
    long Sequence,
    DateTimeOffset ReceivedAt,
    MessageKind Kind,
    string ClassName,
    string ObjectName,
    string Sender,
    string LogicalTime,
    IReadOnlyList<MessageMember> Members);
