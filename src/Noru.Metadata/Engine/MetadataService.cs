using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Database;
using Noru.Metadata.Cache;
using Noru.Metadata.Sources;
using Noru.Settings;

namespace Noru.Metadata.Engine;

public sealed record RefreshOptions(bool ReplaceAutomaticImages = false);

public sealed record RefreshResult(bool Success, string Status, int ImagesAdded, int Downloads);

/// <summary>
/// Fills descriptions and art for a game from: Steam's local library cache (offline), SteamGridDB (user key),
/// Steam's public CDN and Store. User edits (MetadataLocked) and user-chosen images are never overwritten.
/// </summary>
public sealed class MetadataService(
    IDbContextFactory<NoruDbContext> factory,
    SteamLocalArt localArt,
    SteamStoreClient store,
    SteamGridDbClient gridDb,
    ImageCache cache,
    ISettingsService settings,
    ISecretStore secrets,
    IClock clock,
    ILogger<MetadataService> logger)
{
    public static readonly ImageKind[] AutomaticKinds = [ImageKind.Cover, ImageKind.Background, ImageKind.Logo, ImageKind.Banner];

    public async Task<bool> HasSteamGridDbKeyAsync(CancellationToken ct = default) =>
        await secrets.HasAsync(SettingKeys.SteamGridDbApiKeySecret, ct);

    public async Task<RefreshResult> RefreshAsync(Guid gameId, RefreshOptions options, CancellationToken ct)
    {
        var cfg = await settings.GetAsync<MetadataSettings>(SettingKeys.Metadata, ct);
        var apiKey = await secrets.GetAsync(SettingKeys.SteamGridDbApiKeySecret, ct);

        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.Include(g => g.Installations).ThenInclude(i => i.Platform)
            .Include(g => g.Images).Include(g => g.Genres).AsSplitQuery().FirstOrDefaultAsync(g => g.Id == gameId, ct);
        if (game is null) return new RefreshResult(false, "Jogo não encontrado.", 0, 0);

        var run = new Run();
        run.Rom = await db.Roms.AsNoTracking().Where(r => r.GameId == gameId)
            .Select(r => new RomInfo(r.FilePath, r.Console!.Key)).FirstOrDefaultAsync(ct);
        await ResolveIdentityAsync(game, cfg, apiKey, run, ct);

        if (game.SteamAppId is { } appId)
        {
            try
            {
                run.Details = await store.GetAppDetailsAsync(appId, cfg.Language, ct);
                if (run.Details is null) run.Notes.Add("a Steam não forneceu detalhes deste app");
                else if (!game.MetadataLocked) await ApplyDetailsAsync(db, game, run.Details, ct);
            }
            catch (HttpRequestException ex)
            {
                run.NetworkErrors++;
                logger.LogWarning(ex, "Steam appdetails failed for {AppId}", appId);
            }
        }

        foreach (var kind in AutomaticKinds)
        {
            ct.ThrowIfCancellationRequested();
            await FillImageAsync(db, game, kind, cfg, apiKey, options, run, ct);
        }

        var anything = run.ImagesAdded > 0 || run.Details is not null || game.Images.Any(i => i.IsSelected);
        if (run.NetworkErrors > 0 && !anything)
        {
            game.MetadataStatus = "Falha ao buscar (sem conexão?). Nova tentativa automática no próximo início.";
            await db.SaveChangesAsync(ct);
            return new RefreshResult(false, game.MetadataStatus, 0, run.Downloads);
        }

        game.MetadataFetchedAt = clock.UtcNow;
        run.HasGridDbKey = !string.IsNullOrWhiteSpace(apiKey);
        game.MetadataStatus = Describe(game, run);
        game.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Metadata for {GameId}: {Status} ({Images} new images, {Downloads} downloads)", game.Id, game.MetadataStatus, run.ImagesAdded, run.Downloads);
        return new RefreshResult(true, game.MetadataStatus, run.ImagesAdded, run.Downloads);
    }

    private sealed class Run
    {
        public SteamAppDetails? Details { get; set; }
        public List<string> Notes { get; } = [];
        public HashSet<string> Sources { get; } = [];
        public List<ImageKind> Found { get; } = [];
        public int ImagesAdded { get; set; }
        public int Downloads { get; set; }
        public int NetworkErrors { get; set; }
        public bool GridDbUnauthorized { get; set; }
        public RomInfo? Rom { get; set; }
        public bool HasGridDbKey { get; set; }
    }

    private sealed record RomInfo(string FilePath, string ConsoleKey);

    private async Task ResolveIdentityAsync(Game game, MetadataSettings cfg, string? apiKey, Run run, CancellationToken ct)
    {
        if (game.SteamAppId is null)
        {
            var steamInstall = game.Installations.FirstOrDefault(i => i.Platform?.Key == "steam" && int.TryParse(i.ExternalId, out _));
            if (steamInstall is not null) game.SteamAppId = int.Parse(steamInstall.ExternalId, System.Globalization.CultureInfo.InvariantCulture);
        }

        var normalized = TitleNormalizer.Normalize(game.Title);
        // Console games (ROMs) are never matched to the Steam catalog by name: "Shadow of the Colossus" on PS2 is not the PC remaster.
        if (game.SteamAppId is null && run.Rom is null && cfg.MatchNonSteamGames && normalized.Length > 0)
        {
            try
            {
                // Exact title match only: anything fuzzier is left to the user ("Corrigir identificação").
                var match = (await store.SearchAsync(game.Title, ct)).FirstOrDefault(m => TitleNormalizer.Normalize(m.Name) == normalized);
                if (match is not null)
                {
                    game.SteamAppId = match.Id;
                    run.Notes.Add($"identificado no catálogo Steam pelo nome (app {match.Id})");
                }
            }
            catch (HttpRequestException ex)
            {
                run.NetworkErrors++;
                logger.LogWarning(ex, "Steam search failed for {GameId}", game.Id);
            }
        }

        if (!string.IsNullOrWhiteSpace(apiKey) && game.SteamAppId is null && game.SteamGridDbId is null && normalized.Length > 0)
        {
            try
            {
                var match = (await gridDb.SearchAsync(apiKey, game.Title, ct)).FirstOrDefault(m => TitleNormalizer.Normalize(m.Name) == normalized);
                if (match is not null) game.SteamGridDbId = match.Id;
            }
            catch (UnauthorizedSourceException) { run.GridDbUnauthorized = true; }
            catch (HttpRequestException ex)
            {
                run.NetworkErrors++;
                logger.LogWarning(ex, "SteamGridDB search failed for {GameId}", game.Id);
            }
        }
    }

    private static async Task ApplyDetailsAsync(NoruDbContext db, Game game, SteamAppDetails d, CancellationToken ct)
    {
        game.Description = d.ShortDescription ?? game.Description;
        if (d.Developers.Count > 0) game.Developer = string.Join(", ", d.Developers);
        if (d.Publishers.Count > 0) game.Publisher = string.Join(", ", d.Publishers);
        game.ReleaseDate = d.ReleaseDate ?? game.ReleaseDate;
        if (d.Name.Length > 0 && !string.Equals(d.Name, game.Title, StringComparison.Ordinal)) game.OriginalTitle = d.Name;

        if (d.Genres.Count == 0) return;
        var existing = await db.Genres.Where(g => d.Genres.Contains(g.Name)).ToListAsync(ct);
        db.GameGenres.RemoveRange(game.Genres);
        game.Genres.Clear();
        foreach (var name in d.Genres.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var genre = existing.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? db.Genres.Local.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (genre is null)
            {
                genre = new Genre { Name = name };
                db.Genres.Add(genre);
            }
            game.Genres.Add(new GameGenre { Game = game, GameId = game.Id, Genre = genre });
        }
    }

    private async Task FillImageAsync(NoruDbContext db, Game game, ImageKind kind, MetadataSettings cfg, string? apiKey,
        RefreshOptions options, Run run, CancellationToken ct)
    {
        var current = game.Images.FirstOrDefault(i => i.Kind == kind && i.IsSelected);
        if (current is not null && (current.Source == ImageSource.User || !options.ReplaceAutomaticImages)) return;

        // 1) Art the Steam client already has on disk (no network).
        if (game.SteamAppId is { } localId && localArt.Find(localId, kind, cfg.Language) is { } localFile)
        {
            try
            {
                var img = await cache.ImportFileAsync(game.Id, kind, localFile, ct);
                if (Select(db, game, kind, img, ImageSource.SteamCdn, localFile, run)) { run.Sources.Add("Steam (cache local)"); return; }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                logger.LogDebug(ex, "Local Steam art unusable: {File}", localFile);
            }
        }

        // 2) Remote candidates, in order of preference.
        foreach (var (url, source) in await RemoteCandidatesAsync(game, kind, apiKey, run, ct))
        {
            var known = game.Images.FirstOrDefault(i => i.Kind == kind && i.SourceUrl == url && File.Exists(i.LocalPath));
            if (known is not null)
            {
                // Already downloaded before: reuse, never download again.
                SelectExisting(game, known);
                run.Found.Add(kind);
                return;
            }
            try
            {
                run.Downloads++;
                var img = await cache.DownloadAsync(game.Id, kind, url, ct);
                if (img is not null && Select(db, game, kind, img, source, url, run))
                {
                    run.Sources.Add(source switch
                    {
                        ImageSource.SteamGridDb => "SteamGridDB",
                        ImageSource.Libretro => "libretro-thumbnails",
                        _ => "Steam",
                    });
                    return;
                }
            }
            catch (HttpRequestException ex)
            {
                run.NetworkErrors++;
                logger.LogDebug(ex, "Download failed: {Url}", url);
            }
            catch (InvalidDataException ex)
            {
                logger.LogDebug(ex, "Rejected image: {Url}", url);
            }
        }

        // 3) Lower-resolution local art as a last resort (better than no cover).
        if (game.SteamAppId is { } fbId && localArt.FindFallback(fbId, kind, cfg.Language) is { } fallback)
        {
            try
            {
                var img = await cache.ImportFileAsync(game.Id, kind, fallback, ct);
                if (Select(db, game, kind, img, ImageSource.SteamCdn, fallback, run)) run.Sources.Add("Steam (cache local)");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                logger.LogDebug(ex, "Local Steam art unusable: {File}", fallback);
            }
        }
    }

    private async Task<List<(string Url, ImageSource Source)>> RemoteCandidatesAsync(Game game, ImageKind kind, string? apiKey, Run run, CancellationToken ct)
    {
        var list = new List<(string, ImageSource)>();
        if (kind == ImageKind.Cover && run.Rom is { } rom && LibretroThumbnails.CoverUrl(rom.ConsoleKey, rom.FilePath) is { } boxart)
            list.Add((boxart, ImageSource.Libretro));
        if (game.SteamAppId is { } appId)
        {
            list.AddRange(SteamStoreClient.CdnCandidates(appId, kind).Select(u => (u, ImageSource.SteamCdn)));
            if (kind == ImageKind.Banner && run.Details?.HeaderImage is { } header) list.Add((header, ImageSource.SteamCdn));
            if (kind == ImageKind.Background && run.Details?.BackgroundImage is { } bg) list.Add((bg, ImageSource.SteamCdn));
        }

        if (!string.IsNullOrWhiteSpace(apiKey) && !run.GridDbUnauthorized && (game.SteamAppId is not null || game.SteamGridDbId is not null))
        {
            try
            {
                var assets = game.SteamGridDbId is { } sg
                    ? await gridDb.GetByGameAsync(apiKey, sg, kind, ct)
                    : await gridDb.GetBySteamAppAsync(apiKey, game.SteamAppId!.Value, kind, ct);
                // Official Steam art first for Steam games; SteamGridDB fills the gaps (and is first for non-Steam games).
                var sgdb = assets.Take(2).Select(a => (a.Url, ImageSource.SteamGridDb));
                // ROMs: the real box art from libretro (already first) wins over SteamGridDB's community art.
                if (game.Installations.Any(i => i.Platform?.Key == "steam") || run.Rom is not null) list.AddRange(sgdb);
                else list.InsertRange(0, sgdb);
            }
            catch (UnauthorizedSourceException) { run.GridDbUnauthorized = true; }
            catch (HttpRequestException ex)
            {
                run.NetworkErrors++;
                logger.LogDebug(ex, "SteamGridDB failed for {GameId}", game.Id);
            }
        }
        return list;
    }

    private bool Select(NoruDbContext db, Game game, ImageKind kind, CachedImage img, ImageSource source, string sourceUrl, Run run)
    {
        var same = game.Images.FirstOrDefault(i => i.Kind == kind && i.Sha256 == img.Sha256);
        if (same is not null)
        {
            same.SourceUrl ??= sourceUrl;
            SelectExisting(game, same);
            run.Found.Add(kind);
            return true;
        }
        var entity = new GameImage
        {
            GameId = game.Id, Kind = kind, Source = source, SourceUrl = sourceUrl, LocalPath = img.LocalPath,
            Sha256 = img.Sha256, Width = img.Width, Height = img.Height, FetchedAt = clock.UtcNow,
        };
        db.GameImages.Add(entity);
        game.Images.Add(entity);
        SelectExisting(game, entity);
        run.ImagesAdded++;
        run.Found.Add(kind);
        return true;
    }

    private static void SelectExisting(Game game, GameImage image)
    {
        foreach (var other in game.Images.Where(i => i.Kind == image.Kind)) other.IsSelected = ReferenceEquals(other, image);
    }

    private static string Describe(Game game, Run run)
    {
        var parts = new List<string>();
        if (run.Sources.Count > 0) parts.Add("Fontes: " + string.Join(", ", run.Sources.Order(StringComparer.Ordinal)));
        else if (game.Images.Any(i => i.IsSelected)) parts.Add("Arte já em cache");
        if (run.Details is not null) parts.Add(game.MetadataLocked ? "informações editadas por você mantidas" : "informações da Steam");
        parts.AddRange(run.Notes);
        if (run.GridDbUnauthorized) parts.Add("chave do SteamGridDB recusada");
        if (run.Rom is not null && !run.Found.Contains(ImageKind.Cover) && !game.Images.Any(i => i.Kind == ImageKind.Cover && i.IsSelected))
            parts.Add(LibretroThumbnails.Supports(run.Rom.ConsoleKey)
                ? "capa não encontrada pelo nome do arquivo (a libretro usa nomes No-Intro/Redump, ex.: \"Super Metroid (Japan, USA) (En,Ja)\")"
                : "não há banco de capas público para este console — escolha a capa do computador ou use o SteamGridDB");
        else if (run.Rom is null && game.SteamAppId is null && game.SteamGridDbId is null && !run.HasGridDbKey)
            parts.Add("jogo fora da Steam: para capas de jogos como os da Riot, Epic ou Battle.net, informe a sua chave do SteamGridDB em Configurações → Capas e metadados (ou escolha imagens do computador)");
        else if (run.Rom is null && game.SteamAppId is null && game.SteamGridDbId is null)
            parts.Add("jogo não identificado em nenhum catálogo — use \"Corrigir identificação\" ou escolha imagens do computador");
        return string.Join(" · ", parts);
    }

    // ---------------- User actions ----------------

    public async Task<CachedImage> SetUserImageAsync(Guid gameId, ImageKind kind, string filePath, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.Include(g => g.Images).FirstAsync(g => g.Id == gameId, ct);
        var img = await cache.ImportFileAsync(gameId, kind, filePath, ct);
        var existing = game.Images.FirstOrDefault(i => i.Kind == kind && i.Sha256 == img.Sha256);
        if (existing is not null)
        {
            existing.Source = ImageSource.User;
            SelectExisting(game, existing);
        }
        else
        {
            var entity = new GameImage
            {
                GameId = gameId, Kind = kind, Source = ImageSource.User, SourceUrl = null, LocalPath = img.LocalPath,
                Sha256 = img.Sha256, Width = img.Width, Height = img.Height, FetchedAt = clock.UtcNow,
            };
            db.GameImages.Add(entity);
            game.Images.Add(entity);
            SelectExisting(game, entity);
        }
        await db.SaveChangesAsync(ct);
        return img;
    }

    /// <summary>Downloads an image the user picked from a list (e.g. SteamGridDB alternatives) and marks it as the user's choice.</summary>
    public async Task<bool> ApplyRemoteImageAsync(Guid gameId, ImageKind kind, string url, ImageSource source, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.Include(g => g.Images).FirstAsync(g => g.Id == gameId, ct);
        var known = game.Images.FirstOrDefault(i => i.Kind == kind && i.SourceUrl == url && File.Exists(i.LocalPath));
        if (known is null)
        {
            var img = await cache.DownloadAsync(gameId, kind, url, ct);
            if (img is null) return false;
            known = game.Images.FirstOrDefault(i => i.Kind == kind && i.Sha256 == img.Sha256);
            if (known is null)
            {
                known = new GameImage
                {
                    GameId = gameId, Kind = kind, Source = source, SourceUrl = url, LocalPath = img.LocalPath,
                    Sha256 = img.Sha256, Width = img.Width, Height = img.Height, FetchedAt = clock.UtcNow,
                };
                db.GameImages.Add(known);
                game.Images.Add(known);
            }
        }
        known.Source = ImageSource.User; // chosen by the user: automatic refresh keeps it
        SelectExisting(game, known);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>User edit of the game's information: locks it against automatic overwrite.</summary>
    public async Task UpdateDetailsAsync(Guid gameId, string title, string? description, string? developer, string? publisher, DateOnly? releaseDate, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("O título não pode ficar vazio.", nameof(title));
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.FirstAsync(g => g.Id == gameId, ct);
        game.Title = title.Trim();
        game.SortTitle = TitleNormalizer.SortKey(game.Title);
        game.NormalizedTitle = TitleNormalizer.Normalize(game.Title);
        game.Description = Clean(description);
        game.Developer = Clean(developer);
        game.Publisher = Clean(publisher);
        game.ReleaseDate = releaseDate;
        game.MetadataLocked = true;
        game.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task UnlockDetailsAsync(Guid gameId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Games.Where(g => g.Id == gameId).ExecuteUpdateAsync(s => s.SetProperty(g => g.MetadataLocked, false), ct);
    }

    /// <summary>"Corrigir identificação": search Steam (public) and SteamGridDB (if the user has a key).</summary>
    public async Task<IReadOnlyList<CatalogMatch>> SearchCatalogAsync(string term, CancellationToken ct = default)
    {
        var results = new List<CatalogMatch>();
        results.AddRange(await store.SearchAsync(term, ct));
        var apiKey = await secrets.GetAsync(SettingKeys.SteamGridDbApiKeySecret, ct);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            try { results.AddRange((await gridDb.SearchAsync(apiKey, term, ct)).Take(10)); }
            catch (UnauthorizedSourceException) { }
        }
        return results;
    }

    /// <summary>Applies the identity chosen by the user and re-fetches, replacing automatic (not user-chosen) images.</summary>
    public async Task<RefreshResult> SetIdentityAsync(Guid gameId, CatalogMatch match, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(match);
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var game = await db.Games.FirstAsync(g => g.Id == gameId, ct);
            if (match.Source == "Steam")
            {
                game.SteamAppId = match.Id;
                game.SteamGridDbId = null;
            }
            else
            {
                game.SteamGridDbId = match.Id;
                game.SteamAppId = null;
            }
            await db.SaveChangesAsync(ct);
        }
        return await RefreshAsync(gameId, new RefreshOptions(ReplaceAutomaticImages: true), ct);
    }

    /// <summary>Alternative covers from SteamGridDB (needs the user's key).</summary>
    public async Task<IReadOnlyList<SgdbAsset>> GetAlternativesAsync(Guid gameId, ImageKind kind, CancellationToken ct = default)
    {
        var apiKey = await secrets.GetAsync(SettingKeys.SteamGridDbApiKeySecret, ct);
        if (string.IsNullOrWhiteSpace(apiKey)) return [];
        await using var db = await factory.CreateDbContextAsync(ct);
        var g = await db.Games.AsNoTracking().Select(x => new { x.Id, x.SteamAppId, x.SteamGridDbId }).FirstAsync(x => x.Id == gameId, ct);
        if (g.SteamGridDbId is { } sg) return await gridDb.GetByGameAsync(apiKey, sg, kind, ct);
        if (g.SteamAppId is { } app) return await gridDb.GetBySteamAppAsync(apiKey, app, kind, ct);
        return [];
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
