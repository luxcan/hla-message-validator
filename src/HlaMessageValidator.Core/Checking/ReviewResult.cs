namespace HlaMessageValidator.Core.Checking;

/// <summary>The result for one attribute or parameter.</summary>
public enum ReviewResult {
    Valid,
    NotChecked,
    Ignored,
    Minor,
    Missing,
    ValueNotInFom,
    Malformed,
}
