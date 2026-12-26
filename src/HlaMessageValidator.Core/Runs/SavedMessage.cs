using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Runs;

/// <summary>A kept message of a saved run.</summary>
/// <param name="Message">The message with the findings of the day, none of them marked as ignored.</param>
/// <param name="CountedAs">What it is in the run's totals. That differs from its status when an issue in it was ignored.</param>
public sealed record SavedMessage(CheckedMessage Message, MessageStatus CountedAs);
