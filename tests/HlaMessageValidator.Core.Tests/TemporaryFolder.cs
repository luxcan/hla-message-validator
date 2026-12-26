namespace HlaMessageValidator.Core.Tests;

/// <summary>A folder that is deleted with the test that made it.</summary>
internal sealed class TemporaryFolder : IDisposable {
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("HlaMessageValidator-test-");

    public string Path => _folder.FullName;

    public string PathOf(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose() {
        // The database driver keeps files open in its pool.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _folder.Delete(recursive: true);
    }
}
