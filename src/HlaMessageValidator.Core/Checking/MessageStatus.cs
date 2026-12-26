namespace HlaMessageValidator.Core.Checking;

/// <summary>The overall result for a message: its most serious finding.</summary>
public enum MessageStatus {
    /// <summary>Every value was checked and fits the FOM.</summary>
    Valid,

    /// <summary>At least one value could not be checked, and nothing else is wrong.</summary>
    NotChecked,

    /// <summary>Every error in it is one the user has chosen to ignore.</summary>
    Ignored,

    /// <summary>The message is untidy in a way that leaves every value readable, and has no error.</summary>
    Minor,

    /// <summary>At least one parameter is missing, and nothing worse is wrong.</summary>
    Incomplete,

    /// <summary>At least one value is not among those the FOM lists, and none is malformed.</summary>
    ValueNotInFom,

    /// <summary>At least one value does not fit its FOM datatype.</summary>
    Malformed,
}
