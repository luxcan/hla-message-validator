using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.Core.Tests;

public class IgnoredIssuesTests {
    [Fact]
    public void Ignored_value_is_ignored_and_another_value_is_not() {
        IgnoredIssues issues = Ignoring(Vessel(("MainCargo", Harbour.Int32(99))));

        Assert.Equal(MessageStatus.Ignored, issues.Apply(Vessel(("MainCargo", Harbour.Int32(99)))).Status);
        Assert.Equal(MessageStatus.ValueNotInFom, issues.Apply(Vessel(("MainCargo", Harbour.Int32(98)))).Status);
    }

    [Fact]
    public void Other_error_in_the_same_message_still_shows() {
        IgnoredIssues issues = Ignoring(Vessel(("MainCargo", Harbour.Int32(99))));

        CheckedMessage message = issues.Apply(Vessel(("MainCargo", Harbour.Int32(99)), ("PassengerCount", [1])));

        Assert.Equal(MessageStatus.Malformed, message.Status);
        Assert.Equal("PassengerCount: The value is too short", MessageReview.Summarise(message));
        MessageReview review = new(Harbour.Evolved.Checker, message);
        Assert.Equal([ReviewResult.Ignored, ReviewResult.Malformed], review.Members.Select(member => member.Result));
        Assert.Equal([new ReviewedField("", "99 (not in the FOM)", false)], review.Members[0].Fields);
        Assert.Contains("Ignored: 99 isn't in the FOM.", review.ToText());
    }

    [Fact]
    public void Same_kind_of_issue_is_ignored_whatever_its_numbers() {
        IgnoredIssues issues = Ignoring(Vessel(("PassengerCount", [0, 1, 0])));

        Assert.Equal(MessageStatus.Ignored, issues.Apply(Vessel(("PassengerCount", [0, 1, 0, 0, 0]))).Status);
        Assert.Equal(MessageStatus.Malformed, issues.Apply(Vessel(("PassengerCount", [0]))).Status);
    }

    [Fact]
    public void Any_value_covers_other_unlisted_values_but_no_other_error() {
        CheckedMessage message = Vessel(("MainCargo", Harbour.Int32(99)));
        var issues = new IgnoredIssues([IgnoredIssue.For(message.Message, message.Findings[0]) with { Value = null }]);

        Assert.Equal(MessageStatus.Ignored, issues.Apply(Vessel(("MainCargo", Harbour.Int32(98)))).Status);
        Assert.Equal(MessageStatus.Malformed, issues.Apply(Vessel(("MainCargo", [0]))).Status);
    }

    [Fact]
    public void Same_error_in_another_class_still_shows() {
        CheckedMessage vessel = Vessel(("PassengerCount", [1]));
        CheckedMessage elsewhere = new(vessel.Message with { ClassName = "HLAobjectRoot.Ferry" }, vessel.Findings);

        Assert.Equal(MessageStatus.Malformed, Ignoring(vessel).Apply(elsewhere).Status);
    }

    [Fact]
    public void Position_in_a_list_does_not_matter() {
        CheckedMessage third = WithPath("Cargo[3].Kind");

        Assert.Equal(MessageStatus.Ignored, Ignoring(third).Apply(WithPath("Cargo[7].Kind")).Status);
    }

    [Fact]
    public void Missing_parameters_are_ignored_one_by_one() {
        CheckedMessage message = Harbour.Evolved.Checker.Check(Harbour.Interaction(Harbour.BerthRequest,
            ("RequestedBerth", Harbour.Int32(4)), ("VesselCallSign", Harbour.AsciiString("KES"))));
        IgnoredIssue sentBy = IgnoredIssue.For(message.Message, message.Findings[0]);
        IgnoredIssue delay = IgnoredIssue.For(message.Message, message.Findings[1]);

        CheckedMessage one = new IgnoredIssues([sentBy]).Apply(message);

        Assert.Equal((MessageStatus.Incomplete, "Missing ArrivalDelay"), (one.Status, MessageReview.Summarise(one)));
        Assert.Equal(MessageStatus.Ignored, new IgnoredIssues([sentBy, delay]).Apply(one).Status);
    }

