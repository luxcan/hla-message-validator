namespace HlaMessageValidator.Core.Federation;

/// <summary>Where a RID file sends a federate to find its federation.</summary>
public enum RidNetworkKind {
    /// <summary>The file leaves the connection to the RTI Assistant, or can't be understood.</summary>
    LeftToAssistant,

    /// <summary>An rtiexec manages the federation.</summary>
    Rtiexec,

    /// <summary>There is no rtiexec: MAK's lightweight mode.</summary>
    NoRtiexec,
}
