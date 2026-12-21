using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Core.Abstractions;
using Noru.Database;

namespace Noru.IntegrationTests;

internal sealed class TestPaths : IAppPaths
{
    public TestPaths(string root)
    {
        DataRoot = root;
        DatabasePath = Path.Combine(root, "noru.db");
        LogsDirectory = Path.Combine(root, "logs");
        ImageCacheDirectory = Path.Combine(root, "cache");
        BackupsDirectory = Path.Combine(root, "backups");
    }

    public bool IsPortable => false;
    public string DataRoot { get; }
    public string DatabasePath { get; }
    public string LogsDirectory { get; }
    public string ImageCacheDirectory { get; }
    public string BackupsDirectory { get; }
}

internal sealed class TestDbFactory(string databasePath) : IDbContextFactory<NoruDbContext>
{
    public NoruDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<NoruDbContext>()
            .UseSqlite(DatabaseInitializer.BuildConnectionString(databasePath))
            .Options);
}

/// <summary>Real SQLite file in a temp folder, migrated with the production initializer.</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private TestDatabase(string root)
    {
        Root = root;
        Paths = new TestPaths(root);
        Factory = new TestDbFactory(Paths.DatabasePath);
    }

    public string Root { get; }
    internal TestPaths Paths { get; }
    public IDbContextFactory<NoruDbContext> Factory { get; }
    public IClock Clock { get; } = new SystemClock();

    public static async Task<(TestDatabase Db, DatabaseInitResult Result)> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "noru-it", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var db = new TestDatabase(root);
        var result = await db.CreateInitializer().InitializeAsync();
        return (db, result);
    }

    public DatabaseInitializer CreateInitializer() =>
        new(Factory, Paths, Clock, NullLogger<DatabaseInitializer>.Instance);

    public ValueTask DisposeAsync()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return ValueTask.CompletedTask;
    }
}
