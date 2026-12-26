namespace HlaMessageValidator.Core.Checking;

/// <summary>One thing found in a message.</summary>
/// <param name="Category">What it says about the message.</param>
/// <param name="Code">A stable code: <c>WIREnnnn</c> from the wire decoder, or <c>MSGnnnn</c> from <see cref="FindingCodes"/>.</param>
/// <param name="Member">The attribute or parameter it is on; empty when it is on the whole message.</param>
/// <param name="FieldPath">The field inside the member, starting with the member's name.</param>
/// <param name="Offset">Where the affected bytes start in the member's value; null when it is not about bytes.</param>
/// <param name="Length">How many bytes are affected. They can lie past the end of a value that is too short.</param>
/// <param name="Text">What is wrong.</param>
/// <param name="Expected">What the FOM calls for, where known.</param>
/// <param name="Actual">What arrived, where known.</param>
public sealed record MessageFinding(
    FindingCategory Category,
    string Code,
    string Member,
    string FieldPath,
    int? Offset,
    int? Length,
    string Text,
    string? Expected = null,
    string? Actual = null) {
    /// <summary>The ignored issue that covers it; null when it counts.</summary>
    public IgnoredIssue? IgnoredBy { get; init; }

    /// <summary>Whether it is something the user can choose to ignore.</summary>
    public bool CanBeIgnored => IsErrorCategory || Category == FindingCategory.Minor;

    /// <summary>Whether it is a minor problem that is not ignored.</summary>
    public bool IsMinor => Category == FindingCategory.Minor && IgnoredBy is null;

    /// <summary>Whether it is a value the FOM doesn't list, and not ignored.</summary>
    public bool IsValueNotInFom => Category == FindingCategory.ValueNotInFom && IgnoredBy is null;

    /// <summary>Whether it makes the message wrong: malformed, a value not in the FOM or a missing parameter, and not ignored.</summary>
    public bool IsError => IsErrorCategory && IgnoredBy is null;

    private bool IsErrorCategory => Category is FindingCategory.Malformed or FindingCategory.ValueNotInFom or FindingCategory.MissingParameter;
}
