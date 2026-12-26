using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Tests;

public class MessageReportTests {
    [Fact]
    public void Each_fault_is_a_row_and_hostile_text_is_harmless() {
        FederationMessage message = Harbour.Update(Harbour.Vessel, ("PassengerCount", [1]), ("MainCargo", [2, 0, 0, 0])) with { ObjectName = "=1+1", Sender = "A,\"B\"" };
        var writer = new StringWriter();

        MessageReport.WriteCsv(writer, [Harbour.Evolved.Checker.Check(message)], "3 messages, ignored");

        string[] lines = writer.ToString().TrimEnd().Split(writer.NewLine);
        Assert.Equal(4, lines.Length);
        Assert.StartsWith("Message number,Time received,Result,Kind,Class,Object name,", lines[0]);
        Assert.Contains(",2 bytes,1 byte,", lines[1]);
        Assert.Contains(",'=1+1,\"A,\"\"B\"\"\",PassengerCount,", lines[1]);
        Assert.EndsWith(",01", lines[1]);
        Assert.Contains("33554432 isn't in the FOM", lines[2]);
        Assert.Equal("\"3 messages, ignored\"", lines[3]);
    }
}
