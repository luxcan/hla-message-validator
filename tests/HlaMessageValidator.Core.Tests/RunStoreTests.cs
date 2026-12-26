using HlaMessageValidator.Core.Checking;
using HlaMessageValidator.Core.Runs;

namespace HlaMessageValidator.Core.Tests;

public sealed class RunStoreTests : IDisposable {
    private static readonly RunDescription s_description = new("id1", "HarbourLive", "Harbour", "HLA Evolved", @"C:\rid.mtl");
    private static readonly DateTimeOffset s_start = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Run_comes_back_as_it_was_after_its_fom_files_are_gone() {
        string fomFile = _folder.PathOf("Harbour.xml");
        File.Copy(Harbour.PathOf("Harbour-1516-2010.xml"), fomFile);
        LoadedFom fom = LoadedFom.Load([fomFile]);
        CheckedMessage message = fom.Checker.Check(Harbour.Update(Harbour.Vessel, ("PassengerCount", Harbour.Int16(7)), ("Position", Harbour.Float64(1.3))));
        RunStore store = RunStore.Open(_folder.Path);

        var ignored = new IgnoredTally();
        var issue = new IgnoredIssue { ClassName = Harbour.Vessel, FieldPath = "MainCargo", Code = "WIRE3001", Value = "99", Note = "Known", AddedAt = s_start };
        ignored.Use([issue]);
        RunWriter writer = store.Begin(s_description, fom, s_start, ignored);
        ignored.Add([issue]);
        writer.Add(message);
        writer.Add(new RunNotice(s_start, "A notice"));
        writer.SetTotals(new RunTotals(20, 1, 0, 2, 3, 4));
        await writer.EndAsync(s_start.AddMinutes(5));
        File.Delete(fomFile);
        SavedRun run = RunStore.Open(_folder.Path).Load(writer.RunId)!;

        Assert.Equal(new RunSummary(writer.RunId, s_description, s_start, s_start.AddMinutes(5), new RunTotals(20, 1, 0, 2, 3, 4)), run.Summary);
        Assert.Equal([new IgnoredCount(issue, 1)], run.Ignored);
        Assert.Equal([new RunNotice(s_start, "A notice")], run.Notices);
        (CheckedMessage saved, MessageStatus countedAs) = Assert.Single(run.Messages);
        Assert.Equal(message.Status, countedAs);
        Assert.Equal(message.Findings, saved.Findings);
        Assert.Equal(message.Status, saved.Status);
        Assert.Equal(message.Message with { Members = [] }, saved.Message with { Members = [] });
        Assert.Equal(message.Message.Members.Select(member => member.Value), saved.Message.Members.Select(member => member.Value));
        Assert.Equal("7", run.Fom.Checker.Decode(saved.Message, saved.Message.Members[0])!.Value.GetDisplayText());
    }

    [Fact]
    public async Task Message_keeps_what_it_counts_as_after_an_issue_in_it_is_ignored() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        CheckedMessage message = Malformed();
        writer.Add(message);
        writer.CountAs(message.Message.Sequence, MessageStatus.Ignored);
        await writer.EndAsync(s_start);

        SavedMessage saved = Assert.Single(store.Load(writer.RunId)!.Messages);

