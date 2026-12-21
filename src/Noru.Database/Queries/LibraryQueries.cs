using Microsoft.EntityFrameworkCore;
using Noru.Core.Domain;

namespace Noru.Database.Queries;

public enum LibraryFilter { All, Favorites, Recent, Installed, Missing, Hidden, NeedsConfirmation }

public sealed record LibraryGameRow(
    Guid Id,
    string Title,
    bool IsFavorite,
    DateTimeOffset? LastPlayedAt,
    IReadOnlyList<string> Platforms,
    InstallState InstallState = InstallState.Installed,
    bool IsHidden = false,
    bool NeedsConfirmation = false,
    string? CoverPath = null);

/// <summary>Everything Big Picture shows for one installed, visible game.</summary>
public sealed record TvGameRow(Guid Id, string Title, string Platforms, string? CoverPath, string? BackgroundPath, bool IsFavorite,
    DateTimeOffset? LastPlayedAt, DateTimeOffset AddedAt, long PlaytimeSeconds, string? Description, string? Developer, string? Genres);

public sealed record InstallationRow(
    Guid Id, string PlatformKey, string PlatformName, string ExternalId, string? InstallPath, string? ExecutablePath,
    string? Arguments, string? LaunchUri, InstallationStatus Status, double Confidence, bool UserEdited,
    DateTimeOffset FirstSeenAt, DateTimeOffset LastSeenAt, string? SourcePath)
{
    public string? WorkingDirectory { get; init; }
    public bool RunAsAdmin { get; init; }
    public string? GameExecutablePath { get; init; }
}

public sealed record SessionRow(long Id, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, long DurationSeconds, PlayMode Mode, SessionEndReason EndReason);

public sealed record GameDetail(Guid Id, string Title, bool IsFavorite, bool IsHidden, bool NeedsConfirmation, InstallState InstallState,
    DateTimeOffset AddedAt, IReadOnlyList<InstallationRow> Installations)
{
    public string? Description { get; init; }
    public string? Developer { get; init; }
    public string? Publisher { get; init; }
    public DateOnly? ReleaseDate { get; init; }
    public IReadOnlyList<string> Genres { get; init; } = [];
    public bool MetadataLocked { get; init; }
    public string? MetadataStatus { get; init; }
    public DateTimeOffset? MetadataFetchedAt { get; init; }
    public int? SteamAppId { get; init; }
    public int? SteamGridDbId { get; init; }
    public IReadOnlyDictionary<ImageKind, string> Images { get; init; } = new Dictionary<ImageKind, string>();
    public long PlaytimeSeconds { get; init; }
    public int PlayCount { get; init; }
    public DateTimeOffset? LastPlayedAt { get; init; }
}

public sealed record ScanRunRow(long Id, ScanTrigger Trigger, ScanStatus Status, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    int Found, int Added, int Updated, int Moved, int Missing, int Errors, string? Notes);

public sealed record ScanItemRow(ScanItemAction Action, string? Title, string? PlatformKey, string? Detail, Guid? GameId);

/// <summary>Library listing queries. Kept SQLite-translatable (no APPLY): platforms are joined in a second query.</summary>
public static class LibraryQueries
{
    public static async Task<IReadOnlyList<LibraryGameRow>> GetGamesAsync(NoruDbContext db, LibraryFilter filter, string? platformKey = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var query = db.Games.AsNoTracking();
        query = filter switch
        {
            LibraryFilter.Hidden => query.Where(g => g.IsHidden),
            LibraryFilter.NeedsConfirmation => query.Where(g => g.NeedsConfirmation && !g.IsHidden),
            _ => query.Where(g => !g.IsHidden && !g.NeedsConfirmation),
        };
        if (platformKey is not null)
        {
            var gameIds = db.GameInstallations.Where(i => i.Platform!.Key == platformKey).Select(i => i.GameId);
            query = query.Where(g => gameIds.Contains(g.Id));
        }
        query = filter switch
        {
            LibraryFilter.Favorites => query.Where(g => g.IsFavorite).OrderBy(g => g.SortTitle),
            LibraryFilter.Recent => query.Where(g => g.LastPlayedAt != null).OrderByDescending(g => g.LastPlayedAt),
            LibraryFilter.Installed => query.Where(g => g.InstallState == InstallState.Installed).OrderBy(g => g.SortTitle),
            LibraryFilter.Missing => query.Where(g => g.InstallState == InstallState.Missing).OrderBy(g => g.SortTitle),
            _ => query.OrderBy(g => g.SortTitle),
        };

        var games = await query.Select(g => new { g.Id, g.Title, g.IsFavorite, g.LastPlayedAt, g.InstallState, g.IsHidden, g.NeedsConfirmation }).ToListAsync(ct);
        if (games.Count == 0) return [];

        var ids = games.Select(g => g.Id).ToList();
        var platformPairs = await db.GameInstallations.AsNoTracking()
            .Where(i => ids.Contains(i.GameId))
            .Select(i => new { i.GameId, i.Platform!.Name })
            .ToListAsync(ct);
        var platformsByGame = platformPairs
            .GroupBy(p => p.GameId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(p => p.Name).Distinct().Order(StringComparer.CurrentCulture).ToList());

        var covers = await GetSelectedCoversAsync(db, ids, ct);
        return games.Select(g => new LibraryGameRow(g.Id, g.Title, g.IsFavorite, g.LastPlayedAt,
            platformsByGame.TryGetValue(g.Id, out var p) ? p : [], g.InstallState, g.IsHidden, g.NeedsConfirmation,
            covers.GetValueOrDefault(g.Id))).ToList();
    }

