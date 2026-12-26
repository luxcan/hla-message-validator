namespace HlaMessageValidator.Core.Federation;

/// <summary>A listener could not be started. The message is written for the user.</summary>
public sealed class ListenerException(string message) : Exception(message);
