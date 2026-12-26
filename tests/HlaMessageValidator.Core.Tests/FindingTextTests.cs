using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Tests;

/// <summary>The words for real findings, so that a change in the decoder's own fields shows up here.</summary>
public class FindingTextTests {
    private static readonly byte[] s_latitudeAndLongitude = [.. Harbour.Float64(1.3), .. Harbour.Float64(103.8)];

    [Fact]
    public void Missing_field_is_named_with_the_bytes_that_are_missing() {
        FindingText text = Only(Harbour.Vessel, "Position", s_latitudeAndLongitude);

        Assert.Equal(new FindingText("ZoneIndex is missing", "The value ends 4 bytes too early.", 4), text);
    }

    [Fact]
    public void Field_that_starts_but_does_not_end_is_cut_short() {
        FindingText text = Only(Harbour.Vessel, "Position", [.. s_latitudeAndLongitude, 0, 0, 0]);

        Assert.Equal(new FindingText("ZoneIndex is cut short", "The value ends 1 byte too early.", 1), text);
    }

    [Fact]
    public void Short_simple_value_is_too_short() {
        FindingText text = Only(Harbour.Vessel, "PassengerCount", [1]);

        Assert.Equal(new FindingText("The value is too short", "The value ends 1 byte too early.", 1), text);
    }

    [Fact]
    public void Extra_bytes_are_counted() {
        Assert.Equal(new FindingText("2 bytes left over", "The value should be 2 bytes long."), Only(Harbour.Vessel, "PassengerCount", Harbour.Int32(12)));
    }

    [Fact]
    public void Count_beyond_the_end_says_how_much_is_missing() {
        FindingText text = Only(Harbour.Vessel, "CallSign", [.. Harbour.Int32(100), 0x4B, 0x45, 0x53]);

        Assert.Equal(new FindingText("The count is too large", "It calls for 104 bytes, but only 7 are there.", 97), text);
    }

    [Fact]
    public void Negative_count_is_explained() {
        Assert.Equal(new FindingText("The count is negative", "It is -1, but it must be 0 or more."), Only(Harbour.Vessel, "CallSign", Harbour.Int32(-1)));
    }

    [Fact]
    public void Unknown_enumeration_value_lists_the_known_ones() {
        FindingText text = Only(Harbour.Vessel, "MainCargo", [2, 0, 0, 0]);

        Assert.Equal("33554432 isn't in the FOM", text.Headline);
        Assert.Contains("Container", text.Reason);
    }

    [Fact]
    public void Long_list_of_allowed_values_is_cut_with_a_count() {
        var finding = new MessageFinding(FindingCategory.ValueNotInFom, "WIRE3001", "A", "A", 0, 2, "Decoder text", "A=0, B=1, C=2, D=3, E=4, F=5, G=6", "65535");

        Assert.Equal(new FindingText("65535 isn't in the FOM", "The FOM lists A=0, B=1, C=2, D=3, E=4 and 2 more."), FindingText.For(finding));
    }

    [Fact]
    public void Dirty_padding_names_the_field_after_it() {
        byte[] manifest = [.. Harbour.Int32(2), 0, 0, 0, 0, .. Harbour.Int32(1), 0, 0xFF, 0, 0, .. Harbour.Float64(-18)];

        Assert.Equal(new FindingText("The padding isn't zero", "The 4 bytes before SetPoint should all be 0. The value still reads correctly."), Only(Harbour.Consignment, "Manifest", manifest));
    }

    [Fact]
    public void One_byte_of_padding_is_singular() {
        var finding = new MessageFinding(FindingCategory.Minor, FindingCodes.NonZeroPadding, "A", "A.Heading", 1, 1, "Decoder text");

        Assert.Equal("The byte before Heading should be 0. The value still reads correctly.", FindingText.For(finding).Reason);
    }

    [Fact]
    public void Discriminant_that_selects_nothing_lists_the_choices() {
        FindingText text = Only(Harbour.Consignment, "Manifest", [.. Harbour.Int32(9), .. Harbour.Int32(1)], "WIRE3002");

        Assert.Equal("9 selects no alternative", text.Headline);
        Assert.Contains("Packaged, Refrigerated", text.Reason);
    }

    [Theory]
    [InlineData("0", "[1..2147483647]", "It has 0, but the FOM needs at least 1.")]
    [InlineData("2", "[ 3 .. 2147483647 ]", "It has 2, but the FOM needs at least 3.")]
    [InlineData("0", "1+", "It has 0, but the FOM needs at least 1.")]
    [InlineData("7", "[0..5]", "It has 7, but the FOM allows at most 5.")]
    [InlineData("more than 5", "[0..5]", "It has more than 5, but the FOM allows at most 5.")]
    [InlineData("1", "[2..4]", "It has 1, but the FOM needs 2 to 4.")]
    [InlineData("4", "[3..3]", "It has 4, but the FOM needs exactly 3.")]
    [InlineData("4", "3", "It has 4, but the FOM needs exactly 3.")]
    [InlineData("70000", "[0..65535]", "It has 70,000, but the FOM allows at most 65,535.")]
    [InlineData("0", "1+ (NumberOfPoints)", "It has 0, but the FOM allows 1+ (NumberOfPoints).")]
    public void Wrong_number_of_elements_says_what_the_fom_calls_for(string actual, string cardinality, string reason) =>
        Assert.Equal(reason, FindingText.For(new MessageFinding(FindingCategory.Malformed, "WIRE2006", "A", "A", 0, 4, "", cardinality, actual)).Reason);

    [Theory]
    [InlineData("WIRE2006", "Wrong number of elements")]
    [InlineData("WIRE2007", "The last element is cut short")]
    [InlineData("WIRE2009", "Not checked")]
    [InlineData("WIRE2010", "Not checked")]
    [InlineData("WIRE3003", "The text is damaged")]
    [InlineData("WIRE3004", "The text starts with a byte order mark")]
    [InlineData("MSG1001", "Class not in the FOM")]
    [InlineData("MSG1002", "Not in the FOM")]
    [InlineData("MSG1003", "Missing")]
    public void Every_other_code_has_words(string code, string headline) {
        FindingText text = FindingText.For(new MessageFinding(FindingCategory.Malformed, code, "A", "A", 0, 1, "Decoder text", "4", "1"));

        Assert.Equal(headline, text.Headline);
        Assert.NotEmpty(text.Reason);
        Assert.DoesNotContain("octet", text.Reason);
    }

    [Fact]
    public void Unknown_code_keeps_its_own_text() {
        Assert.Equal("Decoder text", FindingText.For(new MessageFinding(FindingCategory.Malformed, "WIRE9999", "A", "A", null, null, "Decoder text")).Headline);
    }

    [Theory]
    [InlineData("needs 4 octets here", "needs 4 bytes here")]
    [InlineData("1 octet", "1 byte")]
    [InlineData("The octet value ends after 1 octets, but 1 more octets", "The octet value ends after 1 byte, but 1 more byte")]
    [InlineData("a 4-octet scalar of at most 21 octets", "a 4-byte scalar of at most 21 bytes")]
    [InlineData("Datatype 'octet' and HLAoctet", "Datatype 'octet' and HLAoctet")]
    public void Library_text_is_put_in_bytes(string text, string expected) => Assert.Equal(expected, FindingText.InBytes(text));

    private static FindingText Only(string className, string attribute, byte[] value, string? code = null) {
        CheckedMessage message = Harbour.Evolved.Checker.Check(Harbour.Update(className, (attribute, value)));
        return FindingText.For(Assert.Single(message.Findings, finding => code is null || finding.Code == code));
    }
}
