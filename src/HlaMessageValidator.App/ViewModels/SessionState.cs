namespace HlaMessageValidator.App.ViewModels;

/// <summary>Where a live run is.</summary>
public enum SessionState {
    Joining,
    Listening,
    Leaving,

    /// <summary>It was listening, and has ended.</summary>
    Ended,

    /// <summary>It never got as far as listening.</summary>
    Failed,
}
