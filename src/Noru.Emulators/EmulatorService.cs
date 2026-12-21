using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Database;
using Noru.Emulators.Detection;
using Noru.Emulators.Profiles;
using Noru.Emulators.Roms;
using Noru.Settings;

namespace Noru.Emulators;

public sealed record EmulatorResult(bool Success, string Message);

public sealed record EmulatorConfigRow(int Id, string ConsoleKey, string ConsoleName, string ArgumentsTemplate, string Extensions,
    IReadOnlyList<string> RomFolders, bool IsDefault, int RomCount);

public sealed record EmulatorRow(int Id, string Name, string ProfileKey, string? Version, string ExecutablePath, bool Exists,
    bool Verified, string Notes, IReadOnlyList<EmulatorConfigRow> Configs);

public sealed record DetectResult(int Found, int Added, IReadOnlyList<string> AddedNames);

/// <param name="Found">Game files found in the folders now, including those already in the library.</param>
public sealed record RomScanResult(int Added, int Updated, int Missing, int Skipped, int Folders, int Found)
{
    public string Message
    {
        get
        {
            if (Folders == 0) return "Nenhuma pasta de ROMs configurada. Adicione uma pasta em um dos emuladores.";
            var head = Found == 0
                ? $"Nenhum arquivo de jogo encontrado em {Folders} pasta(s). Confira a pasta e as extensões do console."
                : Added == 0 && Skipped == 0
                    ? $"{Found} jogo(s) encontrado(s), todos já estão na biblioteca."
                    : $"{Found} jogo(s) encontrado(s): {Added} novo(s) adicionado(s) à biblioteca.";
            var extra = new List<string>();
            if (Updated > 0) extra.Add($"{Updated} atualizado(s)");
            if (Missing > 0) extra.Add($"{Missing} arquivo(s) não encontrado(s) no disco");
            if (Skipped > 0) extra.Add($"{Skipped} que você removeu continua(m) ignorado(s)");
            return extra.Count == 0 ? head : $"{head} {string.Join("; ", extra)}.";
        }
    }
}

public sealed record EmulatorChoice(int ConfigId, string Label);

public sealed record GameEmulation(string ConsoleName, string RomPath, bool RomExists, IReadOnlyList<EmulatorChoice> Choices, int? SelectedConfigId, bool IsOverride);

