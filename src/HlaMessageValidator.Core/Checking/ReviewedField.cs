namespace HlaMessageValidator.Core.Checking;

/// <summary>One decoded field of a value.</summary>
/// <param name="Name">Its path inside the value; empty when the value has no fields.</param>
/// <param name="Value">What it holds, or why it can't be shown.</param>
/// <param name="IsWrong">Whether a fault is on this field.</param>
/// <param name="IsNotInFom">Whether that fault is only that the FOM doesn't list the value.</param>
public sealed record ReviewedField(string Name, string Value, bool IsWrong, bool IsNotInFom = false);
