using System.Globalization;
using System.Security.Cryptography;
using HlaMessageValidator.Core.Checking;
using Microsoft.Data.Sqlite;

namespace HlaMessageValidator.Core.Runs;

/// <summary>The saved runs in one folder. Every call opens its own database connection, so any thread may use it.</summary>
public sealed class RunStore {
    private const int SchemaVersion = 4;

    private const string FirstSchema = """
        CREATE TABLE run (
          id INTEGER PRIMARY KEY,
          connection_id TEXT NOT NULL,
          connection_name TEXT NOT NULL,
          federation TEXT NOT NULL,
          hla_version TEXT NOT NULL,
          rid_file TEXT NOT NULL,
          started_utc TEXT NOT NULL,
          ended_utc TEXT,
          checked INTEGER NOT NULL DEFAULT 0,
          malformed INTEGER NOT NULL DEFAULT 0,
          missing INTEGER NOT NULL DEFAULT 0,
          not_checked INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE fom_file (hash TEXT PRIMARY KEY, content BLOB NOT NULL);
        CREATE TABLE run_fom (
          run_id INTEGER NOT NULL REFERENCES run(id) ON DELETE CASCADE,
          ord INTEGER NOT NULL,
          file_name TEXT NOT NULL,
          hash TEXT NOT NULL REFERENCES fom_file(hash),
          PRIMARY KEY (run_id, ord)
        );
        CREATE TABLE message (
          id INTEGER PRIMARY KEY,
          run_id INTEGER NOT NULL REFERENCES run(id) ON DELETE CASCADE,
          sequence INTEGER NOT NULL,
          received_utc TEXT NOT NULL,
          kind TEXT NOT NULL,
          class_name TEXT NOT NULL,
          object_name TEXT NOT NULL,
          sender TEXT NOT NULL,
          logical_time TEXT NOT NULL,
          UNIQUE (run_id, sequence)
        );
        CREATE TABLE message_member (
          message_id INTEGER NOT NULL REFERENCES message(id) ON DELETE CASCADE,
          ord INTEGER NOT NULL,
          name TEXT NOT NULL,
          value BLOB NOT NULL,
          PRIMARY KEY (message_id, ord)
        );
        CREATE TABLE message_finding (
          message_id INTEGER NOT NULL REFERENCES message(id) ON DELETE CASCADE,
          ord INTEGER NOT NULL,
          category TEXT NOT NULL,
          code TEXT NOT NULL,
          member TEXT NOT NULL,
          field_path TEXT NOT NULL,
          first_byte INTEGER,
          byte_count INTEGER,
          text TEXT NOT NULL,
          expected TEXT,
          actual TEXT,
          PRIMARY KEY (message_id, ord)
        );
        CREATE TABLE notice (
          run_id INTEGER NOT NULL REFERENCES run(id) ON DELETE CASCADE,
          at_utc TEXT NOT NULL,
          text TEXT NOT NULL
        );
        CREATE INDEX notice_by_run ON notice (run_id);
        """;

    // What version 2 added. A new database gets the first schema and then this, so both ways end up the same.
    private const string IgnoredSchema = """
        ALTER TABLE run ADD COLUMN ignored INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE message ADD COLUMN counted_as TEXT;
        CREATE TABLE run_ignored_issue (
          run_id INTEGER NOT NULL REFERENCES run(id) ON DELETE CASCADE,
          ord INTEGER NOT NULL,
          class_name TEXT NOT NULL,
          field_path TEXT NOT NULL,
          code TEXT NOT NULL,
          value TEXT,
          note TEXT NOT NULL,
          added_utc TEXT NOT NULL,
          messages INTEGER NOT NULL,
          PRIMARY KEY (run_id, ord)
        );
        """;

