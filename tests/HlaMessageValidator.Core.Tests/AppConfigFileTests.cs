using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Configuration;

namespace HlaMessageValidator.Core.Tests;

public sealed class AppConfigFileTests : IDisposable {
    private readonly TemporaryFolder _folder = new();

    private string FilePath => _folder.PathOf("config.json");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Configuration_comes_back_as_saved() {
        var issue = new IgnoredIssue { ClassName = "A.B", FieldPath = "C", Code = "WIRE3001", Value = "65535", Note = "Known", AddedAt = new DateTimeOffset(2026, 12, 24, 10, 0, 0, TimeSpan.FromHours(8)) };
        AppConfig config = new AppConfig { Theme = AppTheme.Dark, MessageLimit = 50 }
            .With(new Connection { FederationName = "Harbour", FomFiles = ["a.fed", "a.omt"], RidFile = "r.mtl", HasRtiexec = false, IgnoredIssues = [issue] });

        new AppConfigFile(FilePath).Save(config);
        AppConfig loaded = new AppConfigFile(FilePath).Load();

        Assert.Equal(config with { Connections = [] }, loaded with { Connections = [] });
        Assert.Equal(config.Connections[0] with { FomFiles = [], IgnoredIssues = [] }, loaded.Connections[0] with { FomFiles = [], IgnoredIssues = [] });
        Assert.Equal([issue], loaded.Connections[0].IgnoredIssues);
        Assert.DoesNotContain("Value is 65535", File.ReadAllText(FilePath));
        Assert.Equal(["a.fed", "a.omt"], loaded.Connections[0].FomFiles);
    }

    [Fact]
    public void Folder_an_earlier_build_saved_is_ignored() {
        File.WriteAllText(FilePath, """{ "Connections": [], "MessageLimit": 50, "RunsFolder": "D:\\Runs" }""");
        var file = new AppConfigFile(FilePath);

        Assert.Equal(50, file.Load().MessageLimit);
        Assert.Equal(_folder.Path, file.Folder);
    }

    [Fact]
    public void First_versions_file_becomes_one_connection() {
        File.WriteAllText(FilePath, """
            { "FomFiles": ["C:\\a.xml"], "FederationName": "Harbour", "FederateName": "Me", "RtiFolder": "C:\\MAK", "RidFile": "C:\\r.mtl",
              "HasRtiexec": false, "AddModules": true, "RequestCurrentValues": true }
            """);

        Connection connection = Assert.Single(new AppConfigFile(FilePath).Load().Connections);

        Assert.Equal(("Harbour", "Harbour", "Me", @"C:\MAK", @"C:\r.mtl"),
            (connection.Name, connection.FederationName, connection.FederateName, connection.RtiFolder, connection.RidFile));
        Assert.False(connection.HasRtiexec);
        Assert.True(connection.RequestCurrentValues);
        Assert.Equal([@"C:\a.xml"], connection.FomFiles);
        Assert.Empty(connection.IgnoredIssues);
    }

    [Fact]
    public void Damaged_file_is_kept_aside() {
        File.WriteAllText(FilePath, "{ \"Connections\": [");

        Assert.Empty(new AppConfigFile(FilePath).Load().Connections);
        Assert.Equal("{ \"Connections\": [", File.ReadAllText(_folder.PathOf("config.damaged.json")));
    }

    [Fact]
    public void Second_connection_to_the_same_federation_gets_a_number_and_keeps_it() {
        var second = new Connection { FederationName = "Harbour" };
        AppConfig config = new AppConfig().With(new Connection { FederationName = "Harbour" }).With(second);

        Assert.Equal(["Harbour", "Harbour (2)"], config.Connections.Select(connection => connection.Name));
        Assert.Equal(["Harbour", "Harbour (2)"], config.With(second with { FederateName = "Other" }).Connections.Select(connection => connection.Name));
        Assert.Single(config.Without(second.Id).Connections);
    }

    [Fact]
    public void Connection_keeps_its_name_until_its_federation_changes() {
        var connection = new Connection { FederationName = "Harbour", Name = "Test bench" };
        var config = new AppConfig { Connections = [connection] };

        Assert.Equal("Test bench", config.With(connection with { FederateName = "Other" }).Connections[0].Name);
        Assert.Equal("Bay", config.With(connection with { FederationName = "Bay" }).Connections[0].Name);
    }

    [Fact]
    public void Limit_out_of_range_is_brought_back() {
        File.WriteAllText(FilePath, "{ \"Connections\": [], \"MessageLimit\": -5 }");

        Assert.Equal(AppConfig.LowestMessageLimit, new AppConfigFile(FilePath).Load().MessageLimit);
    }
}
