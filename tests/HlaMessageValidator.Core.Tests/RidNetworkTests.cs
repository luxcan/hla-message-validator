using HlaMessageValidator.Core.Federation;

namespace HlaMessageValidator.Core.Tests;

public class RidNetworkTests {
    private const string Decides = "(setqb RTI_configureConnectionWithRid 1)\n(setqb RTI_tcpForwarderAddr \"192.0.2.24\")\n(setqb RTI_tcpPort 4000)\n(setqb RTI_destAddrString \"229.7.7.7\")\n(setqb RTI_udpPort 5000)\n";

    [Fact]
    public void Rtiexec_gives_its_address_and_port() {
        RidNetwork network = RidNetwork.Parse(Decides + "(setqb RTI_useRtiExec 1)");

        Assert.Equal(new RidNetwork(RidNetworkKind.Rtiexec, "192.0.2.24", "4000"), network);
        Assert.Equal("rtiexec on 192.0.2.24, port 4000", network.Describe());
    }

    [Fact]
    public void No_rtiexec_gives_the_multicast_address_and_port() {
        RidNetwork network = RidNetwork.Parse(Decides + "(setqb RTI_useRtiExec 0)");

        Assert.Equal(new RidNetwork(RidNetworkKind.NoRtiexec, "229.7.7.7", "5000"), network);
    }

    [Theory]
    [InlineData("")]
    [InlineData("(setqb RTI_configureConnectionWithRid 0)\n(setqb RTI_useRtiExec 1)")]
    [InlineData("(setqb RTI_useRtiExec 1)")]
    [InlineData(";; (setqb RTI_configureConnectionWithRid 1)\n(setqb RTI_useRtiExec 1)")]
    [InlineData("(setqb RTI_configureConnectionWithRid 1)")]
    [InlineData("not a RID file")]
    public void Anything_the_file_does_not_decide_is_left_to_the_assistant(string text) {
        Assert.Equal(RidNetworkKind.LeftToAssistant, RidNetwork.Parse(text).Kind);
    }

    [Fact]
    public void Full_compliance_forces_an_rtiexec() {
        Assert.Equal(RidNetworkKind.Rtiexec, RidNetwork.Parse(Decides + "(setqb RTI_useRtiExec 0)\n(setqb RTI_forceFullCompliance 1)").Kind);
    }

    [Fact]
    public void Discovered_rtiexec_has_no_address() {
        RidNetwork network = RidNetwork.Parse(Decides + "(setqb RTI_useRtiExec 1)\n(setqb RTI_mcastDiscoveryEnabled 1)");

        Assert.Equal("rtiexec, found automatically", network.Describe());
    }

    [Theory]
    [InlineData("(setqb RTI_useRtiExec 1)", "rtiexec, but the file gives no address")]
    [InlineData("(setqb RTI_useRtiExec 1)\n(setqb RTI_tcpForwarderAddr \"10.0.0.1\")", "rtiexec on 10.0.0.1")]
    [InlineData("(setqb RTI_useRtiExec 0)", "no rtiexec")]
    [InlineData("(setqb RTI_useRtiExec 0)\n(setqb RTI_udpPort 5000)", "no rtiexec, port 5000")]
    public void What_the_file_does_not_give_is_left_out(string text, string description) {
        Assert.Equal(description, RidNetwork.Parse("(setqb RTI_configureConnectionWithRid 1)\n" + text).Describe());
    }

    [Theory]
    [InlineData("", "No RID file is chosen.")]
    [InlineData("no-such-file.mtl", "The RID file can't be read: ")]
    [InlineData("a\0b", "The RID file can't be read: ")]
    public void File_that_cannot_be_read_is_explained(string path, string start) {
        Assert.StartsWith(start, Assert.Throws<ListenerException>(() => RidNetwork.Read(path)).Message);
    }

    [Fact]
    public void Last_setting_wins_and_trailing_comments_are_ignored() {
        RidNetwork network = RidNetwork.Parse(Decides + "(setqb RTI_useRtiExec 0)\r\n  (setqb RTI_useRtiExec 1) ;; (setqb RTI_useRtiExec 0)\r\n(setqb RTI_tcpForwarderAddr \"127.0.0.1\")\r\n");

        Assert.Equal("rtiexec on this computer, port 4000", network.Describe());
    }
}
