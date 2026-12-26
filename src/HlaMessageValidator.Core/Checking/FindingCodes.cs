namespace HlaMessageValidator.Core.Checking;

/// <summary>Codes for findings about a whole message. Findings about bytes keep the wire decoder's <c>WIREnnnn</c> codes.</summary>
public static class FindingCodes {
    /// <summary>A padding byte that isn't zero. The decoder's own code.</summary>
    public const string NonZeroPadding = "WIRE2003";

    /// <summary>An enumeration value the FOM doesn't list. The decoder's own code.</summary>
    public const string ValueNotInFom = "WIRE3001";

    /// <summary>The message's class is not in the FOM.</summary>
    public const string ClassNotInFom = "MSG1001";

    /// <summary>The class does not have this attribute or parameter.</summary>
    public const string MemberNotInFom = "MSG1002";

    /// <summary>An interaction arrived without this parameter.</summary>
    public const string MissingParameter = "MSG1003";
}
