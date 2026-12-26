namespace HlaMessageValidator.Core.Checking;

/// <summary>One attribute or parameter of a message, ready to show.</summary>
/// <param name="Name">The attribute or parameter.</param>
/// <param name="Datatype">Its datatype in the FOM; empty when the FOM doesn't define it.</param>
/// <param name="Result">The most serious thing found in it.</param>
/// <param name="Fields">Its decoded fields, in order. A simple value has one.</param>
/// <param name="Bytes">The bytes as they arrived; empty for a missing parameter.</param>
/// <param name="Findings">What was found in it, notes left out.</param>
public sealed record ReviewedMember(
    string Name,
    string Datatype,
    ReviewResult Result,
    IReadOnlyList<ReviewedField> Fields,
    byte[] Bytes,
    IReadOnlyList<MessageFinding> Findings);