    /// <summary>Most recent play sessions of a game (newest first).</summary>
    public static async Task<IReadOnlyList<SessionRow>> GetSessionsAsync(NoruDbContext db, Guid gameId, int take = 20, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        return await db.PlaySessions.AsNoTracking().Where(s => s.GameId == gameId)
            .OrderByDescending(s => s.StartedAt).Take(take) // stored as UTC ticks: sortable in SQL
            .Select(s => new SessionRow(s.Id, s.StartedAt, s.EndedAt, s.DurationSeconds, s.Mode, s.EndReason)).ToListAsync(ct);
    }

    /// <summary>Installed, visible, confirmed games with art and details for Big Picture. Plain separate queries:
    /// SQLite cannot translate nested collections/subqueries in one projection (APPLY).</summary>
    public static async Task<IReadOnlyList<TvGameRow>> GetTvGamesAsync(NoruDbContext db, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var games = await db.Games.AsNoTracking()
            .Where(g => !g.IsHidden && !g.NeedsConfirmation && g.InstallState == InstallState.Installed)
            .Select(g => new { g.Id, g.Title, g.IsFavorite, g.LastPlayedAt, g.AddedAt, g.PlaytimeSeconds, g.Description, g.Developer })
            .ToListAsync(ct);
        var platforms = (await db.GameInstallations.AsNoTracking().Select(i => new { i.GameId, i.Platform!.Name }).ToListAsync(ct))
            .ToLookup(x => x.GameId, x => x.Name);
        var genres = (await db.Set<GameGenre>().AsNoTracking().Select(x => new { x.GameId, x.Genre!.Name }).ToListAsync(ct))
            .ToLookup(x => x.GameId, x => x.Name);
        var images = (await db.GameImages.AsNoTracking().Where(i => i.IsSelected)
            .Select(i => new { i.GameId, i.Kind, i.LocalPath }).ToListAsync(ct)).Where(i => File.Exists(i.LocalPath)).ToLookup(x => x.GameId);
        return games.Select(g =>
        {
            var art = images[g.Id].ToList();
            var cover = art.FirstOrDefault(i => i.Kind == ImageKind.Cover)?.LocalPath;
            var background = art.Where(i => i.Kind is ImageKind.Background or ImageKind.Banner).OrderByDescending(i => i.Kind).FirstOrDefault()?.LocalPath;
            var gs = genres[g.Id].Take(3).ToList();
            return new TvGameRow(g.Id, g.Title, string.Join(" · ", platforms[g.Id].Distinct()), cover, background, g.IsFavorite,
                g.LastPlayedAt, g.AddedAt, g.PlaytimeSeconds, g.Description, g.Developer, gs.Count == 0 ? null : string.Join(", ", gs));
        }).ToList();
    }

