using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Federation;

namespace HlaMessageValidator.Core.Tests;

public class ListenerProtocolTests {
    private static readonly ListenerSettings s_settings = new("Harbour\tOne", "Checker", @"C:\RTI", "", HasRtiexec: true, AddModules: true, RequestCurrentValues: true);

    [Fact]
    public void Join_escapes_its_fields() {
        Assert.Equal("JOIN\tHarbour\\tOne\tChecker\t1\t0\tC:\\\\foms\\\\a.xml", ListenerProtocol.Join(s_settings, [@"C:\foms\a.xml"]));
    }

    [Fact]
    public void Subscribe_names_the_class_and_every_member() {
        CheckedClass request = Harbour.Evolved.Checker.InteractionClasses.Single(interaction => interaction.Name == Harbour.BerthRequest);

        Assert.Equal(
            "INTERACTION\t" + Harbour.BerthRequest + "\tSentBy\tVesselCallSign\tRequestedBerth\tArrivalDelay",
            ListenerProtocol.Subscribe(request));
    }

    [Fact]
    public void Update_line_is_read() {
        var received = Assert.IsType<ListenerEvent.Received>(
            ListenerProtocol.Parse("UPDATE\tHLAobjectRoot.Vessel\tShip\\\\1\tTraffic\t12.5\tDraught\t0a0B\tCallSign\t"));

        Assert.Equal(MessageKind.ObjectUpdate, received.Kind);
        Assert.Equal(@"Ship\1", received.ObjectName);
        Assert.Equal("Traffic", received.Sender);
        Assert.Equal("12.5", received.LogicalTime);
        Assert.Equal(["Draught", "CallSign"], received.Members.Select(member => member.Name));
        Assert.Equal([0x0A, 0x0B], received.Members[0].Value);
        Assert.Empty(received.Members[1].Value);
    }

    [Fact]
    public void Interaction_without_parameters_is_read() {
        var received = Assert.IsType<ListenerEvent.Received>(ListenerProtocol.Parse("INTERACTION\tHLAinteractionRoot.CargoEvent\t\t"));

        Assert.Equal(MessageKind.Interaction, received.Kind);
        Assert.Empty(received.Members);
    }

    [Fact]
    public void Status_lines_are_read() {
        Assert.IsType<ListenerEvent.Joined>(ListenerProtocol.Parse("JOINED"));
        Assert.IsType<ListenerEvent.Listening>(ListenerProtocol.Parse("LISTENING"));
        Assert.Equal(new ListenerEvent.NotInFederation(MessageKind.Interaction, "A.B", "C"), ListenerProtocol.Parse("ABSENT\tINTERACTION\tA.B\tC"));
        Assert.Equal(new ListenerEvent.Problem("Line 1\nLine 2", IsFatal: true), ListenerProtocol.Parse("FATAL\tLine 1\\nLine 2"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Using MAK RTI version 5.0.1")]
    [InlineData("UPDATE\tA.B\tShip\tTraffic\t\tDraught")]
    [InlineData("UPDATE\tA.B\tShip\tTraffic\t\tDraught\txyz")]
    public void Unreadable_line_is_a_format_error(string line) {
        Assert.Throws<FormatException>(() => ListenerProtocol.Parse(line));
    }
}
