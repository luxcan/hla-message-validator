using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.Core.Tests;

public class KeepPolicyTests {
    [Fact]
    public void Only_messages_with_errors_are_kept() {
        var policy = new KeepPolicy(10);

        Assert.False(policy.Keep(Update("PassengerCount", Harbour.Int16(1))));
        Assert.True(policy.Keep(Update("PassengerCount", [1])));
        Assert.True(policy.Keep(Harbour.Evolved.Checker.Check(Harbour.Interaction(Harbour.BerthRequest))));
        Assert.False(policy.HasLeftOut);
    }

    [Fact]
    public void New_fault_is_kept_after_another_has_filled_the_limit() {
        var policy = new KeepPolicy(150);
        int kept = Enumerable.Range(0, 1000).Count(_ => policy.Keep(Update("PassengerCount", [1])));

        Assert.Equal(150, kept);
        Assert.True(policy.HasLeftOut);
        Assert.Equal(KeepPolicy.KeptPerFault, Enumerable.Range(0, 1000).Count(_ => policy.Keep(Update("MainCargo", [2, 0, 0, 0]))));
    }

    private static CheckedMessage Update(string attribute, byte[] value) =>
        Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, (attribute, value)));
}
