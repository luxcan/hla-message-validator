using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.Core.Tests;

public class ValueNotInFomTests {
    private static readonly MessageFinding s_value = new(FindingCategory.ValueNotInFom, FindingCodes.ValueNotInFom, "MainCargo", "MainCargo", 0, 4, "", "Container=1", "99");
    private static readonly MessageFinding s_tooLong = new(FindingCategory.Malformed, "WIRE2002", "MainCargo", "MainCargo", 4, 1, "");
    private static readonly MessageFinding s_missing = new(FindingCategory.MissingParameter, FindingCodes.MissingParameter, "SentBy", "SentBy", null, null, "");
    private static readonly MessageFinding s_padding = new(FindingCategory.Minor, FindingCodes.NonZeroPadding, "Manifest", "Manifest.SetPoint", 5, 4, "");

    [Fact]
    public void Malformed_outranks_it_and_it_outranks_a_missing_parameter_and_a_minor_problem() {
        Assert.Equal(MessageStatus.Malformed, With(s_value, s_tooLong).Status);
        Assert.Equal(MessageStatus.ValueNotInFom, With(s_missing, s_padding, s_value).Status);
    }

    [Fact]
    public void Readable_value_the_fom_does_not_list_is_an_error_but_not_malformed() {
        CheckedMessage message = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, ("MainCargo", Harbour.Int32(99))));
        MessageReview review = new(Harbour.Evolved.Checker, message);

        Assert.Equal((MessageStatus.ValueNotInFom, true), (message.Status, message.HasErrors));
        Assert.Equal("MainCargo: 99 isn't in the FOM", MessageReview.Summarise(message));
        ReviewedMember member = Assert.Single(review.Members);
        Assert.Equal(ReviewResult.ValueNotInFom, member.Result);
        Assert.Equal([new ReviewedField("", "99 (not in the FOM)", IsWrong: true, IsNotInFom: true)], member.Fields);
    }

    [Fact]
    public void Class_or_attribute_that_is_not_in_the_fom_is_malformed() {
        Assert.Equal(MessageStatus.Malformed, Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, ("NoSuchAttribute", [1]))).Status);
        Assert.Equal(MessageStatus.Malformed, Harbour.Evolved.Checker.Check(Harbour.Update("HLAobjectRoot.NoSuchClass", ("MainCargo", [1]))).Status);
    }

    [Fact]
    public void List_line_names_the_most_serious_problem_of_one_attribute() =>
        Assert.Equal("MainCargo: 1 byte left over", MessageReview.Summarise(With(s_value, s_tooLong)));

    [Fact]
    public void Field_that_is_also_malformed_is_not_marked_as_only_unlisted() {
        byte[] manifest = [.. Harbour.Int32(9), .. Harbour.Int32(1)];
        CheckedMessage message = Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Consignment, ("Manifest", manifest)));
        ReviewedMember member = Assert.Single(new MessageReview(Harbour.Evolved.Checker, message).Members);

        Assert.Equal([FindingCodes.ValueNotInFom, "WIRE3002"], member.Findings.Select(finding => finding.Code));
        Assert.Equal(ReviewResult.Malformed, member.Result);
        Assert.Contains(member.Fields, field => field is { IsWrong: true, IsNotInFom: false, Value: "9 (not in the FOM)" });
    }

    [Fact]
    public void Ignoring_it_leaves_what_else_is_wrong() {
        CheckedMessage message = With(s_value, s_missing);
        var ignored = new IgnoredIssues([IgnoredIssue.For(message.Message, s_value)]);

        Assert.Equal(MessageStatus.Incomplete, ignored.Apply(message).Status);
        Assert.Equal(MessageStatus.Ignored, ignored.Apply(With(s_value)).Status);
    }

    [Fact]
    public void Messages_with_it_have_a_total_of_their_own_and_count_as_errors() {
        RunTotals totals = new RunTotals().With(MessageStatus.ValueNotInFom).With(MessageStatus.Malformed).With(MessageStatus.Minor);

        Assert.Equal(new RunTotals(3, 1, 0, 0, 0, 1, 1), totals);
        Assert.Equal(2, totals.Errors);
    }

    [Fact]
    public void Messages_with_it_are_kept_like_other_errors() {
        var policy = new KeepPolicy(200);

        Assert.Equal(200, Enumerable.Range(0, 500).Count(_ => policy.Keep(With(s_value))));
    }

    [Fact]
    public void Report_names_the_result() {
        var writer = new StringWriter();

        MessageReport.WriteCsv(writer, [With(s_value)]);

        Assert.Contains(",Value not in FOM,", writer.ToString());
    }

    private static CheckedMessage With(params MessageFinding[] findings) => new(Harbour.Update(Harbour.Vessel), findings);
}