    [Fact]
    public void Class_the_fom_does_not_have_can_be_ignored() {
        CheckedMessage message = Harbour.Evolved.Checker.Check(Harbour.Update("HLAobjectRoot.Ferry", ("Name", [1])));

        IgnoredIssues issues = Ignoring(message);

        Assert.Equal(MessageStatus.Ignored, issues.Apply(message).Status);
        Assert.Equal("Ferry isn't in the FOM", issues.Issues[0].Describe());
        Assert.Equal(MessageStatus.Malformed, issues.Apply(Vessel(("PassengerCount", [1]))).Status);
    }

    [Fact]
    public void Issue_counts_again_once_it_is_no_longer_ignored() {
        CheckedMessage message = Vessel(("MainCargo", Harbour.Int32(99)));
        CheckedMessage ignored = Ignoring(message).Apply(message);

        Assert.Equal(MessageStatus.ValueNotInFom, new IgnoredIssues([]).Apply(ignored).Status);
    }

    [Fact]
    public void Empty_rule_ignores_nothing() =>
        Assert.Equal(MessageStatus.Malformed, new IgnoredIssues([new IgnoredIssue()]).Apply(Vessel(("PassengerCount", [1]))).Status);

    [Theory]
    [InlineData("WIRE3001", "99", "Value is 99", "MainCargo is 99 in Vessel")]
    [InlineData("WIRE3001", null, "Any value not in the FOM", "Any MainCargo value in Vessel")]
    [InlineData("WIRE2002", null, "Bytes left over", "MainCargo has bytes left over in Vessel")]
    [InlineData("MSG1001", null, "Class not in the FOM", "Vessel isn't in the FOM")]
    public void Rule_is_described_in_words(string code, string? value, string error, string description) {
        var issue = new IgnoredIssue { ClassName = Harbour.Vessel, FieldPath = "MainCargo", Code = code, Value = value };

        Assert.Equal((error, description), (issue.Error, issue.Describe()));
    }

    [Fact]
    public void Ignored_messages_use_none_of_the_limit_and_have_a_total_of_their_own() {
        IgnoredIssues issues = Ignoring(Vessel(("MainCargo", Harbour.Int32(99))));
        var policy = new KeepPolicy(1);
        var totals = new RunTotals();
        foreach (CheckedMessage message in Enumerable.Repeat(Vessel(("MainCargo", Harbour.Int32(99))), 500).Append(Vessel(("PassengerCount", Harbour.Int16(1))))) {
            CheckedMessage judged = issues.Apply(message);
            totals = totals.With(judged.Status);
            Assert.False(policy.Keep(judged));
        }

        Assert.Equal(new RunTotals(501, 0, 0, 0, 500), totals);
        Assert.False(policy.HasLeftOut);
        Assert.Equal(new RunTotals(501, 1, 0, 0, 499), totals.Rejudged(MessageStatus.Ignored, MessageStatus.Malformed));
    }

    [Fact]
    public void Tally_counts_messages_and_keeps_issues_no_longer_used() {
        IgnoredIssue first = new() { Code = "WIRE2002", FieldPath = "A" };
        IgnoredIssue second = new() { Code = "WIRE2002", FieldPath = "B" };
        var tally = new IgnoredTally();
        tally.Use([first]);
        tally.Snapshot(out int before);
        tally.Add([first]);
        tally.Use([second]);

        Assert.Equal([new IgnoredCount(first, 1), new IgnoredCount(second, 0)], tally.Snapshot(out int after));
        Assert.NotEqual(before, after);
    }

    private static CheckedMessage Vessel(params (string Name, byte[] Value)[] members) =>
        Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, members));

    private static CheckedMessage WithPath(string path) => new(
        Harbour.Update(Harbour.Vessel),
        [new MessageFinding(FindingCategory.Malformed, "WIRE2002", "Cargo", path, 0, 1, "")]);

    private static IgnoredIssues Ignoring(CheckedMessage message) =>
        new([IgnoredIssue.For(message.Message, message.Findings[0])]);
}
