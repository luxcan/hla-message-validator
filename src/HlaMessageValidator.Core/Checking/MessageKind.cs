namespace HlaMessageValidator.Core.Checking;

/// <summary>What a federation message is.</summary>
public enum MessageKind {
    /// <summary>New attribute values for an object instance.</summary>
    ObjectUpdate,

    /// <summary>An interaction and its parameters.</summary>
    Interaction,
}
