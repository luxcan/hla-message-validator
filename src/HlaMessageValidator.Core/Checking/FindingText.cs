using System.Globalization;
using System.Text.RegularExpressions;
using Lxn.Hla.Fom.Model;

namespace HlaMessageValidator.Core.Checking;

/// <summary>A finding in plain words.</summary>
/// <param name="Headline">What is wrong, in a few words, with no full stop.</param>
/// <param name="Reason">Why, in one sentence.</param>
/// <param name="MissingBytes">How many bytes should have followed the end of the value; 0 when none are missing.</param>
public sealed partial record FindingText(string Headline, string Reason, long MissingBytes = 0) {
    private const int MostValuesShown = 5;

    /// <summary>Puts <paramref name="finding"/> into plain words. A code this app has no words for keeps the finding's own text.</summary>
    public static FindingText For(MessageFinding finding) {
        ArgumentNullException.ThrowIfNull(finding);

        return finding.Code switch {
            "WIRE2001" => TooShort(finding),
            "WIRE2002" => new($"{Bytes(finding.Length ?? 0)} left over", $"The value should be {Bytes(finding.Offset ?? 0)} long."),
            FindingCodes.NonZeroPadding => new("The padding isn't zero", finding.Length == 1
                ? $"The byte before {Field(finding)} should be 0. The value still reads correctly."
                : $"The {Bytes(finding.Length ?? 0)} before {Field(finding)} should all be 0. The value still reads correctly."),
            "WIRE2004" => CountTooLarge(finding),
            "WIRE2005" => new("The count is negative", $"It is {finding.Actual}, but it must be 0 or more."),
            "WIRE2006" => new("Wrong number of elements", $"It has {Digits().Replace(finding.Actual ?? "", number => Count(number.Value).ToString("N0", CultureInfo.InvariantCulture))}, but the FOM {Limit(finding.Expected)}."),
            "WIRE2007" => PartialElement(finding),
            "WIRE2009" => new("Not checked", "The app can't work out this value's layout from the FOM."),
            "WIRE2010" => new("Not checked", "The value holds too many items to check."),
            "WIRE2011" => new("The size is wrong", $"It says {InBytes(finding.Actual ?? "")}, but the value takes {InBytes(finding.Expected ?? "")}."),
            FindingCodes.ValueNotInFom => new($"{finding.Actual} isn't in the FOM", $"The FOM lists {FirstOf(finding.Expected)}."),
            "WIRE3002" => new($"{finding.Actual} selects no alternative", $"{Field(finding)} should be one of {finding.Expected}."),
            "WIRE3003" => new("The text is damaged", "Part of a character is missing."),
            "WIRE3004" => new("The text starts with a byte order mark", "HLA text is always big-endian and doesn't carry one."),
            "WIRE3005" => new("The zero byte at the end is missing", "The text should end with 00.", 1),
            FindingCodes.ClassNotInFom => new("Class not in the FOM", "The FOM has no class with this name, so its values can't be checked."),
            FindingCodes.MemberNotInFom => new("Not in the FOM", "The FOM doesn't define it for this class."),
            FindingCodes.MissingParameter => new("Missing", "The interaction arrived without it."),
            _ => new(InBytes(finding.Text).TrimEnd('.'), ""),
        };
    }

    /// <summary>A kind of error on a field, without the numbers of one message: in a few words, and as a sentence with the field.</summary>
    /// <param name="value">The one value that isn't in the FOM; null for any such value, and for every other code.</param>
    public static (string Error, string Sentence) Kind(string code, string field, string? value) => code switch {
        "WIRE2001" => ("Missing or cut short", $"{field} is missing or cut short"),
        "WIRE2002" => ("Bytes left over", $"{field} has bytes left over"),
        FindingCodes.NonZeroPadding => ("Padding isn't zero", $"The padding before {field} isn't zero"),
        "WIRE2004" => ("Count is too large", $"The count in {field} is too large"),
        "WIRE2005" => ("Count is negative", $"The count in {field} is negative"),
        "WIRE2006" => ("Wrong number of elements", $"{field} has the wrong number of elements"),
        "WIRE2007" => ("Last element is cut short", $"The last element of {field} is cut short"),
        "WIRE2011" => ("Size is wrong", $"The size in {field} is wrong"),
        FindingCodes.ValueNotInFom => value is null ? ("Any value not in the FOM", $"Any {field} value") : ($"Value is {value}", $"{field} is {value}"),
        "WIRE3002" => ("Selects no alternative", $"{field} selects no alternative"),
        "WIRE3003" => ("Text is damaged", $"The text in {field} is damaged"),
        "WIRE3004" => ("Starts with a byte order mark", $"The text in {field} starts with a byte order mark"),
        "WIRE3005" => ("No zero byte at the end", $"The text in {field} has no zero byte at the end"),
        FindingCodes.ClassNotInFom => ("Class not in the FOM", "The class isn't in the FOM"),
        FindingCodes.MemberNotInFom => ("Not in the FOM", $"{field} isn't in the FOM"),
        FindingCodes.MissingParameter => ("Missing", $"{field} is missing"),
        _ => (code, $"{code} on {field}"),
    };

