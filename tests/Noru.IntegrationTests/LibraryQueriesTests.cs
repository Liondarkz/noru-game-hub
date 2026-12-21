using Noru.Core.Domain;
using Noru.Database.Queries;
using Shouldly;

namespace Noru.IntegrationTests;

public class LibraryQueriesTests
{
    [Fact]
    public async Task Empty_library_returns_no_rows()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        await using var ctx = await db.Factory.CreateDbContextAsync();

        (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.All)).ShouldBeEmpty();
        (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.Favorites)).ShouldBeEmpty();
        (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.Recent)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Filters_sorting_platforms_and_hidden_games()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var now = DateTimeOffset.UtcNow;
        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            var hades = new Game { Title = "Hades", SortTitle = "hades", AddedAt = now, IsFavorite = true, LastPlayedAt = now.AddDays(-1) };
            hades.Installations.Add(new GameInstallation { PlatformId = 1, ExternalId = "1145360" });
            hades.Installations.Add(new GameInstallation { PlatformId = 2, ExternalId = "Min" });
            var celeste = new Game { Title = "Celeste", SortTitle = "celeste", AddedAt = now, LastPlayedAt = now };
            celeste.Installations.Add(new GameInstallation { PlatformId = 1, ExternalId = "504230" });
            var hidden = new Game { Title = "Oculto", SortTitle = "oculto", AddedAt = now, IsHidden = true, IsFavorite = true };
            ctx.Games.AddRange(hades, celeste, hidden);
            await ctx.SaveChangesAsync();
        }

        await using var read = await db.Factory.CreateDbContextAsync();
        var all = await LibraryQueries.GetGamesAsync(read, LibraryFilter.All);
        all.Select(g => g.Title).ShouldBe(["Celeste", "Hades"]);
        all.Single(g => g.Title == "Hades").Platforms.ShouldBe(["Epic Games Store", "Steam"]);

        (await LibraryQueries.GetGamesAsync(read, LibraryFilter.Favorites)).Select(g => g.Title).ShouldBe(["Hades"]);
        (await LibraryQueries.GetGamesAsync(read, LibraryFilter.Recent)).Select(g => g.Title).ShouldBe(["Celeste", "Hades"]);
    }
}
