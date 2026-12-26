namespace HlaMessageValidator.Core.Checking;

/// <summary>What a finding says about the message it is on.</summary>
public enum FindingCategory {
    /// <summary>Worth knowing, but the message is still well formed.</summary>
    Note,

    /// <summary>The FOM does not describe this value well enough to check it.</summary>
    NotChecked,

    /// <summary>
    /// The value has the right size and reads correctly, but isn't clean: padding that isn't zero. Most receivers ignore
    /// it, but a strict one may reject the message.
    /// </summary>
    Minor,

    /// <summary>An interaction arrived without a parameter its class defines.</summary>
    MissingParameter,

    /// <summary>
    /// The value reads correctly, but the FOM doesn't list it. It may be a sender's own number or a mistake, and nobody
    /// but the sender knows which, so it is an error.
    /// </summary>
    ValueNotInFom,

    /// <summary>The bytes do not fit the value's FOM datatype, or the FOM doesn't have the class, attribute or parameter.</summary>
    Malformed,
}
