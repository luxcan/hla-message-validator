using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.Core.Tests;

public class MinorProblemTests {
    private static readonly MessageFinding s_padding = new(FindingCategory.Minor, FindingCodes.NonZeroPadding, "Manifest", "Manifest.SetPoint", 5, 4, "");
    private static readonly MessageFinding s_tooLong = new(FindingCategory.Malformed, "WIRE2002", "CallSign", "CallSign", 3, 1, "");
    private static readonly MessageFinding s_missing = new(FindingCategory.MissingParameter, FindingCodes.MissingParameter, "SentBy", "SentBy", null, null, "");
    private static readonly MessageFinding s_notChecked = new(FindingCategory.NotChecked, "WIRE2009", "Other", "Other", null, null, "");

    [Fact]
    public void An_error_outranks_a_minor_problem_which_outranks_a_value_that_was_not_checked() {
        Assert.Equal(MessageStatus.Malformed, With(s_padding, s_tooLong).Status);
        Assert.Equal(MessageStatus.Incomplete, With(s_padding, s_missing).Status);
        Assert.Equal(MessageStatus.Minor, With(s_padding, s_notChecked).Status);
    }

    [Fact]
    public void Minor_problem_is_shown_but_is_no_error() {
        CheckedMessage message = With(s_padding);

        Assert.True(message.HasProblems);
        Assert.False(message.HasErrors);
        Assert.Equal("Manifest: The padding isn't zero", MessageReview.Summarise(message));
        Assert.Equal("CallSign: 1 byte left over", MessageReview.Summarise(With(s_padding, s_tooLong)));
    }

    [Fact]
    public void Value_with_only_bad_padding_is_reviewed_as_minor_and_no_field_is_wrong() {
        byte[] manifest = [.. Harbour.Int32(2), .. new byte[4], .. Harbour.Int32(1), 0, 0xFF, 0, 0, .. Harbour.Float64(-18)];
        MessageReview review = new(Harbour.Evolved.Checker, Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Consignment, ("Manifest", manifest))));

        ReviewedMember member = Assert.Single(review.Members);
        Assert.Equal(ReviewResult.Minor, member.Result);
        Assert.DoesNotContain(member.Fields, field => field.IsWrong);
        Assert.Contains("Minor: The padding isn't zero.", review.ToText());
    }

    [Fact]
    public void Minor_problem_can_be_ignored_and_is_what_remains_when_the_error_is() {
        CheckedMessage both = With(s_padding, s_tooLong);
        IgnoredIssue padding = IgnoredIssue.For(both.Message, s_padding);
        IgnoredIssue tooLong = IgnoredIssue.For(both.Message, s_tooLong);

        Assert.Equal(MessageStatus.Malformed, new IgnoredIssues([padding]).Apply(both).Status);
        Assert.Equal(MessageStatus.Minor, new IgnoredIssues([tooLong]).Apply(both).Status);
        Assert.Equal(MessageStatus.Ignored, new IgnoredIssues([padding, tooLong]).Apply(both).Status);
    }

    [Fact]
    public void Minor_messages_are_kept_up_to_a_number_of_each_and_use_none_of_the_limit() {
        var policy = new KeepPolicy(5);

        Assert.Equal(KeepPolicy.KeptPerFault, Enumerable.Range(0, 1000).Count(_ => policy.Keep(With(s_padding))));
        Assert.Equal(5 + KeepPolicy.KeptPerFault - 5, Enumerable.Range(0, 1000).Count(_ => policy.Keep(With(s_tooLong))));
        Assert.True(policy.HasLeftOut);
    }

    [Fact]
    public void New_padding_fault_beside_a_common_error_is_kept_and_leaves_the_minor_messages_their_share() {
        var policy = new KeepPolicy(200);
        Assert.Equal(200, Enumerable.Range(0, 500).Count(_ => policy.Keep(With(s_tooLong))));

        Assert.Equal(KeepPolicy.KeptPerFault, Enumerable.Range(0, 500).Count(_ => policy.Keep(With(s_tooLong, s_padding))));
        Assert.Equal(KeepPolicy.KeptPerFault, Enumerable.Range(0, 500).Count(_ => policy.Keep(With(s_padding))));
    }

    [Fact]
    public void Minor_messages_have_a_total_of_their_own_and_are_no_errors() {
        RunTotals totals = new RunTotals().With(MessageStatus.Minor).With(MessageStatus.Valid);

        Assert.Equal(new RunTotals(2, 0, 0, 0, 0, 1), totals);
        Assert.False(totals.HasErrors);
    }

    [Fact]
    public void Report_names_the_result() {
        var writer = new StringWriter();

        MessageReport.WriteCsv(writer, [With(s_padding, s_tooLong, s_missing)]);

        Assert.Equal(["Minor", "Malformed", "Missing parameters"], writer.ToString().TrimEnd().Split(writer.NewLine).Skip(1).Select(line => line.Split(',')[2]));
    }

    private static CheckedMessage With(params MessageFinding[] findings) => new(Harbour.Update(Harbour.Consignment), findings);
}
