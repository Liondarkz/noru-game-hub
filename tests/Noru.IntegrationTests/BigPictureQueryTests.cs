using Microsoft.EntityFrameworkCore;
using Noru.Core.Domain;
using Noru.Database.Queries;
using Shouldly;
using Xunit;

namespace Noru.IntegrationTests;

/// <summary>Big Picture's library query against real SQLite (an APPLY-style projection fails only at runtime).</summary>
public sealed class BigPictureQueryTests : IAsyncDisposable
{
    private TestDatabase _db = null!;

    [Fact]
    public async Task Tv_games_lists_installed_visible_games_with_platforms_genres_and_existing_art()
    {
        (_db, _) = await TestDatabase.CreateAsync();
        var cover = Path.Combine(_db.Root, "cover.png");
        await File.WriteAllBytesAsync(cover, [1, 2, 3]);
        var now = DateTimeOffset.UtcNow;
        Guid hades;
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            var steam = await ctx.Platforms.FirstAsync(p => p.Key == "steam");
            var epic = await ctx.Platforms.FirstAsync(p => p.Key == "epic");
            var genre = new Genre { Name = "Roguelike" };
            var g = new Game { Title = "Hades", AddedAt = now, UpdatedAt = now, IsFavorite = true, InstallState = InstallState.Installed, Developer = "Supergiant", PlaytimeSeconds = 7200 };
            g.Installations.Add(new GameInstallation { ExternalId = "1145360", PlatformId = steam.Id });
            g.Installations.Add(new GameInstallation { ExternalId = "hades-epic", PlatformId = epic.Id });
            g.Images.Add(new GameImage { Kind = ImageKind.Cover, LocalPath = cover, IsSelected = true });
            g.Images.Add(new GameImage { Kind = ImageKind.Background, LocalPath = Path.Combine(_db.Root, "missing.jpg"), IsSelected = true });
            g.Genres.Add(new GameGenre { Genre = genre });
            ctx.Games.Add(g);
            ctx.Games.Add(new Game { Title = "Oculto", AddedAt = now, UpdatedAt = now, IsHidden = true, InstallState = InstallState.Installed });
            ctx.Games.Add(new Game { Title = "Sumiu", AddedAt = now, UpdatedAt = now, InstallState = InstallState.Missing });
            ctx.Games.Add(new Game { Title = "Duvidoso", AddedAt = now, UpdatedAt = now, NeedsConfirmation = true, InstallState = InstallState.Installed });
            await ctx.SaveChangesAsync();
            hades = g.Id;
        }

        await using var db = await _db.Factory.CreateDbContextAsync();
        var rows = await LibraryQueries.GetTvGamesAsync(db);
        var row = rows.ShouldHaveSingleItem();
        row.Id.ShouldBe(hades);
        row.Platforms.ShouldContain("·");
        row.Genres.ShouldBe("Roguelike");
        row.CoverPath.ShouldBe(cover);
        row.BackgroundPath.ShouldBeNull(); // file does not exist
        row.IsFavorite.ShouldBeTrue();
        row.PlaytimeSeconds.ShouldBe(7200);
    }

    public async ValueTask DisposeAsync()
    {
        if (_db is not null) await _db.DisposeAsync();
    }
}