    // What version 3 added. Padding counted as malformed until then, so kept messages with no other malformed value move
    // to where they count now, in the message and in its run's totals together. Not in a run without an end: an older
    // copy of the app may still be writing its totals. Those are judged again when they are opened, as every run is.
    private const string MinorSchema = """
        ALTER TABLE run ADD COLUMN minor INTEGER NOT NULL DEFAULT 0;
        CREATE TEMP TABLE moved AS
          SELECT m.id, m.run_id,
                 EXISTS (SELECT 1 FROM message_finding f WHERE f.message_id = m.id AND f.category = 'MissingParameter') AS is_missing
          FROM message m
          WHERE (m.counted_as IS NULL OR m.counted_as = 'Malformed')
            AND m.run_id IN (SELECT id FROM run WHERE ended_utc IS NOT NULL)
            AND EXISTS (SELECT 1 FROM message_finding f WHERE f.message_id = m.id AND f.code = 'WIRE2003')
            AND NOT EXISTS (SELECT 1 FROM message_finding f WHERE f.message_id = m.id AND f.category = 'Malformed' AND f.code <> 'WIRE2003');
        UPDATE message SET counted_as = (SELECT CASE WHEN is_missing THEN 'Incomplete' ELSE 'Minor' END FROM moved WHERE moved.id = message.id)
          WHERE id IN (SELECT id FROM moved);
        UPDATE run SET
          malformed = malformed - (SELECT COUNT(*) FROM moved WHERE run_id = run.id),
          missing = missing + (SELECT COUNT(*) FROM moved WHERE run_id = run.id AND is_missing),
          minor = (SELECT COUNT(*) FROM moved WHERE run_id = run.id AND NOT is_missing)
          WHERE id IN (SELECT run_id FROM moved);
        DROP TABLE moved;
        """;

    // What version 4 added. A value the FOM doesn't list counted as malformed until then. Kept messages with no other
    // malformed value move, as they did for version 3, and again not in a run without an end. One whose other malformed
    // value was ignored stays, because this doesn't look at what was ignored. Opening the run judges it right.
    private const string ValuesSchema = """
        ALTER TABLE run ADD COLUMN values_not_in_fom INTEGER NOT NULL DEFAULT 0;
        CREATE TEMP TABLE moved AS
          SELECT m.id, m.run_id
          FROM message m
          WHERE (m.counted_as IS NULL OR m.counted_as = 'Malformed')
            AND m.run_id IN (SELECT id FROM run WHERE ended_utc IS NOT NULL)
            AND EXISTS (SELECT 1 FROM message_finding f WHERE f.message_id = m.id AND f.code = 'WIRE3001')
            AND NOT EXISTS (SELECT 1 FROM message_finding f WHERE f.message_id = m.id AND f.category = 'Malformed' AND f.code NOT IN ('WIRE2003', 'WIRE3001'));
        UPDATE message SET counted_as = 'ValueNotInFom' WHERE id IN (SELECT id FROM moved);
        UPDATE run SET
          malformed = malformed - (SELECT COUNT(*) FROM moved WHERE run_id = run.id),
          values_not_in_fom = (SELECT COUNT(*) FROM moved WHERE run_id = run.id)
          WHERE id IN (SELECT run_id FROM moved);
        DROP TABLE moved;
        """;

    private readonly string _connectionString;

    private RunStore(string folder) {
        Folder = folder;
        _connectionString = new SqliteConnectionStringBuilder {
            DataSource = Path.Combine(folder, "runs.db"),
            ForeignKeys = true,
            DefaultTimeout = 5,
        }.ToString();
    }

    /// <summary>The folder that holds the database.</summary>
    public string Folder { get; }

