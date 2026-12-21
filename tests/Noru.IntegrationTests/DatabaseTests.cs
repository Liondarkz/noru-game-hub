using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Noru.Core.Domain;
using Noru.Database.Backup;
using Noru.Database.Seed;
using Shouldly;

namespace Noru.IntegrationTests;

public class DatabaseTests
{
    [Fact]
    public async Task Fresh_database_is_created_migrated_and_seeded()
    {
        var (db, result) = await TestDatabase.CreateAsync();
        await using var _ = db;

        result.Created.ShouldBeTrue();
        result.AppliedMigrations.ShouldContain(m => m.EndsWith("_InitialCreate", StringComparison.Ordinal));
        result.PreMigrationBackupPath.ShouldBeNull(); // nothing to back up on first run

        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await ctx.Platforms.CountAsync()).ShouldBe(11);
        (await ctx.Consoles.CountAsync()).ShouldBe(26);
        var profile = await ctx.StreamingProfiles.SingleAsync();
        profile.Name.ShouldBe(SeedData.DefaultStreamingProfileName);
        (profile.Width, profile.Height, profile.Fps, profile.BitrateKbps).ShouldBe((1920, 1080, 60, 30_000));
        profile.CodecPreference.ShouldBe(CodecPreference.Hevc);
        profile.FallbackCodec.ShouldBe(CodecPreference.H264);
    }

    [Fact]
    public async Task Second_initialization_is_idempotent_and_keeps_data()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            ctx.Games.Add(new Game { Title = "Jogo de teste", SortTitle = "jogo de teste", AddedAt = DateTimeOffset.UtcNow });
            await ctx.SaveChangesAsync();
        }

        var again = await db.CreateInitializer().InitializeAsync();

        again.Created.ShouldBeFalse();
        again.AppliedMigrations.ShouldBeEmpty();
        await using var check = await db.Factory.CreateDbContextAsync();
        (await check.Games.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Journal_mode_is_wal()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        await using var conn = new SqliteConnection($"Data Source={db.Paths.DatabasePath}");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        ((string?)await cmd.ExecuteScalarAsync()).ShouldBe("wal");
    }

    [Fact]
    public async Task Installation_identity_is_unique_per_platform()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        await using var ctx = await db.Factory.CreateDbContextAsync();
        var game = new Game { Title = "Hades", SortTitle = "hades", AddedAt = DateTimeOffset.UtcNow };
        game.Installations.Add(new GameInstallation { PlatformId = 1, ExternalId = "1145360" });
        game.Installations.Add(new GameInstallation { PlatformId = 1, ExternalId = "1145360" });
        ctx.Games.Add(game);

        await Should.ThrowAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
    }

    [Fact]
    public async Task DateTimeOffset_values_are_sortable_in_sqlite()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var now = DateTimeOffset.UtcNow;
        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            ctx.Games.AddRange(
                new Game { Title = "A", SortTitle = "a", AddedAt = now, LastPlayedAt = now.AddDays(-2) },
                new Game { Title = "B", SortTitle = "b", AddedAt = now, LastPlayedAt = now },
                new Game { Title = "C", SortTitle = "c", AddedAt = now, LastPlayedAt = null });
            await ctx.SaveChangesAsync();
        }

        await using var read = await db.Factory.CreateDbContextAsync();
        var order = await read.Games.Where(g => g.LastPlayedAt != null).OrderByDescending(g => g.LastPlayedAt).Select(g => g.Title).ToListAsync();
        order.ShouldBe(["B", "A"]);
        var b = await read.Games.SingleAsync(g => g.Title == "B");
        b.LastPlayedAt!.Value.UtcTicks.ShouldBe(now.UtcTicks);
    }

    [Fact]
    public async Task Snapshot_creates_consistent_copy()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;

        var copy = SqliteSnapshot.Create(db.Paths.DatabasePath, db.Paths.BackupsDirectory, "test", DateTimeOffset.Now);

        File.Exists(copy).ShouldBeTrue();
        await using var conn = new SqliteConnection($"Data Source={copy};Pooling=False");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Platforms;";
        ((long)(await cmd.ExecuteScalarAsync())!).ShouldBe(11);
    }
}

public class MigrationUpgradeTests
{
    [Fact]
    public async Task Upgrading_a_phase1_database_takes_a_snapshot_and_keeps_data()
    {
        var root = Path.Combine(Path.GetTempPath(), "noru-it", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var paths = new TestPaths(root);
        var factory = new TestDbFactory(paths.DatabasePath);
        try
        {
            // Simulate a Phase 1 install: only the first migration applied, with user data.
            await using (var ctx = factory.CreateDbContext())
            {
                var migrator = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(ctx);
                var initial = (await ctx.Database.GetPendingMigrationsAsync()).First();
                await migrator.MigrateAsync(initial);
                await ctx.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Games (Id, Title, SortTitle, IsFavorite, IsHidden, InstallState, PlaytimeSeconds, PlayCount, AddedAt, UpdatedAt, MetadataLocked) " +
                    "VALUES ('6F9619FF-8B86-D011-B42D-00C04FC964FF', 'Antigo', 'antigo', 1, 0, 1, 3600, 2, 0, 0, 0)");
            }

            var result = await new Noru.Database.DatabaseInitializer(factory, paths, new Noru.Core.Abstractions.SystemClock(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<Noru.Database.DatabaseInitializer>.Instance).InitializeAsync();

            result.Created.ShouldBeFalse();
            result.AppliedMigrations.ShouldContain(m => m.EndsWith("_LibraryScanner", StringComparison.Ordinal));
            result.PreMigrationBackupPath.ShouldNotBeNull();
            File.Exists(result.PreMigrationBackupPath).ShouldBeTrue();

            await using var check = factory.CreateDbContext();
            var game = await check.Games.SingleAsync();
            (game.Title, game.PlaytimeSeconds, game.IsFavorite, game.NeedsConfirmation).ShouldBe(("Antigo", 3600L, true, false));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }
}