        Assert.Equal((MessageStatus.Malformed, MessageStatus.Ignored), (saved.Message.Status, saved.CountedAs));
    }

    [Fact]
    public async Task Messages_are_saved_while_the_run_goes_on() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        writer.Add(Malformed());

        for (int i = 0; i < 50 && store.Load(writer.RunId)!.Messages.Count == 0; i++) {
            await Task.Delay(100);
        }

        SavedRun live = store.Load(writer.RunId)!;
        Assert.Single(live.Messages);
        Assert.Null(live.Summary.EndedAt);
        await writer.EndAsync(s_start);
    }

    [Fact]
    public async Task Runs_are_listed_newest_first_and_share_fom_copies_until_the_last_is_deleted() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter first = store.Begin(s_description, Harbour.Hla13, s_start, new IgnoredTally());
        await first.EndAsync(s_start);
        RunWriter second = store.Begin(s_description, Harbour.Hla13, s_start.AddHours(1), new IgnoredTally());
        await second.EndAsync(s_start.AddHours(1));

        Assert.Equal([second.RunId, first.RunId], store.List().Select(run => run.Id));

        store.Delete(first.RunId);

        Assert.Null(store.Load(first.RunId));
        Assert.NotNull(store.Load(second.RunId));
    }

    [Fact]
    public async Task Failure_to_save_is_reported_once_and_does_not_throw() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        var failures = new List<string>();
        writer.Failed += failures.Add;
        CheckedMessage message = Malformed();

        // The same number twice breaks a rule of the database.
        writer.Add(message);
        writer.Add(message);
        await writer.EndAsync(s_start);

        Assert.Single(failures);
    }

    [Fact]
    public async Task Runs_saved_before_there_were_ignored_issues_still_open() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        writer.Add(Malformed());
        writer.SetTotals(new RunTotals(5, 1, 0, 0));
        await writer.EndAsync(s_start);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.PathOf("runs.db")}")) {
            connection.Open();
            RunStore.Execute(connection, "ALTER TABLE run DROP COLUMN ignored; ALTER TABLE run DROP COLUMN minor; ALTER TABLE run DROP COLUMN values_not_in_fom; ALTER TABLE message DROP COLUMN counted_as; DROP TABLE run_ignored_issue; PRAGMA user_version = 1");
        }

        // A connection opened before the change would still remember the newer tables.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        SavedRun run = RunStore.Open(_folder.Path).Load(writer.RunId)!;

        Assert.Equal(new RunTotals(5, 1, 0, 0), run.Summary.Totals);
        Assert.Equal(MessageStatus.Malformed, Assert.Single(run.Messages).CountedAs);
        Assert.Empty(run.Ignored);
    }

    [Fact]
    public async Task Padding_saved_as_malformed_by_an_older_version_comes_back_as_minor() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        writer.Add(new CheckedMessage(Harbour.Update(Harbour.Vessel), [new MessageFinding(FindingCategory.Malformed, FindingCodes.NonZeroPadding, "A", "A.B", 1, 1, "")]));
        writer.SetTotals(new RunTotals(5, 1, 0, 0));
        await writer.EndAsync(s_start);

        // The first version didn't save what a message counted as.
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.PathOf("runs.db")}")) {
            connection.Open();
            RunStore.Execute(connection, "UPDATE message SET counted_as = NULL");
        }

        SavedRun run = store.Load(writer.RunId)!;
        SavedMessage saved = Assert.Single(run.Messages);

        Assert.Equal((MessageStatus.Minor, MessageStatus.Malformed), (saved.Message.Status, saved.CountedAs));
        Assert.Equal(new RunTotals(5, 0, 0, 0, 0, 1), run.Summary.Totals.Rejudged(saved.CountedAs, saved.Message.Status));
    }

    [Fact]
    public async Task Upgrade_moves_padding_out_of_the_malformed_total_of_ended_runs() {
        MessageFinding padding = new(FindingCategory.Malformed, FindingCodes.NonZeroPadding, "A", "A.B", 1, 1, "");
        MessageFinding tooLong = new(FindingCategory.Malformed, "WIRE2002", "C", "C", 1, 1, "");
        MessageFinding missing = new(FindingCategory.MissingParameter, FindingCodes.MissingParameter, "D", "D", null, null, "");
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        MessageFinding[][] messages = [[padding], [padding, padding], [padding, tooLong], [padding, missing], [tooLong], [missing]];
        for (int i = 0; i < messages.Length; i++) {
            writer.Add(new CheckedMessage(Harbour.Update(Harbour.Vessel) with { Sequence = i + 1 }, messages[i]));
        }

        // Two more were malformed but only counted.
        writer.SetTotals(new RunTotals(20, 7, 1, 0));
        await writer.EndAsync(s_start);
        RunWriter live = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        live.Add(new CheckedMessage(Harbour.Update(Harbour.Vessel), [padding]));
        live.SetTotals(new RunTotals(1, 1, 0, 0));
        await live.EndAsync(s_start);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.PathOf("runs.db")}")) {
            connection.Open();
            RunStore.Execute(connection, $"UPDATE run SET ended_utc = NULL WHERE id = {live.RunId}; ALTER TABLE run DROP COLUMN minor; ALTER TABLE run DROP COLUMN values_not_in_fom; PRAGMA user_version = 2");
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        store = RunStore.Open(_folder.Path);

        Assert.Equal(new RunTotals(20, 4, 2, 0, 0, 2), store.List().Single(run => run.Id == writer.RunId).Totals);
        Assert.Equal(new RunTotals(1, 1, 0, 0), store.List().Single(run => run.Id == live.RunId).Totals);
        Assert.All(store.Load(writer.RunId)!.Messages, saved => Assert.Equal(saved.Message.Status, saved.CountedAs));
        Assert.Equal((MessageStatus.Minor, MessageStatus.Malformed), store.Load(live.RunId)!.Messages.Select(saved => (saved.Message.Status, saved.CountedAs)).Single());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Upgrade_moves_values_not_in_the_fom_out_of_the_malformed_total_of_ended_runs(int fromVersion) {
        MessageFinding value = new(FindingCategory.Malformed, FindingCodes.ValueNotInFom, "A", "A", 0, 4, "", "B=1", "9");
        MessageFinding padding = new(FindingCategory.Malformed, FindingCodes.NonZeroPadding, "A", "A.B", 1, 1, "");
        MessageFinding tooLong = new(FindingCategory.Malformed, "WIRE2002", "C", "C", 1, 1, "");
        MessageFinding missing = new(FindingCategory.MissingParameter, FindingCodes.MissingParameter, "D", "D", null, null, "");
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        MessageFinding[][] messages = [[value], [value, padding], [value, missing], [value, tooLong], [tooLong], [missing]];
        for (int i = 0; i < messages.Length; i++) {
            writer.Add(new CheckedMessage(Harbour.Update(Harbour.Vessel) with { Sequence = i + 1 }, messages[i]));
        }

        // Two more were malformed but only counted.
        writer.SetTotals(new RunTotals(20, 7, 1, 0));
        await writer.EndAsync(s_start);
        RunWriter live = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        live.Add(new CheckedMessage(Harbour.Update(Harbour.Vessel), [value]));
        live.SetTotals(new RunTotals(1, 1, 0, 0));
        await live.EndAsync(s_start);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.PathOf("runs.db")}")) {
            connection.Open();
            RunStore.Execute(connection, $"""
                UPDATE run SET ended_utc = NULL WHERE id = {live.RunId};
                ALTER TABLE run DROP COLUMN values_not_in_fom;
                {(fromVersion < 3 ? "ALTER TABLE run DROP COLUMN minor;" : "")}
                PRAGMA user_version = {fromVersion}
                """);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        store = RunStore.Open(_folder.Path);

        Assert.Equal(new RunTotals(20, 4, 1, 0, 0, 0, 3), store.List().Single(run => run.Id == writer.RunId).Totals);
        Assert.Equal(new RunTotals(1, 1, 0, 0), store.List().Single(run => run.Id == live.RunId).Totals);
        Assert.All(store.Load(writer.RunId)!.Messages, saved => Assert.Equal(saved.Message.Status, saved.CountedAs));
        Assert.Equal((MessageStatus.ValueNotInFom, MessageStatus.Malformed), store.Load(live.RunId)!.Messages.Select(saved => (saved.Message.Status, saved.CountedAs)).Single());
    }

    [Fact]
    public async Task Value_not_in_the_fom_from_the_first_version_starts_from_malformed() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        writer.Add(Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, ("MainCargo", Harbour.Int32(99)))));
        writer.SetTotals(new RunTotals(5, 1, 0, 0));
        await writer.EndAsync(s_start);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.PathOf("runs.db")}")) {
            connection.Open();
            RunStore.Execute(connection, "UPDATE message SET counted_as = NULL");
        }

        SavedRun run = store.Load(writer.RunId)!;
        SavedMessage saved = Assert.Single(run.Messages);

        Assert.Equal(new RunTotals(5, 0, 0, 0, 0, 0, 1), run.Summary.Totals.Rejudged(saved.CountedAs, saved.Message.Status));
    }

    [Fact]
    public async Task Total_of_values_not_in_the_fom_is_saved() {
        RunStore store = RunStore.Open(_folder.Path);
        RunWriter writer = store.Begin(s_description, Harbour.Evolved, s_start, new IgnoredTally());
        writer.SetTotals(new RunTotals(9, 1, 2, 0, 0, 1, 4));
        await writer.EndAsync(s_start);

        Assert.Equal(new RunTotals(9, 1, 2, 0, 0, 1, 4), Assert.Single(store.List()).Totals);
    }

    [Fact]
    public void Runs_from_a_newer_version_say_so() {
        RunStore.Open(_folder.Path);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.PathOf("runs.db")}")) {
            connection.Open();
            RunStore.Execute(connection, "PRAGMA user_version = 999");
        }

        string message = Assert.Throws<RunStoreException>(() => RunStore.Open(_folder.Path)).Message;

        Assert.Equal($"The saved runs in {_folder.Path} were saved by a newer version of this app. Use that version to open them.", message);
    }

    [Theory]
    [InlineData(@"\\server\tools\Validator", "DELETE")]
    [InlineData(@"C:\Tools\Validator", "WAL")]
    public void Database_on_a_network_share_does_not_use_wal(string folder, string mode) =>
        Assert.Equal(mode, RunStore.JournalModeFor(folder));

    [Fact]
    public void Folder_that_cannot_be_used_is_explained() {
        string file = _folder.PathOf("a-file");
        File.WriteAllText(file, "");

        Assert.Contains(file, Assert.Throws<RunStoreException>(() => RunStore.Open(file)).Message);
    }

    private static CheckedMessage Malformed() => Harbour.Evolved.Checker.Check(Harbour.Update(Harbour.Vessel, ("PassengerCount", [1])));
}
