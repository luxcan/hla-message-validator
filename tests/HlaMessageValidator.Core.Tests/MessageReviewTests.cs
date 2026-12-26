using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Tests;

public class MessageReviewTests {
    [Fact]
    public void Every_value_is_decoded_and_the_wrong_field_is_marked() {
        MessageReview review = Review(Harbour.Update(Harbour.Vessel,
            ("Draught", Harbour.Float64(7.5)),
            ("Position", [.. Harbour.Float64(1.3), .. Harbour.Float64(103.8)]),
            ("MainCargo", Harbour.Int32(2))));

        Assert.Equal(["Draught", "Position", "MainCargo"], review.Members.Select(member => member.Name));
        Assert.Equal(["DraughtMetres", "BerthPosition", "CargoKindEnum"], review.Members.Select(member => member.Datatype));
        Assert.Equal([ReviewResult.Valid, ReviewResult.Malformed, ReviewResult.Valid], review.Members.Select(member => member.Result));
        Assert.Equal([new ReviewedField("", "7.5", false)], review.Members[0].Fields);
        Assert.Equal(
            [new ReviewedField("Latitude", "1.3", false), new ReviewedField("Longitude", "103.8", false), new ReviewedField("ZoneIndex", "missing", true)],
            review.Members[1].Fields);
        Assert.Equal([new ReviewedField("", "DryBulk (2)", false)], review.Members[2].Fields);
    }

    [Fact]
    public void Same_fault_in_many_elements_is_one_problem_and_another_value_is_its_own() {
        MessageFinding padding = new(FindingCategory.Minor, FindingCodes.NonZeroPadding, "Parts", "Parts[0].AttachedTo", 1, 1, "");
        MessageFinding value = new(FindingCategory.ValueNotInFom, FindingCodes.ValueNotInFom, "Parts", "Parts[0].Kind", 4, 4, "", "A=1", "8");

        IReadOnlyList<RepeatedFinding> problems = RepeatedFinding.Group(
            [padding, value, padding with { FieldPath = "Parts[1].AttachedTo", Offset = 9 }, value with { FieldPath = "Parts[1].Kind", Actual = "9" }]);

        Assert.Equal([(padding, 2), (value, 1), (value with { FieldPath = "Parts[1].Kind", Actual = "9" }, 1)], problems.Select(problem => (problem.Finding, problem.Count)));
        Assert.Equal("The byte before AttachedTo should be 0. The value still reads correctly. Found in 2 places.", problems[0].Words.Reason);
        Assert.Equal("The FOM lists A=1.", problems[1].Words.Reason);
    }

    [Fact]
    public void Value_the_fom_does_not_list_says_so() {
        ReviewedMember member = Assert.Single(Review(Harbour.Update(Harbour.Vessel, ("MainCargo", Harbour.Int32(99)))).Members);

        Assert.Equal([new ReviewedField("", "99 (not in the FOM)", IsWrong: true, IsNotInFom: true)], member.Fields);
    }

    [Fact]
    public void Extra_bytes_do_not_make_the_decoded_value_wrong() {
        ReviewedMember member = Assert.Single(Review(Harbour.Update(Harbour.Vessel, ("PassengerCount", [0, 12, 0, 0]))).Members);

        Assert.Equal(ReviewResult.Malformed, member.Result);
        Assert.Equal([new ReviewedField("", "12", false)], member.Fields);
    }

    [Fact]
    public void Missing_parameters_follow_the_ones_that_arrived() {
        MessageReview review = Review(Harbour.Interaction(Harbour.BerthRequest, ("RequestedBerth", Harbour.Int32(4)), ("VesselCallSign", Harbour.AsciiString("KES"))));

        Assert.Equal(["RequestedBerth", "VesselCallSign", "SentBy", "ArrivalDelay"], review.Members.Select(member => member.Name));
        Assert.Equal([ReviewResult.Valid, ReviewResult.Valid, ReviewResult.Missing, ReviewResult.Missing], review.Members.Select(member => member.Result));
        Assert.Equal("HLAASCIIstring", review.Members[2].Datatype);
    }

    [Fact]
    public void Value_the_fom_cannot_describe_is_not_checked() {
        FederationMessage message = Harbour.Update("ObjectRoot.Vessel", ("CallSign", [0x41]));
        ReviewedMember member = Assert.Single(new MessageReview(Harbour.Hla13.Checker, Harbour.Hla13.Checker.Check(message)).Members);

        Assert.Equal(ReviewResult.NotChecked, member.Result);
    }

    [Fact]
    public void Member_the_fom_does_not_have_keeps_its_bytes() {
        ReviewedMember member = Assert.Single(Review(Harbour.Update(Harbour.Vessel, ("#7", [1, 2]))).Members);

        Assert.Equal((ReviewResult.Malformed, "", 0, 2), (member.Result, member.Datatype, member.Fields.Count, member.Bytes.Length));
    }

    [Fact]
    public void Class_the_fom_does_not_have_is_the_message_s_own_problem() {
        FederationMessage message = Harbour.Update("HLAobjectRoot.Tug", ("CallSign", [1, 2]));
        MessageReview review = Review(message);

        Assert.Equal(FindingCodes.ClassNotInFom, review.Problem?.Code);
        Assert.Equal(ReviewResult.NotChecked, Assert.Single(review.Members).Result);
        Assert.Contains("Class not in the FOM. The FOM has no class with this name, so its values can't be checked. [MSG1001]", review.ToText());
        Assert.Equal("Class not in the FOM", Summary(message));
        Assert.Null(Review(Harbour.Update(Harbour.Vessel, ("PassengerCount", [1]))).Problem);
    }

    [Fact]
    public void Summary_fits_the_number_of_faults() {
        Assert.Equal("PassengerCount: 2 bytes left over", Summary(Harbour.Update(Harbour.Vessel, ("PassengerCount", Harbour.Int32(1)))));
        Assert.Equal("2 attributes: PassengerCount, MainCargo", Summary(Harbour.Update(Harbour.Vessel, ("PassengerCount", [1]), ("MainCargo", [1]))));
        Assert.Equal("Missing SentBy, VesselCallSign, RequestedBerth, ArrivalDelay", Summary(Harbour.Interaction(Harbour.BerthRequest)));
    }

    [Fact]
    public void Text_holds_the_value_the_reason_and_the_bytes() {
        string text = Review(Harbour.Update(Harbour.Vessel, ("PassengerCount", [0, 12, 0, 0]))).ToText();

        Assert.Contains("object Object1, from Sender1", text);
        Assert.Contains("PassengerCount (HLAinteger16BE): 12", text);
        Assert.Contains("2 bytes left over. The value should be 2 bytes long. [WIRE2002]", text);
        Assert.Contains("000c0000", text);
    }

    private static MessageReview Review(FederationMessage message) => new(Harbour.Evolved.Checker, Harbour.Evolved.Checker.Check(message));

    private static string Summary(FederationMessage message) => MessageReview.Summarise(Harbour.Evolved.Checker.Check(message));
}
