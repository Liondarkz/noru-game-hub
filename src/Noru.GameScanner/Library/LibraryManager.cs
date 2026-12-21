using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Database;
using Noru.GameScanner.Common;
using Noru.GameScanner.Engine;

namespace Noru.GameScanner.Library;

public sealed record OperationResult(bool Success, string? Error = null, Guid? GameId = null)
{
    public static OperationResult Ok(Guid? id = null) => new(true, null, id);
    public static OperationResult Fail(string error) => new(false, error);
}

/// <summary>
/// User actions on the library. All of them change only NORU's database: files, game folders, ROMs and
/// other launchers are never touched.
/// </summary>
public sealed class LibraryManager(IDbContextFactory<NoruDbContext> factory, IClock clock, ILogger<LibraryManager> logger)
{
    /// <summary>Adds an executable chosen by the user as a manual game.</summary>
    public async Task<OperationResult> AddManualExecutableAsync(string exePath, string? title, string? arguments, string? workingDirectory = null, CancellationToken ct = default)
    {
        var clean = PathNormalizer.Clean(exePath);
        if (clean is null || !File.Exists(clean)) return OperationResult.Fail("Arquivo não encontrado.");
        if (!clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !ExecutableValidator.IsPeExecutable(clean))
            return OperationResult.Fail("O arquivo não é um executável Windows válido.");

        await using var db = await factory.CreateDbContextAsync(ct);
        var manualId = await PlatformIdAsync(db, "manual", ct);
        var args = string.IsNullOrWhiteSpace(arguments) ? null : arguments.Trim();
        // One launcher may open several games, told apart by the shortcut's arguments (HoYoPlay does this).
        var externalId = ScanEngine.ManualExePrefix + PathNormalizer.Key(clean) + (args is null ? string.Empty : " " + args);
        var existing = await db.GameInstallations.FirstOrDefaultAsync(i => i.PlatformId == manualId && i.ExternalId == externalId, ct);
        if (existing is not null) return new OperationResult(false, "Este executável já está na biblioteca.", existing.GameId);

        // The same executable may already be known through a launcher (e.g. a Steam game).
        var key = PathNormalizer.Key(clean);
        var knownExes = await db.GameInstallations.Where(i => i.ExecutablePath != null).Select(i => new { i.GameId, i.ExecutablePath, i.PlatformId, i.Arguments }).ToListAsync(ct);
        var dup = knownExes.FirstOrDefault(i => PathNormalizer.Key(i.ExecutablePath) == key && (i.PlatformId != manualId || args is null || i.Arguments == args));
        if (dup is not null) return new OperationResult(false, "Este executável já pertence a um jogo da biblioteca.", dup.GameId);

        var name = string.IsNullOrWhiteSpace(title) ? DefaultTitle(clean) : title.Trim();
        var now = clock.UtcNow;
        var game = new Game
        {
            Title = name, SortTitle = TitleNormalizer.SortKey(name), NormalizedTitle = TitleNormalizer.Normalize(name),
            AddedAt = now, UpdatedAt = now, InstallState = InstallState.Installed,
        };
        var dir = Path.GetDirectoryName(clean);
        game.Installations.Add(new GameInstallation
        {
            GameId = game.Id, PlatformId = manualId, ExternalId = externalId, InstallPath = dir, ExecutablePath = clean,
            WorkingDirectory = workingDirectory ?? dir, Arguments = args,
            Status = InstallationStatus.Present, Confidence = 1, FirstSeenAt = now, LastSeenAt = now, UserEdited = true,
            SourcePath = "Adicionado manualmente",
        });
        db.Games.Add(game);
        db.IgnoredInstallations.RemoveRange(db.IgnoredInstallations.Where(i => i.PlatformId == manualId && i.ExternalId == externalId));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Manual game {GameId} added: {Exe}", game.Id, clean);
        return OperationResult.Ok(game.Id);
    }

    /// <summary>"Corrigir caminho": points an installation at a new executable/folder. Scans will not overwrite it.</summary>
    public async Task<OperationResult> FixPathAsync(Guid installationId, string newExecutablePath, CancellationToken ct = default)
    {
        var clean = PathNormalizer.Clean(newExecutablePath);
        if (clean is null || !File.Exists(clean) || !ExecutableValidator.IsPeExecutable(clean))
            return OperationResult.Fail("Selecione um executável Windows válido.");

        await using var db = await factory.CreateDbContextAsync(ct);
        var inst = await db.GameInstallations.Include(i => i.Game).Include(i => i.Platform).FirstOrDefaultAsync(i => i.Id == installationId, ct);
        if (inst is null) return OperationResult.Fail("Instalação não encontrada.");

        var dir = Path.GetDirectoryName(clean);
        inst.ExecutablePath = clean;
        inst.WorkingDirectory = dir;
        if (inst.Platform!.Key == "manual") inst.InstallPath = dir;
        if (inst.ExternalId.StartsWith(ScanEngine.ManualExePrefix, StringComparison.Ordinal))
            inst.ExternalId = ScanEngine.ManualExePrefix + PathNormalizer.Key(clean) + (inst.Arguments is null ? string.Empty : " " + inst.Arguments);
        inst.UserEdited = true;
        inst.Status = InstallationStatus.Present;
        inst.Confidence = 1;
        inst.LastSeenAt = clock.UtcNow;
        inst.Game!.InstallState = InstallState.Installed;
        inst.Game.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Installation {InstallationId} path corrected", installationId);
        return OperationResult.Ok(inst.GameId);
    }

