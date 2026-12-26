namespace HlaMessageValidator.Core.Federation;

/// <summary>What a listener needs to join a federation.</summary>
/// <param name="FederationName">The federation execution to join. It must already be running.</param>
/// <param name="FederateName">The name to join under.</param>
/// <param name="RtiFolder">The MAK RTI installation folder, the one that holds <c>bin</c>.</param>
/// <param name="RidFile">The RID file to use; empty for the RTI's own choice.</param>
/// <param name="HasRtiexec">
/// Whether an rtiexec manages the federation. Without one (MAK's lightweight mode) nothing knows which federations
/// exist, and each federate has to declare the federation and its FOM for itself.
/// </param>
/// <param name="AddModules">Whether to offer the FOM modules to the federation on joining (HLA Evolved with an rtiexec only).</param>
/// <param name="RequestCurrentValues">Whether to ask owners to send the current values of objects as they are discovered.</param>
public sealed record ListenerSettings(
    string FederationName,
    string FederateName,
    string RtiFolder,
    string RidFile,
    bool HasRtiexec,
    bool AddModules,
    bool RequestCurrentValues);
