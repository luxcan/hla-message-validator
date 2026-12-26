namespace HlaMessageValidator.App.ViewModels;

/// <summary>Which messages the list shows.</summary>
public enum ResultFilter {
    /// <summary>Every message with an error, whichever it is.</summary>
    Errors,
    Malformed,
    ValuesNotInFom,
    MissingParameters,
    Minor,
}
