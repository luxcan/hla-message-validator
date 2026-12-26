namespace HlaMessageValidator.Core.Checking;

/// <summary>The chosen files cannot be used to check messages. The message is written for the user.</summary>
public sealed class FomLoadException(string message) : Exception(message);