    /// <summary>A number of bytes with the right plural.</summary>
    public static string Bytes(long count) => Counted.Of(count, "byte", "bytes");

    /// <summary>The FOM library's <paramref name="text"/> with "byte" for its "octet", which is this app's word.</summary>
    public static string InBytes(string text) => Octet().Replace(OneOctet().Replace(text, "1 $1octet"), "byte");

    /// <summary>The first few of a list of allowed values, and how many more there are. Some datatypes have hundreds.</summary>
    private static string FirstOf(string? values) {
        string[] all = (values ?? "").Split(", ");
        return all.Length <= MostValuesShown + 1
            ? string.Join(", ", all)
            : $"{string.Join(", ", all.Take(MostValuesShown))} and {Counted.Of(all.Length - MostValuesShown, "more", "more")}";
    }

    /// <summary>How many elements the FOM calls for, however it writes that: <c>3</c>, <c>[1..10]</c>, or <c>1+</c> in HLA 1.3.</summary>
    private static string Limit(string? cardinality) {
        FomCardinality limit = FomCardinality.Parse(cardinality);
        if (limit.Minimum is not { } least) {
            return $"allows {cardinality}";
        }

        // FOMs write "no upper limit" as the largest number there is.
        int? most = limit.Maximum is int.MaxValue ? null : limit.Maximum;
        string from = least.ToString("N0", CultureInfo.InvariantCulture);
        string to = most?.ToString("N0", CultureInfo.InvariantCulture) ?? "";
        return most is null ? $"needs at least {from}"
            : most == least ? $"needs exactly {from}"
            : least == 0 ? $"allows at most {to}"
            : $"needs {from} to {to}";
    }

    private static FindingText TooShort(MessageFinding finding) {
        long needed = finding.Length ?? 0;
        long missing = Math.Max(needed - Count(finding.Actual), 0);
        string field = Field(finding);
        string headline = field == finding.Member ? "The value is too short"
            : missing == needed ? $"{field} is missing"
            : $"{field} is cut short";
        return new(headline, $"The value ends {Bytes(missing)} too early.", missing);
    }

    private static FindingText CountTooLarge(MessageFinding finding) {
        long needed = Count(finding.Expected);
        long present = Count(finding.Actual);
        return new("The count is too large", $"It calls for {Bytes(needed)}, but only {present.ToString("N0", CultureInfo.InvariantCulture)} {(present == 1 ? "is" : "are")} there.", needed - present);
    }

    private static FindingText PartialElement(MessageFinding finding) {
        long missing = Math.Max(Count(finding.Expected) - Count(finding.Actual), 0);
        return new("The last element is cut short", $"The value ends {Bytes(missing)} too early.", missing);
    }

    /// <summary>The last part of the field path: <c>ZoneIndex</c> for <c>Position.ZoneIndex</c>.</summary>
    private static string Field(MessageFinding finding) =>
        finding.FieldPath.Length == 0 ? finding.Member : finding.FieldPath[(finding.FieldPath.LastIndexOf('.') + 1)..];

    /// <summary>The number in the decoder's sizes, such as <c>16 octets</c>.</summary>
    private static long Count(string? size) =>
        long.TryParse(Digits().Match(size ?? "").Value, NumberStyles.None, CultureInfo.InvariantCulture, out long count) ? count : 0;

    // Only as a unit: "octet" and "HLAoctet" are also datatypes.
    [GeneratedRegex(@"(?<=\d[ -]|\b(?:more|remaining|whole) )octet(?=s?\b)")]
    private static partial Regex Octet();

    // The library writes "1 octets".
    [GeneratedRegex(@"\b1 (more )?octets\b")]
    private static partial Regex OneOctet();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
