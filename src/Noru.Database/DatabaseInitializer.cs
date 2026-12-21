using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Database.Backup;

namespace Noru.Database;

public sealed record DatabaseInitResult(bool Created, IReadOnlyList<string> AppliedMigrations, string? PreMigrationBackupPath);

/// <summary>Applies pending migrations; if the database already exists, snapshots it first (ADR-004).</summary>
public sealed class DatabaseInitializer(
    IDbContextFactory<NoruDbContext> factory,
    IAppPaths paths,
    IClock clock,
    ILogger<DatabaseInitializer> logger)
{
    public async Task<DatabaseInitResult> InitializeAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.DatabasePath)!);
        var existed = File.Exists(paths.DatabasePath) && new FileInfo(paths.DatabasePath).Length > 0;

        await using var db = await factory.CreateDbContextAsync(ct);
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();

        string? backup = null;
        if (pending.Count > 0 && existed)
        {
            backup = SqliteSnapshot.Create(paths.DatabasePath, paths.BackupsDirectory, "premigration", clock.UtcNow);
            logger.LogInformation("Backup before migration created at {BackupPath}", backup);
        }

        if (pending.Count > 0)
        {
            logger.LogInformation("Applying {Count} migration(s): {Migrations}", pending.Count, pending);
            await db.Database.MigrateAsync(ct);
        }

        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
        logger.LogInformation("Database ready at {DatabasePath} (created: {Created})", paths.DatabasePath, !existed);
        return new DatabaseInitResult(!existed, pending, backup);
    }

    public static string BuildConnectionString(string databasePath) =>
        new SqliteConnectionStringBuilder { DataSource = databasePath, ForeignKeys = true }.ToString();
}
