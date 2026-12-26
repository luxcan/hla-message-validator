using System.Globalization;

namespace HlaMessageValidator.Core.Checking;

/// <summary>Numbers with the thing they count.</summary>
public static class Counted {
    /// <summary><c>1 message</c> or <c>1,200 messages</c>.</summary>
    /// <param name="count">How many there are.</param>
    /// <param name="one">What one of them is called.</param>
    /// <param name="many">What any other number of them is called.</param>
    public static string Of(long count, string one, string many) =>
        $"{count.ToString("N0", CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";
}
