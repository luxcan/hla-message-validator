using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Runs;

/// <summary>An ignored issue and how many messages of a run had it.</summary>
public sealed record IgnoredCount(IgnoredIssue Issue, long Messages);