    /// <summary>Selected cover file per game (only files that still exist).</summary>
    public static async Task<Dictionary<Guid, string>> GetSelectedCoversAsync(NoruDbContext db, IReadOnlyCollection<Guid> gameIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var rows = await db.GameImages.AsNoTracking()
            .Where(i => i.IsSelected && i.Kind == ImageKind.Cover && gameIds.Contains(i.GameId))
            .Select(i => new { i.GameId, i.LocalPath }).ToListAsync(ct);
        return rows.Where(r => File.Exists(r.LocalPath)).GroupBy(r => r.GameId).ToDictionary(g => g.Key, g => g.First().LocalPath);
    }

    public static async Task<int> CountNeedsConfirmationAsync(NoruDbContext db, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        return await db.Games.CountAsync(g => g.NeedsConfirmation && !g.IsHidden, ct);
    }

    public static async Task<GameDetail?> GetGameAsync(NoruDbContext db, Guid id, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var g = await db.Games.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null) return null;
        var installs = await db.GameInstallations.AsNoTracking().Where(i => i.GameId == id)
            .Select(i => new InstallationRow(i.Id, i.Platform!.Key, i.Platform.Name, i.ExternalId, i.InstallPath, i.ExecutablePath,
                i.Arguments, i.LaunchUri, i.Status, i.Confidence, i.UserEdited, i.FirstSeenAt, i.LastSeenAt, i.SourcePath)
                { WorkingDirectory = i.WorkingDirectory, RunAsAdmin = i.RunAsAdmin, GameExecutablePath = i.GameExecutablePath })
            .ToListAsync(ct);
        var genres = await db.GameGenres.AsNoTracking().Where(x => x.GameId == id).Select(x => x.Genre!.Name).ToListAsync(ct);
        var images = (await db.GameImages.AsNoTracking().Where(i => i.GameId == id && i.IsSelected)
                .Select(i => new { i.Kind, i.LocalPath }).ToListAsync(ct))
            .Where(i => File.Exists(i.LocalPath)).GroupBy(i => i.Kind).ToDictionary(x => x.Key, x => x.First().LocalPath);
        return new GameDetail(g.Id, g.Title, g.IsFavorite, g.IsHidden, g.NeedsConfirmation, g.InstallState, g.AddedAt,
            installs.OrderBy(i => i.PlatformName, StringComparer.CurrentCulture).ToList())
        {
            Description = g.Description, Developer = g.Developer, Publisher = g.Publisher, ReleaseDate = g.ReleaseDate,
            Genres = genres.Order(StringComparer.CurrentCulture).ToList(), MetadataLocked = g.MetadataLocked,
            MetadataStatus = g.MetadataStatus, MetadataFetchedAt = g.MetadataFetchedAt, SteamAppId = g.SteamAppId,
            SteamGridDbId = g.SteamGridDbId, Images = images,
            PlaytimeSeconds = g.PlaytimeSeconds, PlayCount = g.PlayCount, LastPlayedAt = g.LastPlayedAt,
        };
    }

    public static async Task<IReadOnlyList<ScanRunRow>> GetScanRunsAsync(NoruDbContext db, int take = 30, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        // Ordered by Id: DateTimeOffset is stored as ticks but ordering by the key is cheaper and equivalent.
        return await db.ScanRuns.AsNoTracking().OrderByDescending(r => r.Id).Take(take)
            .Select(r => new ScanRunRow(r.Id, r.Trigger, r.Status, r.StartedAt, r.FinishedAt, r.Found, r.Added, r.Updated, r.Moved, r.Missing, r.Errors, r.Notes))
            .ToListAsync(ct);
    }

    public static async Task<IReadOnlyList<ScanItemRow>> GetScanItemsAsync(NoruDbContext db, long scanRunId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var items = await db.ScanRunItems.AsNoTracking().Where(i => i.ScanRunId == scanRunId).OrderBy(i => i.Id)
            .Select(i => new ScanItemRow(i.Action, i.Title, i.PlatformKey, i.Detail, i.GameId)).ToListAsync(ct);
        return items.OrderBy(i => i.Action).ThenBy(i => i.Title, StringComparer.CurrentCulture).ToList();
    }

    public static async Task<DateTimeOffset?> GetLastCompletedScanAsync(NoruDbContext db, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var last = await db.ScanRuns.AsNoTracking()
            .Where(r => r.Status == ScanStatus.Completed || r.Status == ScanStatus.CompletedWithErrors)
            .OrderByDescending(r => r.Id).Select(r => (DateTimeOffset?)r.StartedAt).FirstOrDefaultAsync(ct);
        return last;
    }
}
