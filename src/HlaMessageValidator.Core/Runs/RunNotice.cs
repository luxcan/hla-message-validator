namespace HlaMessageValidator.Core.Runs;

/// <summary>Something about the connection as a whole, not about one message.</summary>
public sealed record RunNotice(DateTimeOffset At, string Text);