/// <summary>
/// Emulators, their per-console settings and the ROM library. ROM games are ordinary games with an "emulated"
/// installation whose executable/arguments point to the chosen emulator, so the Phase 4 launcher (sessions, play
/// time, duplicate blocking, --launch) works unchanged. Never installs emulators, never copies, moves or deletes ROMs.
/// </summary>
public sealed class EmulatorService(
    IDbContextFactory<NoruDbContext> factory,
    EmulatorDetector detector,
    ISettingsService settings,
    IClock clock,
    ILogger<EmulatorService> logger)
{
    public const string RomPrefix = "rom:";
    public const string PlatformKey = "emulated";

    // ---------------- Emulators ----------------

    public async Task<IReadOnlyList<EmulatorRow>> GetEmulatorsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var emus = await db.Emulators.AsNoTracking().Include(e => e.ConsoleConfigs).ThenInclude(c => c.Console).ToListAsync(ct);
        var romCounts = await db.Roms.AsNoTracking().GroupBy(r => r.ConsoleId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return emus.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(e =>
        {
            var profile = EmulatorProfiles.Get(e.ProfileKey);
            var configs = e.ConsoleConfigs.OrderBy(c => c.Console!.Name, StringComparer.OrdinalIgnoreCase).Select(c => new EmulatorConfigRow(
                c.Id, c.Console!.Key, c.Console.Name, c.ArgumentsTemplate, c.Extensions, SplitFolders(c.RomDirectories), c.IsDefault,
                romCounts.GetValueOrDefault(c.ConsoleId))).ToList();
            return new EmulatorRow(e.Id, e.Name, e.ProfileKey ?? "?", e.Version, e.ExecutablePath, File.Exists(e.ExecutablePath),
                profile?.Verified ?? false, e.Notes ?? profile?.Notes ?? string.Empty, configs);
        }).ToList();
    }

    public async Task<IReadOnlyList<string>> GetSearchFoldersAsync(CancellationToken ct = default) =>
        (await settings.GetAsync<EmulatorSettings>(SettingKeys.Emulators, ct)).SearchFolders;

    public async Task<EmulatorResult> AddSearchFolderAsync(string folder, CancellationToken ct = default)
    {
        var clean = PathNormalizer.Clean(folder);
        if (clean is null || !Directory.Exists(clean)) return new(false, "Pasta não encontrada.");
        var cfg = await settings.GetAsync<EmulatorSettings>(SettingKeys.Emulators, ct);
        if (cfg.SearchFolders.Any(f => PathNormalizer.Key(f) == PathNormalizer.Key(clean))) return new(false, "Esta pasta já está na lista.");
        cfg.SearchFolders.Add(clean);
        await settings.SetAsync(SettingKeys.Emulators, cfg, ct);
        return new(true, "Pasta adicionada.");
    }

    public async Task RemoveSearchFolderAsync(string folder, CancellationToken ct = default)
    {
        var cfg = await settings.GetAsync<EmulatorSettings>(SettingKeys.Emulators, ct);
        cfg.SearchFolders.RemoveAll(f => PathNormalizer.Key(f) == PathNormalizer.Key(folder));
        await settings.SetAsync(SettingKeys.Emulators, cfg, ct);
    }

    /// <summary>Looks for installed emulators (standard folders, uninstall registry, user folders) and registers new ones.</summary>
    public async Task<DetectResult> DetectAsync(CancellationToken ct = default)
    {
        var folders = await GetSearchFoldersAsync(ct);
        var found = await Task.Run(() => detector.Detect(folders, ct), ct);
        var added = new List<string>();
        foreach (var d in found)
        {
            var r = await RegisterAsync(d, ct);
            if (r.Added) added.Add(d.Profile.DisplayName);
        }
        logger.LogInformation("Emulator detection: {Found} found, {Added} new", found.Count, added.Count);
        return new DetectResult(found.Count, added.Count, added);
    }

    /// <summary>Registers an emulator executable picked by the user.</summary>
    public async Task<EmulatorResult> AddEmulatorAsync(string exePath, CancellationToken ct = default)
    {
        var clean = PathNormalizer.Clean(exePath);
        if (clean is null || !File.Exists(clean)) return new(false, "Arquivo não encontrado.");
        if (!IsPeExecutable(clean)) return new(false, "O arquivo não é um executável Windows válido.");
        var detected = EmulatorDetector.Identify(clean);
        if (detected is null)
            return new(false, "O NORU ainda não tem perfil para este emulador. Perfis disponíveis: " +
                              string.Join(", ", EmulatorProfiles.All.Select(p => p.DisplayName)) + ".");
        var r = await RegisterAsync(detected, ct);
        return r.Added ? new(true, $"{detected.Profile.DisplayName} adicionado.") : new(false, "Este emulador já está cadastrado.");
    }

    private async Task<(bool Added, int Id)> RegisterAsync(DetectedEmulator d, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var key = PathNormalizer.Key(d.ExecutablePath);
        var all = await db.Emulators.ToListAsync(ct);
        var existing = all.FirstOrDefault(e => PathNormalizer.Key(e.ExecutablePath) == key);
        if (existing is not null)
        {
            if (d.Version is not null && existing.Version != d.Version)
            {
                existing.Version = d.Version;
                await db.SaveChangesAsync(ct);
            }
            return (false, existing.Id);
        }

        var consoles = await db.Consoles.ToListAsync(ct);
        var emulator = new Emulator { Name = d.Profile.DisplayName, ExecutablePath = d.ExecutablePath, ProfileKey = d.Profile.Key, Version = d.Version };
        var missingCores = new List<string>();
        foreach (var consoleKey in d.Profile.Consoles)
        {
            var console = consoles.FirstOrDefault(c => c.Key == consoleKey);
            if (console is null) continue;
            var template = d.Profile.ArgumentsTemplate;
            if (template.Contains("{core}", StringComparison.Ordinal))
            {
                var core = FindCore(d, consoleKey);
                if (core is null)
                {
                    missingCores.Add(console.Name);
                    continue;
                }
                template = template.Replace("{core}", core, StringComparison.Ordinal);
            }
            var extra = d.Profile.ExtraExtensions?.GetValueOrDefault(consoleKey);
            var hasDefault = await db.EmulatorConsoleConfigs.AnyAsync(c => c.ConsoleId == console.Id && c.IsDefault, ct);
            emulator.ConsoleConfigs.Add(new EmulatorConsoleConfig
            {
                ConsoleId = console.Id, ArgumentsTemplate = template, IsDefault = !hasDefault,
                Extensions = MergeExtensions(console.DefaultExtensions, extra),
            });
        }
        if (missingCores.Count > 0)
            emulator.Notes = d.Profile.Notes + " Nenhum núcleo encontrado para: " + string.Join(", ", missingCores) + ".";
        db.Emulators.Add(emulator);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Emulator registered: {Profile} {Version} at {Path}", d.Profile.Key, d.Version, d.ExecutablePath);
        return (true, emulator.Id);
    }

    private static string? FindCore(DetectedEmulator d, string consoleKey)
    {
        var dir = Path.Combine(Path.GetDirectoryName(d.ExecutablePath)!, "cores");
        return d.Profile.Cores?.GetValueOrDefault(consoleKey)?.FirstOrDefault(c => File.Exists(Path.Combine(dir, c + ".dll")));
    }

    /// <summary>Removes the emulator from NORU (its files are untouched). Its games move to another emulator of the same console, if any.</summary>
    public async Task<EmulatorResult> RemoveEmulatorAsync(int emulatorId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var emu = await db.Emulators.Include(e => e.ConsoleConfigs).FirstOrDefaultAsync(e => e.Id == emulatorId, ct);
        if (emu is null) return new(false, "Emulador não encontrado.");
        var configIds = emu.ConsoleConfigs.Select(c => c.Id).ToList();
        var consoleIds = emu.ConsoleConfigs.Where(c => c.IsDefault).Select(c => c.ConsoleId).ToList();
        await db.Roms.Where(r => r.EmulatorConfigOverrideId != null && configIds.Contains(r.EmulatorConfigOverrideId.Value))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.EmulatorConfigOverrideId, (int?)null), ct);
        db.Emulators.Remove(emu);
        await db.SaveChangesAsync(ct);
        // Promote another emulator as default for the consoles this one served.
        foreach (var consoleId in consoleIds)
        {
            var next = await db.EmulatorConsoleConfigs.FirstOrDefaultAsync(c => c.ConsoleId == consoleId, ct);
            if (next is not null) next.IsDefault = true;
        }
        await db.SaveChangesAsync(ct);
        await ResyncAsync(db, null, ct);
        logger.LogInformation("Emulator {EmulatorId} removed from NORU (files untouched)", emulatorId);
        return new(true, $"{emu.Name} removido do NORU. Os arquivos do emulador e as ROMs não foram tocados.");
    }

    // ---------------- Per-console configuration ----------------

    public async Task<EmulatorResult> UpdateConfigAsync(int configId, string template, string extensions, CancellationToken ct = default)
    {
        if (ArgumentTemplate.Validate(template) is { } error) return new(false, error);
        var exts = MergeExtensions(extensions, null);
        if (exts.Length == 0) return new(false, "Informe pelo menos uma extensão (ex.: .iso).");
        await using var db = await factory.CreateDbContextAsync(ct);
        var cfg = await db.EmulatorConsoleConfigs.FirstOrDefaultAsync(c => c.Id == configId, ct);
        if (cfg is null) return new(false, "Configuração não encontrada.");
        cfg.ArgumentsTemplate = template.Trim();
        cfg.Extensions = exts;
        await db.SaveChangesAsync(ct);
        await ResyncAsync(db, null, ct);
        return new(true, "Configuração salva.");
    }

    public async Task<EmulatorResult> SetDefaultAsync(int configId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var cfg = await db.EmulatorConsoleConfigs.FirstOrDefaultAsync(c => c.Id == configId, ct);
        if (cfg is null) return new(false, "Configuração não encontrada.");
        foreach (var other in await db.EmulatorConsoleConfigs.Where(c => c.ConsoleId == cfg.ConsoleId).ToListAsync(ct))
            other.IsDefault = other.Id == configId;
        await db.SaveChangesAsync(ct);
        await ResyncAsync(db, null, ct);
        return new(true, "Emulador padrão alterado.");
    }

    public async Task<EmulatorResult> AddRomFolderAsync(int configId, string folder, CancellationToken ct = default)
    {
        var clean = PathNormalizer.Clean(folder);
        if (clean is null || !Directory.Exists(clean)) return new(false, "Pasta não encontrada.");
        if (Path.GetPathRoot(clean)?.TrimEnd('\\') == clean.TrimEnd('\\'))
            return new(false, "Escolha uma pasta de jogos, não a unidade inteira.");
        await using var db = await factory.CreateDbContextAsync(ct);
        var cfg = await db.EmulatorConsoleConfigs.FirstOrDefaultAsync(c => c.Id == configId, ct);
        if (cfg is null) return new(false, "Configuração não encontrada.");
        var folders = SplitFolders(cfg.RomDirectories).ToList();
        if (folders.Any(f => PathNormalizer.Key(f) == PathNormalizer.Key(clean))) return new(false, "Esta pasta já está na lista.");
        folders.Add(clean);
        cfg.RomDirectories = string.Join(';', folders);
        await db.SaveChangesAsync(ct);
        return new(true, "Pasta adicionada. Use \"Procurar ROMs\" para encontrar os jogos.");
    }

    public async Task RemoveRomFolderAsync(int configId, string folder, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var cfg = await db.EmulatorConsoleConfigs.FirstOrDefaultAsync(c => c.Id == configId, ct);
        if (cfg is null) return;
        cfg.RomDirectories = string.Join(';', SplitFolders(cfg.RomDirectories).Where(f => PathNormalizer.Key(f) != PathNormalizer.Key(folder)));
        await db.SaveChangesAsync(ct); // games already found stay in the library
    }

    // ---------------- ROM library ----------------

    public async Task<RomScanResult> ScanRomsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var configs = await db.EmulatorConsoleConfigs.AsNoTracking().Include(c => c.Console).ToListAsync(ct);
        var platformId = await db.Platforms.Where(p => p.Key == PlatformKey).Select(p => p.Id).FirstAsync(ct);
        var ignored = (await db.IgnoredInstallations.Where(i => i.PlatformId == platformId).Select(i => i.ExternalId).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var existing = await db.Roms.ToListAsync(ct);
        var byPath = existing.ToDictionary(r => PathNormalizer.Key(r.FilePath)!, StringComparer.Ordinal);
        var now = clock.UtcNow;
        int added = 0, skipped = 0, folderCount = 0, found = 0;

        foreach (var group in configs.GroupBy(c => c.ConsoleId))
        {
            var folders = group.SelectMany(c => SplitFolders(c.RomDirectories)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (folders.Count == 0) continue;
            folderCount += folders.Count;
            var exts = group.SelectMany(c => c.Extensions.Split(';', StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var candidates = await Task.Run(() => RomScanner.Scan(folders, exts, ct), ct);
            found += candidates.Count;
            foreach (var c in candidates)
            {
                var key = PathNormalizer.Key(c.Path)!;
                if (byPath.TryGetValue(key, out var known))
                {
                    known.FileSize = c.Size;
                    continue;
                }
                var externalId = ExternalIdFor(c.Path);
                if (ignored.Contains(externalId)) { skipped++; continue; }
                var game = new Game
                {
                    Title = c.Title, SortTitle = TitleNormalizer.SortKey(c.Title), NormalizedTitle = TitleNormalizer.Normalize(c.Title),
                    ConsoleId = group.Key, AddedAt = now, UpdatedAt = now, InstallState = InstallState.Installed,
                };
                game.Installations.Add(new GameInstallation
                {
                    ExternalId = externalId, PlatformId = platformId, Status = InstallationStatus.Present, Confidence = 1,
                    FirstSeenAt = now, LastSeenAt = now, SourcePath = c.Path,
                });
                var rom = new Rom { GameId = game.Id, ConsoleId = group.Key, FilePath = c.Path, FileSize = c.Size };
                db.Games.Add(game);
                db.Roms.Add(rom);
                byPath[key] = rom;
                added++;
            }
        }
        await db.SaveChangesAsync(ct);
        var (updated, missing) = await ResyncAsync(db, null, ct);
        var result = new RomScanResult(added, Math.Max(0, updated - added), missing, skipped, folderCount, found);
        logger.LogInformation("ROM scan: {Found} found, {Added} added, {Updated} updated, {Missing} missing, {Skipped} ignored", found, added, result.Updated, missing, skipped);
        return result;
    }

    public async Task<GameEmulation?> GetGameEmulationAsync(Guid gameId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rom = await db.Roms.AsNoTracking().Include(r => r.Console).FirstOrDefaultAsync(r => r.GameId == gameId, ct);
        if (rom is null) return null;
        var configs = await db.EmulatorConsoleConfigs.AsNoTracking().Include(c => c.Emulator).Where(c => c.ConsoleId == rom.ConsoleId).ToListAsync(ct);
        var chosen = Choose(rom, configs);
        var choices = configs.Select(c => new EmulatorChoice(c.Id, c.Emulator!.Name + (c.IsDefault ? " (padrão)" : string.Empty))).ToList();
        return new GameEmulation(rom.Console!.Name, rom.FilePath, File.Exists(rom.FilePath), choices, chosen?.Id,
            rom.EmulatorConfigOverrideId is not null && configs.Any(c => c.Id == rom.EmulatorConfigOverrideId));
    }

    /// <summary>Per-game emulator choice; null returns to the console's default.</summary>
    public async Task<EmulatorResult> SetGameEmulatorAsync(Guid gameId, int? configId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rom = await db.Roms.FirstOrDefaultAsync(r => r.GameId == gameId, ct);
        if (rom is null) return new(false, "Este jogo não é uma ROM.");
        if (configId is { } id && !await db.EmulatorConsoleConfigs.AnyAsync(c => c.Id == id && c.ConsoleId == rom.ConsoleId, ct))
            return new(false, "Emulador inválido para este console.");
        rom.EmulatorConfigOverrideId = configId;
        await db.SaveChangesAsync(ct);
        await ResyncAsync(db, gameId, ct);
        return new(true, "Emulador do jogo alterado.");
    }

    /// <summary>Rewrites executable/arguments of ROM installations from the current emulator settings.</summary>
    private async Task<(int Updated, int Missing)> ResyncAsync(NoruDbContext db, Guid? onlyGame, CancellationToken ct)
    {
        var configs = await db.EmulatorConsoleConfigs.AsNoTracking().Include(c => c.Emulator).ToListAsync(ct);
        var roms = await db.Roms.Where(r => onlyGame == null || r.GameId == onlyGame).ToListAsync(ct);
        var gameIds = roms.Select(r => r.GameId).ToList();
        var installs = await db.GameInstallations.Include(i => i.Platform)
            .Where(i => gameIds.Contains(i.GameId) && i.ExternalId.StartsWith(RomPrefix)).ToListAsync(ct);
        var games = await db.Games.Where(g => gameIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, ct);
        int updated = 0, missing = 0;
        foreach (var rom in roms)
        {
            var inst = installs.FirstOrDefault(i => i.GameId == rom.GameId);
            if (inst is null) continue;
            var cfg = Choose(rom, configs.Where(c => c.ConsoleId == rom.ConsoleId).ToList());
            var romExists = File.Exists(rom.FilePath);
            var emuExists = cfg is not null && File.Exists(cfg.Emulator!.ExecutablePath);
            var before = (inst.ExecutablePath, inst.Arguments, inst.Status);
            if (cfg is not null && !inst.UserEdited)
            {
                var exe = cfg.Emulator!.ExecutablePath;
                inst.ExecutablePath = exe;
                inst.InstallPath = Path.GetDirectoryName(exe);
                inst.WorkingDirectory = Path.GetDirectoryName(exe);
                inst.Arguments = ArgumentTemplate.ToCommandLine(ArgumentTemplate.Expand(cfg.ArgumentsTemplate, rom.FilePath, exe));
            }
            else if (cfg is null)
            {
                inst.ExecutablePath = null;
                inst.Arguments = null;
            }
            inst.SourcePath = rom.FilePath;
            inst.Status = romExists && (emuExists || (inst.UserEdited && File.Exists(inst.ExecutablePath))) ? InstallationStatus.Present : InstallationStatus.Missing;
            if (inst.Status == InstallationStatus.Present) inst.LastSeenAt = clock.UtcNow;
            if (!romExists) missing++;
            if (before != (inst.ExecutablePath, inst.Arguments, inst.Status)) updated++;
            if (games.TryGetValue(rom.GameId, out var game))
                game.InstallState = inst.Status == InstallationStatus.Present ? InstallState.Installed : InstallState.Missing;
        }
        await db.SaveChangesAsync(ct);
        return (updated, missing);
    }

    private static EmulatorConsoleConfig? Choose(Rom rom, List<EmulatorConsoleConfig> configsForConsole) =>
        configsForConsole.FirstOrDefault(c => c.Id == rom.EmulatorConfigOverrideId)
        ?? configsForConsole.FirstOrDefault(c => c.IsDefault)
        ?? (configsForConsole.Count > 0 ? configsForConsole[0] : null);

    public static string ExternalIdFor(string romPath)
    {
        var key = PathNormalizer.Key(romPath)!;
        if (key.Length <= 500) return RomPrefix + key;
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));
        return RomPrefix + "sha256:" + hash;
    }

    private static string[] SplitFolders(string? value) =>
        (value ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal static string MergeExtensions(string? a, string? b) =>
        string.Join(';', $"{a};{b}".Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(e => e.StartsWith('.') ? e.ToLowerInvariant() : "." + e.ToLowerInvariant()).Distinct(StringComparer.Ordinal));

    private static bool IsPeExecutable(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> mz = stackalloc byte[2];
            return fs.Read(mz) == 2 && mz[0] == (byte)'M' && mz[1] == (byte)'Z';
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
