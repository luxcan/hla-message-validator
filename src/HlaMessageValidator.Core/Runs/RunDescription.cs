namespace HlaMessageValidator.Core.Runs;

/// <summary>What a run was a run of. Copied from the connection, because a run outlives it.</summary>
public sealed record RunDescription(string ConnectionId, string ConnectionName, string Federation, string HlaVersion, string RidFile);
