using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Tests;

public class FomMessageCheckerTests {
    private static readonly byte[] s_position = [.. Harbour.Float64(1.3), .. Harbour.Float64(103.8), .. Harbour.Int32(4)];

    [Fact]
    public void Update_that_fits_the_fom_is_valid() {
        CheckedMessage result = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel,
            ("CallSign", Harbour.AsciiString("KESTREL")),
            ("PassengerCount", Harbour.Int16(12)),
            ("Position", s_position),
            ("MainCargo", Harbour.Int32(2))));

        Assert.Empty(result.Findings);
        Assert.Equal(MessageStatus.Valid, result.Status);
    }

    [Fact]
    public void Update_with_some_attributes_is_not_incomplete() {
        CheckedMessage result = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, ("PassengerCount", Harbour.Int16(12))));

        Assert.Equal(MessageStatus.Valid, result.Status);
    }

    public static TheoryData<string, string, byte[], string> MalformedValues => new() {
        // Too short, with the first missing field named
        { Harbour.Vessel, "Position", s_position[..16], "WIRE2001" },
        { Harbour.Vessel, "PassengerCount", [], "WIRE2001" },
        // Bytes left over
        { Harbour.Vessel, "PassengerCount", Harbour.Int32(12), "WIRE2002" },
        // A string that claims 100 characters and carries 2
        { Harbour.Vessel, "CallSign", [.. Harbour.Int32(100), 0x41, 0x42], "WIRE2004" },
        { Harbour.Vessel, "CallSign", Harbour.Int32(-1), "WIRE2005" },
        // A variant discriminant that selects no alternative
        { Harbour.Consignment, "Manifest", [.. Harbour.Int32(9), .. Harbour.Int32(1)], "WIRE3002" },
    };

    [Theory]
    [MemberData(nameof(MalformedValues))]
    public void Value_that_does_not_fit_its_datatype_is_malformed(string className, string attribute, byte[] value, string code) {
        CheckedMessage result = Harbour.Evolved.Checker.Check(Harbour.Update(className, (attribute, value)));

        Assert.Equal(MessageStatus.Malformed, result.Status);
        MessageFinding finding = Assert.Single(result.Findings, finding => finding.Code == code);
        Assert.Equal(attribute, finding.Member);
        Assert.StartsWith(attribute, finding.FieldPath);
        Assert.NotNull(finding.Offset);
    }

    [Fact]
    public void Number_from_a_little_endian_sender_is_a_value_not_in_the_fom() {
        CheckedMessage result = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, ("MainCargo", [2, 0, 0, 0])));

        Assert.Equal(MessageStatus.ValueNotInFom, result.Status);
        Assert.Equal((FindingCodes.ValueNotInFom, 0, 4), result.Findings.Select(finding => (finding.Code, finding.Offset, finding.Length)).Single());
    }

    [Fact]
    public void Non_zero_padding_is_a_minor_problem() {
        // Refrigerated: Kind, 4 bytes of padding, PowerConnected, 4 bytes of padding, SetPoint.
        byte[] manifest = [.. Harbour.Int32(2), .. new byte[4], .. Harbour.Int32(1), .. new byte[4], .. Harbour.Float64(-18)];
        CheckedMessage valid = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Consignment, ("Manifest", manifest)));
        manifest[5] = 0xFF;
        CheckedMessage untidy = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Consignment, ("Manifest", manifest)));

        Assert.Equal(MessageStatus.Valid, valid.Status);
        MessageFinding padding = Assert.Single(untidy.Findings);
        Assert.Equal((FindingCodes.NonZeroPadding, FindingCategory.Minor), (padding.Code, padding.Category));
        Assert.Equal(MessageStatus.Minor, untidy.Status);
    }

    [Fact]
    public void Inherited_attributes_are_checked() {
        CheckedMessage result = Harbour.Evolved.Checker.Check(Harbour.Update("HLAobjectRoot.Crew.Rigger", ("CrewID", [1, 2])));

        Assert.Equal(MessageStatus.Malformed, result.Status);
    }

    [Fact]
    public void Interaction_reports_each_missing_parameter_inherited_ones_included() {
        CheckedMessage result = Harbour.Evolved.Checker.Check(Harbour.Interaction(Harbour.BerthRequest,
            ("VesselCallSign", Harbour.AsciiString("KESTREL")),
            ("RequestedBerth", Harbour.Int32(4))));

        Assert.Equal(MessageStatus.Incomplete, result.Status);
        Assert.Equal(["SentBy", "ArrivalDelay"], result.Findings.Select(finding => finding.Member));
        Assert.All(result.Findings, finding => Assert.Equal(FindingCodes.MissingParameter, finding.Code));
    }

    [Fact]
    public void Malformed_outranks_missing() {
        CheckedMessage result = Harbour.Evolved.Checker.Check(Harbour.Interaction(Harbour.BerthRequest, ("RequestedBerth", [4])));

        Assert.Equal(MessageStatus.Malformed, result.Status);
        Assert.Contains(result.Findings, finding => finding.Category == FindingCategory.MissingParameter);
    }

    [Fact]
    public void Class_and_member_the_fom_does_not_have_are_reported() {
        CheckedMessage unknownClass = Harbour.Evolved.Checker.Check(Harbour.Update("HLAobjectRoot.Airship"));
        CheckedMessage unknownMember = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, ("#7", [0])));

        Assert.Equal(FindingCodes.ClassNotInFom, Assert.Single(unknownClass.Findings).Code);
        Assert.Equal(FindingCodes.MemberNotInFom, Assert.Single(unknownMember.Findings).Code);
    }

    [Fact]
    public void Value_without_a_usable_datatype_is_never_called_valid() {
        // The HLA 1.3 OMT datatype "string" has no defined encoding.
        CheckedMessage result = Harbour.Hla13.Checker.Check(Harbour.Update("ObjectRoot.Vessel", ("CallSign", [0x41, 0x00])));

        Assert.Equal(MessageStatus.NotChecked, result.Status);
    }

    [Fact]
    public void Fed_without_an_omt_checks_nothing_and_says_so() {
        LoadedFom fom = LoadedFom.Load([Harbour.PathOf("Harbour-1.3.fed")]);

        CheckedMessage result = fom.Checker.Check(Harbour.Update("ObjectRoot.Vessel", ("PassengerCount", [1])));

        Assert.Equal(MessageStatus.NotChecked, result.Status);
    }

    [Fact]
    public void Hla13_messages_are_checked_by_their_1_3_names() {
        CheckedMessage valid = Harbour.Hla13.Checker.Check(Harbour.Update("ObjectRoot.Vessel", ("PassengerCount", Harbour.Int16(3))));
        CheckedMessage malformed = Harbour.Hla13.Checker.Check(Harbour.Update("ObjectRoot.Vessel", ("PassengerCount", [3])));

        Assert.Equal(MessageStatus.Valid, valid.Status);
        Assert.Equal(MessageStatus.Malformed, malformed.Status);
    }

    [Fact]
    public void Roots_and_the_delete_privilege_are_not_subscribed_to() {
        foreach (LoadedFom fom in new[] { Harbour.Evolved, Harbour.Hla13 }) {
            Assert.Equal(10, fom.Checker.ObjectClasses.Count);
            Assert.Equal(7, fom.Checker.InteractionClasses.Count);
            Assert.DoesNotContain(fom.Checker.ObjectClasses.SelectMany(objectClass => objectClass.MemberNames),
                name => name.Contains("rivilegeToDelete", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Decode_gives_the_values_of_a_defined_member_only() {
        FederationMessage message = Harbour.Update(Harbour.Vessel, ("PassengerCount", Harbour.Int16(12)), ("Funnel", [0]));

        Assert.Equal("12", Harbour.Evolved.Checker.Decode(message, message.Members[0])?.Value.GetDisplayText());
        Assert.Null(Harbour.Evolved.Checker.Decode(message, message.Members[1]));
    }
}
