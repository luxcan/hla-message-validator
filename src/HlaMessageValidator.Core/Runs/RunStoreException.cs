namespace HlaMessageValidator.Core.Runs;

/// <summary>Saved runs can't be read or written. The message is written for the user.</summary>
public sealed class RunStoreException(string message, Exception? inner = null) : Exception(message, inner);
