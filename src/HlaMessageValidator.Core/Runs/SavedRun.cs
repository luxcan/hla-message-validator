using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Runs;

/// <summary>A saved run with everything needed to show it again.</summary>
/// <param name="Fom">The FOM the run was checked against, from the run's own copy.</param>
/// <param name="Messages">The kept messages, oldest first.</param>
/// <param name="Ignored">The issues that were ignored during the run.</param>
public sealed record SavedRun(
    RunSummary Summary,
    LoadedFom Fom,
    IReadOnlyList<SavedMessage> Messages,
    IReadOnlyList<RunNotice> Notices,
    IReadOnlyList<IgnoredCount> Ignored);