    /// <summary>Opens the saved runs in <paramref name="folder"/>, creating the folder and the database when they don't exist.</summary>
    /// <exception cref="RunStoreException">The folder or the database can't be used.</exception>
    public static RunStore Open(string folder) {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return Guarded(folder, () => {
            Directory.CreateDirectory(folder);
            var store = new RunStore(folder);
            using SqliteConnection connection = store.Connect();
            Execute(connection, $"PRAGMA journal_mode = {JournalModeFor(folder)}");
            if (VersionOf(connection) < SchemaVersion) {
                using SqliteTransaction transaction = connection.BeginTransaction();

                // Read again inside the transaction: another copy of the app may have just done this.
                long version = VersionOf(connection);
                if (version < 1) {
                    Execute(connection, FirstSchema);
                }

                if (version < 2) {
                    Execute(connection, IgnoredSchema);
                }

                if (version < 3) {
                    Execute(connection, MinorSchema);
                }

                if (version < 4) {
                    Execute(connection, ValuesSchema);
                }

                Execute(connection, $"PRAGMA user_version = {Math.Max(version, SchemaVersion)}");
                transaction.Commit();
            }

            if (VersionOf(connection) > SchemaVersion) {
                throw new RunStoreException($"The saved runs in {folder} were saved by a newer version of this app. Use that version to open them.");
            }

            return store;
        });
    }

    /// <summary>Starts a new run, with a copy of its FOM files.</summary>
    /// <param name="ignored">The run's count of ignored issues, saved as it grows.</param>
    /// <exception cref="RunStoreException">The run can't be saved.</exception>
    public RunWriter Begin(RunDescription description, LoadedFom fom, DateTimeOffset startedAt, IgnoredTally ignored) {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(fom);
        ArgumentNullException.ThrowIfNull(ignored);
        return Guarded(Folder, () => {
            SqliteConnection connection = Connect();
            try {
                using SqliteTransaction transaction = connection.BeginTransaction();
                long id = (long)Command(connection, """
                    INSERT INTO run (connection_id, connection_name, federation, hla_version, rid_file, started_utc)
                    VALUES ($connection, $name, $federation, $version, $rid, $started) RETURNING id
                    """,
                    ("$connection", description.ConnectionId), ("$name", description.ConnectionName), ("$federation", description.Federation),
                    ("$version", description.HlaVersion), ("$rid", description.RidFile), ("$started", Text(startedAt))).ExecuteScalar()!;
                for (int i = 0; i < fom.Files.Count; i++) {
                    byte[] content = File.ReadAllBytes(fom.Files[i]);
                    string hash = Convert.ToHexStringLower(SHA256.HashData(content));
                    Execute(connection, "INSERT OR IGNORE INTO fom_file (hash, content) VALUES ($hash, $content)", ("$hash", hash), ("$content", content));
                    Execute(connection, "INSERT INTO run_fom (run_id, ord, file_name, hash) VALUES ($run, $ord, $name, $hash)",
                        ("$run", id), ("$ord", i), ("$name", Path.GetFileName(fom.Files[i])), ("$hash", hash));
                }

                transaction.Commit();
                return new RunWriter(connection, id, ignored);
            } catch {
                connection.Dispose();
                throw;
            }
        });
    }

    /// <summary>Every run, newest first.</summary>
    /// <exception cref="RunStoreException">The runs can't be read.</exception>
    public IReadOnlyList<RunSummary> List() => Guarded(Folder, () => {
        using SqliteConnection connection = Connect();
        return ReadSummaries(connection, "ORDER BY started_utc DESC, id DESC");
    });

    /// <summary>Reads a run with its messages; null when it no longer exists.</summary>
    /// <exception cref="RunStoreException">The run can't be read.</exception>
    /// <exception cref="FomLoadException">The run's copy of its FOM can't be loaded.</exception>
    public SavedRun? Load(long id) => Guarded(Folder, () => {
        using SqliteConnection connection = Connect();
        RunSummary? summary = ReadSummaries(connection, "WHERE id = $id", ("$id", id)).SingleOrDefault();
        return summary is null
            ? null
            : new SavedRun(summary, ReadFom(connection, id), ReadMessages(connection, id), ReadNotices(connection, id), ReadIgnored(connection, id));
    });

    /// <summary>Deletes a run, and the FOM copies no other run uses.</summary>
    /// <exception cref="RunStoreException">The run can't be deleted.</exception>
    public void Delete(long id) => Guarded(Folder, () => {
        using SqliteConnection connection = Connect();
        using SqliteTransaction transaction = connection.BeginTransaction();
        Execute(connection, "DELETE FROM run WHERE id = $id", ("$id", id));
        Execute(connection, "DELETE FROM fom_file WHERE hash NOT IN (SELECT hash FROM run_fom)");
        transaction.Commit();
        return true;
    });