    public Task<OperationResult> SetHiddenAsync(Guid gameId, bool hidden, CancellationToken ct = default) =>
        UpdateGameAsync(gameId, g => g.IsHidden = hidden, ct);

    public Task<OperationResult> SetFavoriteAsync(Guid gameId, bool favorite, CancellationToken ct = default) =>
        UpdateGameAsync(gameId, g => g.IsFavorite = favorite, ct);

    /// <summary>User confirmed that an uncertain detection is a game.</summary>
    public async Task<OperationResult> ConfirmAsync(Guid gameId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.Include(g => g.Installations).FirstOrDefaultAsync(g => g.Id == gameId, ct);
        if (game is null) return OperationResult.Fail("Jogo não encontrado.");
        game.NeedsConfirmation = false;
        game.UpdatedAt = clock.UtcNow;
        foreach (var i in game.Installations.Where(i => i.Status == InstallationStatus.Unconfirmed)) i.Status = InstallationStatus.Present;
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok(gameId);
    }

    /// <summary>
    /// "Excluir somente o registro": removes the game from NORU's database and remembers its installations so scans
    /// do not re-add them. Files on disk are NOT touched. Caller must ask the user for confirmation first.
    /// </summary>
    public async Task<OperationResult> RemoveRecordAsync(Guid gameId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.Include(g => g.Installations).FirstOrDefaultAsync(g => g.Id == gameId, ct);
        if (game is null) return OperationResult.Fail("Jogo não encontrado.");
        var now = clock.UtcNow;
        foreach (var inst in game.Installations)
        {
            var already = await db.IgnoredInstallations.AnyAsync(i => i.PlatformId == inst.PlatformId && i.ExternalId == inst.ExternalId, ct);
            if (!already) db.IgnoredInstallations.Add(new IgnoredInstallation { PlatformId = inst.PlatformId, ExternalId = inst.ExternalId, Title = game.Title, IgnoredAt = now });
        }
        db.Games.Remove(game); // cascades to installations/images/sessions rows only (database records)
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Game record {GameId} removed by user (files untouched)", gameId);
        return OperationResult.Ok();
    }

    /// <summary>Allows previously removed games to be found again by the next scan.</summary>
    public async Task<int> ClearIgnoredAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.IgnoredInstallations.ExecuteDeleteAsync(ct);
    }

    public async Task<IReadOnlyList<LibraryFolder>> GetFoldersAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.LibraryFolders.AsNoTracking().Where(f => f.Kind == LibraryFolderKind.PcGames).OrderBy(f => f.Path).ToListAsync(ct);
    }

    /// <summary>Adds a folder the user chose for independent games. Drive roots are refused (no blind disk scans).</summary>
    public async Task<OperationResult> AddFolderAsync(string path, CancellationToken ct = default)
    {
        var clean = PathNormalizer.Clean(path);
        if (clean is null || !Directory.Exists(clean)) return OperationResult.Fail("Pasta não encontrada.");
        if (Path.GetPathRoot(clean)?.TrimEnd('\\').Equals(clean, StringComparison.OrdinalIgnoreCase) == true)
            return OperationResult.Fail("Escolha uma pasta de jogos, não a raiz do disco.");
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (PathNormalizer.IsSameOrInside(clean, windows)) return OperationResult.Fail("A pasta do Windows não pode ser usada.");

        await using var db = await factory.CreateDbContextAsync(ct);
        var all = await db.LibraryFolders.Where(f => f.Kind == LibraryFolderKind.PcGames).ToListAsync(ct);
        if (all.Any(f => PathNormalizer.Key(f.Path) == PathNormalizer.Key(clean))) return OperationResult.Fail("Esta pasta já está na lista.");
        db.LibraryFolders.Add(new LibraryFolder { Path = clean, Kind = LibraryFolderKind.PcGames, Recursive = false, Enabled = true });
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok();
    }

    public async Task<OperationResult> RemoveFolderAsync(int folderId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var deleted = await db.LibraryFolders.Where(f => f.Id == folderId).ExecuteDeleteAsync(ct);
        return deleted > 0 ? OperationResult.Ok() : OperationResult.Fail("Pasta não encontrada.");
    }

    private async Task<OperationResult> UpdateGameAsync(Guid gameId, Action<Game> change, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.FirstOrDefaultAsync(g => g.Id == gameId, ct);
        if (game is null) return OperationResult.Fail("Jogo não encontrado.");
        change(game);
        game.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok(gameId);
    }

    private static async Task<int> PlatformIdAsync(NoruDbContext db, string key, CancellationToken ct) =>
        await db.Platforms.Where(p => p.Key == key).Select(p => p.Id).SingleAsync(ct);

    private static string DefaultTitle(string exe)
    {
        try
        {
            var product = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductName;
            if (!string.IsNullOrWhiteSpace(product)) return product.Trim();
        }
        catch (IOException) { }
        return Path.GetFileNameWithoutExtension(exe);
    }
}
