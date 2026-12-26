using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Configuration;

/// <summary>A federation the user has set up once, with its FOM and RTI settings.</summary>
public sealed record Connection {
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>The name shown for it: the federation's name, with a number when another connection has the same one.</summary>
    public string Name { get; init; } = "";

    public string FederationName { get; init; } = "";

    public string FederateName { get; init; } = "HLA Message Validator";

    public IReadOnlyList<string> FomFiles { get; init; } = [];

    /// <summary>The HLA version its FOM is for, in words; empty until the FOM has been read.</summary>
    public string HlaVersion { get; init; } = "";

    public string RtiFolder { get; init; } = "";

    public string RidFile { get; init; } = "";

    /// <summary>Whether there is an rtiexec. Used only when the RID file leaves that to the RTI Assistant.</summary>
    public bool HasRtiexec { get; init; } = true;

    public bool RequestCurrentValues { get; init; }

    /// <summary>The issues the user has accepted for this connection only.</summary>
    public IReadOnlyList<IgnoredIssue> IgnoredIssues { get; init; } = [];
}