    /// <summary>WAL lets a run be read while another is written, but it needs memory that computers on a network can't share.</summary>
    internal static string JournalModeFor(string folder) {
        string root = Path.GetPathRoot(Path.GetFullPath(folder))!;
        return root.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(root).DriveType == DriveType.Network ? "DELETE" : "WAL";
    }

    internal static string Text(DateTimeOffset time) => time.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    internal static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters) {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach ((string name, object? value) in parameters) {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    internal static void Execute(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters) {
        using SqliteCommand command = Command(connection, sql, parameters);
        command.ExecuteNonQuery();
    }

    private static T Guarded<T>(string folder, Func<T> action) {
        try {
            return action();
        } catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            throw new RunStoreException($"The saved runs in {folder} can't be used: {ex.Message} Check that you can write to this folder and that the disk isn't full.", ex);
        }
    }

    private static List<RunSummary> ReadSummaries(SqliteConnection connection, string clause, params (string Name, object? Value)[] parameters) {
        using SqliteCommand command = Command(connection, $"""
            SELECT id, connection_id, connection_name, federation, hla_version, rid_file, started_utc, ended_utc,
                   checked, malformed, missing, not_checked, ignored, minor, values_not_in_fom
            FROM run {clause}
            """, parameters);
        using SqliteDataReader reader = command.ExecuteReader();
        var runs = new List<RunSummary>();
        while (reader.Read()) {
            runs.Add(new RunSummary(
                reader.GetInt64(0),
                new RunDescription(reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5)),
                Time(reader.GetString(6)),
                reader.IsDBNull(7) ? null : Time(reader.GetString(7)),
                new RunTotals(reader.GetInt64(8), reader.GetInt64(9), reader.GetInt64(10), reader.GetInt64(11), reader.GetInt64(12), reader.GetInt64(13), reader.GetInt64(14))));
        }

        return runs;
    }

    private static LoadedFom ReadFom(SqliteConnection connection, long id) {
        // The FOM library reads files, so the copies go to a folder of their own for as long as that takes.
        DirectoryInfo folder = Directory.CreateTempSubdirectory("HlaMessageValidator-");
        try {
            var files = new List<string>();
            using SqliteCommand command = Command(connection,
                "SELECT file_name, content FROM run_fom JOIN fom_file USING (hash) WHERE run_id = $id ORDER BY ord", ("$id", id));
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read()) {
                // A folder each, because two modules from different folders can share a name.
                string path = Path.Combine(folder.CreateSubdirectory(files.Count.ToString(CultureInfo.InvariantCulture)).FullName, Path.GetFileName(reader.GetString(0)));
                File.WriteAllBytes(path, reader.GetFieldValue<byte[]>(1));
                files.Add(path);
            }

            return LoadedFom.Load(files);
        } finally {
            folder.Delete(recursive: true);
        }
    }

    private static List<SavedMessage> ReadMessages(SqliteConnection connection, long id) {
        ILookup<long, MessageMember> members = ReadRows(connection, """
            SELECT message_id, name, value FROM message_member
            WHERE message_id IN (SELECT id FROM message WHERE run_id = $id) ORDER BY message_id, ord
            """, id, reader => new MessageMember(reader.GetString(1), reader.GetFieldValue<byte[]>(2)));
        ILookup<long, MessageFinding> findings = ReadRows(connection, """
            SELECT message_id, category, code, member, field_path, first_byte, byte_count, text, expected, actual FROM message_finding
            WHERE message_id IN (SELECT id FROM message WHERE run_id = $id) ORDER BY message_id, ord
            """, id, reader => new MessageFinding(
                CategoryOf(reader.GetString(1), reader.GetString(2)), reader.GetString(2), reader.GetString(3), reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5), reader.IsDBNull(6) ? null : reader.GetInt32(6), reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetString(9)));

        using SqliteCommand command = Command(connection,
            "SELECT id, sequence, received_utc, kind, class_name, object_name, sender, logical_time, counted_as FROM message WHERE run_id = $id ORDER BY sequence", ("$id", id));
        using SqliteDataReader messageReader = command.ExecuteReader();
        var messages = new List<SavedMessage>();
        while (messageReader.Read()) {
            long messageId = messageReader.GetInt64(0);
            var message = new CheckedMessage(
                new FederationMessage(
                    messageReader.GetInt64(1), Time(messageReader.GetString(2)), Enum.Parse<MessageKind>(messageReader.GetString(3)),
                    messageReader.GetString(4), messageReader.GetString(5), messageReader.GetString(6), messageReader.GetString(7), [.. members[messageId]]),
                [.. findings[messageId]]);

            // Empty in runs from before there were ignored issues.
            messages.Add(new SavedMessage(message, messageReader.IsDBNull(8) ? FirstStatusOf(message) : Enum.Parse<MessageStatus>(messageReader.GetString(8))));
        }

        return messages;
    }

    /// <summary>The category of a saved finding. These two codes were saved as malformed before they had categories of their own.</summary>
    private static FindingCategory CategoryOf(string category, string code) => code switch {
        FindingCodes.NonZeroPadding => FindingCategory.Minor,
        FindingCodes.ValueNotInFom => FindingCategory.ValueNotInFom,
        _ => Enum.Parse<FindingCategory>(category),
    };

    /// <summary>What a message counted as in the first version, where padding and values not in the FOM made it malformed.</summary>
    private static MessageStatus FirstStatusOf(CheckedMessage message) =>
        message.Findings.Any(finding => finding.Category is FindingCategory.Minor or FindingCategory.ValueNotInFom) ? MessageStatus.Malformed : message.Status;

    private static ILookup<long, T> ReadRows<T>(SqliteConnection connection, string sql, long id, Func<SqliteDataReader, T> read) {
        using SqliteCommand command = Command(connection, sql, ("$id", id));
        using SqliteDataReader reader = command.ExecuteReader();
        var rows = new List<(long MessageId, T Row)>();
        while (reader.Read()) {
            rows.Add((reader.GetInt64(0), read(reader)));
        }

        return rows.ToLookup(row => row.MessageId, row => row.Row);
    }

    private static List<RunNotice> ReadNotices(SqliteConnection connection, long id) {
        using SqliteCommand command = Command(connection, "SELECT at_utc, text FROM notice WHERE run_id = $id ORDER BY rowid", ("$id", id));
        using SqliteDataReader reader = command.ExecuteReader();
        var notices = new List<RunNotice>();
        while (reader.Read()) {
            notices.Add(new RunNotice(Time(reader.GetString(0)), reader.GetString(1)));
        }

        return notices;
    }

    private static List<IgnoredCount> ReadIgnored(SqliteConnection connection, long id) {
        using SqliteCommand command = Command(connection,
            "SELECT class_name, field_path, code, value, note, added_utc, messages FROM run_ignored_issue WHERE run_id = $id ORDER BY ord", ("$id", id));
        using SqliteDataReader reader = command.ExecuteReader();
        var ignored = new List<IgnoredCount>();
        while (reader.Read()) {
            ignored.Add(new IgnoredCount(
                new IgnoredIssue {
                    ClassName = reader.GetString(0),
                    FieldPath = reader.GetString(1),
                    Code = reader.GetString(2),
                    Value = reader.IsDBNull(3) ? null : reader.GetString(3),
                    Note = reader.GetString(4),
                    AddedAt = Time(reader.GetString(5)),
                },
                reader.GetInt64(6)));
        }

        return ignored;
    }

    private static long VersionOf(SqliteConnection connection) {
        using SqliteCommand command = Command(connection, "PRAGMA user_version");
        return (long)command.ExecuteScalar()!;
    }

    private static DateTimeOffset Time(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private SqliteConnection Connect() {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }
}
