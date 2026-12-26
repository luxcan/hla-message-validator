using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.Core.Tests;

public class RunTextTests {
    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(5, 0, 5, true)]
    [InlineData(5, 0, 4, false)]
    [InlineData(5, 1, 4, false)]
    public void Run_without_a_judged_message_checked_nothing(long received, long malformed, long notChecked, bool nothing) =>
        Assert.Equal(nothing, new RunTotals(received, malformed, 0, notChecked).NothingWasChecked);

    private static readonly DateTime s_now = new(2026, 12, 24, 18, 0, 0);

    [Fact]
    public void Dates_say_no_more_than_needed() {
        Assert.Equal("Today, 16:39", RunText.Date(new DateTime(2026, 12, 24, 16, 39, 0), s_now));
        Assert.Equal("18 Dec, 10:12", RunText.Date(new DateTime(2026, 12, 18, 10, 12, 0), s_now));
        Assert.Equal("3 Jan 2025, 09:05", RunText.Date(new DateTime(2025, 1, 3, 9, 5, 0), s_now));
    }

    [Fact]
    public void Lengths_use_one_or_two_units() {
        Assert.Equal("45 s", RunText.Length(TimeSpan.FromSeconds(45.9)));
        Assert.Equal("12 min", RunText.Length(TimeSpan.FromMinutes(12.9)));
        Assert.Equal("1 h 04 min", RunText.Length(new TimeSpan(1, 4, 59)));
        Assert.Equal("26 h 00 min", RunText.Length(TimeSpan.FromHours(26)));
    }
}
