using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Federation;

namespace HlaMessageValidator.Core.Tests;

public class LoadedFomTests {
    [Fact]
    public void Version_comes_from_the_files() {
        Assert.Equal(HlaVersion.Evolved, Harbour.Evolved.Version);
        Assert.Equal(HlaVersion.Hla13, Harbour.Hla13.Version);
    }

    [Fact]
    public void Datatypes_that_cannot_be_checked_are_listed_as_problems() {
        Assert.Empty(Harbour.Evolved.Problems);
        Assert.Contains(Harbour.Hla13.Problems, problem => problem.Contains("string", StringComparison.Ordinal));
        Assert.All(Harbour.Hla13.Problems, problem => Assert.Matches(@"^[^:]+.* \(.*(FOM|WIRE)\d{4}\)\.$", problem));
    }

    [Fact]
    public void Fom_for_another_standard_is_named_and_refused() {
        using var folder = new TemporaryFolder();
        string file = folder.PathOf("other.xml");
        File.WriteAllText(file, File.ReadAllText(Harbour.PathOf("Harbour-1516-2010.xml")).Replace("IEEE1516-2010", "IEEE1516-2025"));

        string message = Assert.Throws<FomLoadException>(() => LoadedFom.Load([file])).Message;

        Assert.StartsWith("This FOM is for IEEE 1516-2025, which the app doesn't support. Choose an HLA 1.3", message);
    }

    [Fact]
    public void Files_that_are_not_a_fom_are_refused() {
        Assert.Throws<FomLoadException>(() => LoadedFom.Load([]));
        Assert.Throws<FomLoadException>(() => LoadedFom.Load([Harbour.PathOf("no-such-file.xml")]));
    }
}
