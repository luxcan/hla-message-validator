using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Tests;

public class CountedTests {
    [Theory]
    [InlineData(0, "0 messages")]
    [InlineData(1, "1 message")]
    [InlineData(20_018, "20,018 messages")]
    public void Word_fits_the_number(long count, string text) => Assert.Equal(text, Counted.Of(count, "message", "messages"));
}
