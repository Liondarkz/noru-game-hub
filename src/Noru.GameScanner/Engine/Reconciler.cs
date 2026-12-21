using Microsoft.EntityFrameworkCore;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Database;

namespace Noru.GameScanner.Engine;

/// <summary>Applies provider results to the database for one scan run. See <see cref="ScanEngine"/>.</summary>
internal sealed class Reconciler(NoruDbContext db, ScanRun run, DateTimeOffset now)
{
    private Dictionary<int, string> _platformKeys = [];

    public int NeedsConfirmationCount { get; private set; }

    public async Task ApplyAsync(IReadOnlyList<ProviderScanResult> results, IReadOnlyList<ScanFolder> folders, CancellationToken ct)
    {
        var platforms = await db.Platforms.ToDictionaryAsync(p => p.Key, p => p.Id, ct);
        var platformKeys = platforms.ToDictionary(p => p.Value, p => p.Key);
        _platformKeys = platformKeys;
        var ignored = (await db.IgnoredInstallations.AsNoTracking().Select(i => new { i.PlatformId, i.ExternalId }).ToListAsync(ct))
            .Select(i => (i.PlatformId, i.ExternalId)).ToHashSet();
        var installations = await db.GameInstallations.Include(i => i.Game).ToListAsync(ct);
        var byKey = installations.ToDictionary(i => (i.PlatformId, i.ExternalId));
        var games = await db.Games.ToListAsync(ct);
        var byTitle = games.Where(g => g.NormalizedTitle.Length > 0).GroupBy(g => g.NormalizedTitle).ToDictionary(g => g.Key, g => g.First());
        var seen = new HashSet<Guid>();
        var touchedGames = new HashSet<Game>();

        foreach (var result in results)
        {
            if (!platforms.TryGetValue(result.PlatformKey, out var platformId)) continue;
            foreach (var d in result.Games.DistinctBy(g => g.ExternalId))
            {
                ct.ThrowIfCancellationRequested();
                run.Found++;
                if (ignored.Contains((platformId, d.ExternalId))) continue;

                if (byKey.TryGetValue((platformId, d.ExternalId), out var inst))
                {
                    UpdateExisting(inst, d);
                }
                else
                {
                    inst = AddNew(d, platformId, platformKeys, installations, byTitle);
                    byKey[(platformId, d.ExternalId)] = inst;
                    installations.Add(inst);
                }
                seen.Add(inst.Id);
                touchedGames.Add(inst.Game!);
            }
        }

        // Missing: only for platforms whose provider completed successfully.
        var completePlatformIds = results.Where(r => r.Complete && platforms.ContainsKey(r.PlatformKey))
            .Select(r => platforms[r.PlatformKey]).ToHashSet();
        foreach (var inst in installations.Where(i => !seen.Contains(i.Id)))
        {
            if (inst.PlatformId == platforms.GetValueOrDefault("manual") && inst.ExternalId.StartsWith(ScanEngine.ManualExePrefix, StringComparison.Ordinal))
            {
                CheckManualExecutable(inst, folders);
                touchedGames.Add(inst.Game!);
                continue;
            }
            if (!completePlatformIds.Contains(inst.PlatformId) || inst.Status == InstallationStatus.Missing) continue;
            inst.Status = InstallationStatus.Missing;
            run.Missing++;
            Item(ScanItemAction.Missing, inst, platformKeys, $"Não encontrado em {inst.InstallPath ?? "(sem pasta)"}. O registro, o tempo de jogo e as capas foram mantidos.");
            touchedGames.Add(inst.Game!);
        }

        foreach (var game in touchedGames) RecomputeInstallState(game, installations);
    }

    private void UpdateExisting(GameInstallation inst, DiscoveredGame d)
    {
        var game = inst.Game!;
        var changes = new List<string>();

        if (!inst.UserEdited)
        {
            var oldKey = PathNormalizer.Key(inst.InstallPath);
            var newKey = PathNormalizer.Key(d.InstallPath);
            if (oldKey is not null && newKey is not null && oldKey != newKey)
            {
                run.Moved++;
                Item(ScanItemAction.Moved, inst, null, $"{inst.InstallPath} → {d.InstallPath}");
                inst.InstallPath = d.InstallPath;
            }
            else if (oldKey is null && newKey is not null)
            {
                inst.InstallPath = d.InstallPath;
                changes.Add("pasta");
            }
            if (Set(inst.ExecutablePath, d.ExecutablePath, v => inst.ExecutablePath = v)) changes.Add("executável");
            if (Set(inst.LaunchUri, d.LaunchUri, v => inst.LaunchUri = v)) changes.Add("inicialização");
            if (Set(inst.Arguments, d.Arguments, v => inst.Arguments = v)) changes.Add("argumentos");
            if (Set(inst.WorkingDirectory, d.WorkingDirectory, v => inst.WorkingDirectory = v)) changes.Add("diretório de trabalho");
        }
        if (!game.MetadataLocked && game.Title != d.Title && d.Title.Length > 0)
        {
            game.Title = d.Title;
            game.SortTitle = TitleNormalizer.SortKey(d.Title);
            game.NormalizedTitle = TitleNormalizer.Normalize(d.Title);
            game.UpdatedAt = now;
            changes.Add("nome");
        }

        if (game.NeedsConfirmation && inst.Confidence < ScanThresholds.MinimumConfidence && d.Confidence >= ScanThresholds.MinimumConfidence)
        {
            // First seen half-installed; the launcher now reports it finished, so there is nothing left to ask.
            game.NeedsConfirmation = false;
            game.AddedAt = now;
            run.Added++;
            Item(ScanItemAction.Added, inst, null, d.InstallPath);
        }
        else if (inst.Status == InstallationStatus.Missing)
        {
            Item(ScanItemAction.Reinstalled, inst, null, $"Encontrado novamente em {inst.InstallPath}.");
            run.Updated++;
        }
        else if (changes.Count > 0)
        {
            Item(ScanItemAction.Updated, inst, null, "Atualizado: " + string.Join(", ", changes));
            run.Updated++;
        }

        inst.Status = d.Confidence < ScanThresholds.MinimumConfidence && game.NeedsConfirmation ? InstallationStatus.Unconfirmed : InstallationStatus.Present;
        inst.Confidence = d.Confidence;
        inst.SourcePath = d.SourcePath;
        inst.LastSeenAt = now;
        inst.LastScanRunId = run.Id;
        if (game.NeedsConfirmation) NeedsConfirmationCount++;
    }

    private GameInstallation AddNew(DiscoveredGame d, int platformId, Dictionary<int, string> platformKeys,
        List<GameInstallation> installations, Dictionary<string, Game> byTitle)
    {
        var lowConfidence = d.Confidence < ScanThresholds.MinimumConfidence;
        var pathKey = PathNormalizer.Key(d.InstallPath);

        // Same folder already registered by another platform (e.g. Rockstar entry pointing at the Steam folder):
        // it is the same game → attach as an extra installation instead of creating a duplicate.
        var samePath = pathKey is null ? null : installations.FirstOrDefault(i => i.PlatformId != platformId && PathNormalizer.Key(i.InstallPath) == pathKey);
        var game = samePath?.Game;
        var normalized = TitleNormalizer.Normalize(d.Title);

        if (game is null)
        {
            game = new Game
            {
                Title = d.Title,
                SortTitle = TitleNormalizer.SortKey(d.Title),
                NormalizedTitle = normalized,
                AddedAt = now,
                UpdatedAt = now,
                InstallState = InstallState.Installed,
                NeedsConfirmation = lowConfidence,
            };
            db.Games.Add(game);
        }

        var inst = new GameInstallation
        {
            Game = game,
            GameId = game.Id,
            PlatformId = platformId,
            ExternalId = d.ExternalId,
            InstallPath = d.InstallPath,
            ExecutablePath = d.ExecutablePath,
            WorkingDirectory = d.WorkingDirectory,
            Arguments = d.Arguments,
            LaunchUri = d.LaunchUri,
            Confidence = d.Confidence,
            Status = lowConfidence ? InstallationStatus.Unconfirmed : InstallationStatus.Present,
            FirstSeenAt = now,
            LastSeenAt = now,
            LastScanRunId = run.Id,
            SourcePath = d.SourcePath,
        };
        game.Installations.Add(inst);
        db.GameInstallations.Add(inst);

        if (samePath is not null)
        {
            run.Added++;
            Item(ScanItemAction.Added, inst, platformKeys, $"Instalação adicional do mesmo jogo (mesma pasta que {platformKeys[samePath.PlatformId]}).");
        }
        else if (lowConfidence)
        {
            NeedsConfirmationCount++;
            Item(ScanItemAction.NeedsConfirmation, inst, platformKeys, $"Identificação incerta ({d.Confidence:P0}). Confirme se é um jogo: {d.ExecutablePath ?? d.InstallPath}");
        }
        else
        {
            run.Added++;
            Item(ScanItemAction.Added, inst, platformKeys, d.InstallPath);
        }

        if (samePath is null && normalized.Length > 0)
        {
            if (byTitle.TryGetValue(normalized, out var other) && other.Id != game.Id)
            {
                Item(ScanItemAction.PossibleDuplicate, inst, platformKeys, $"Mesmo nome de um jogo já na biblioteca (\"{other.Title}\"). Mantidos separados; verifique se é duplicata.");
            }
            else
            {
                byTitle[normalized] = game;
            }
        }
        return inst;
    }

    private void CheckManualExecutable(GameInstallation inst, IReadOnlyList<ScanFolder> folders)
    {
        if (inst.ExecutablePath is not null && File.Exists(inst.ExecutablePath))
        {
            if (inst.Status == InstallationStatus.Missing)
            {
                Item(ScanItemAction.Reinstalled, inst, null, $"Executável encontrado novamente: {inst.ExecutablePath}");
                run.Updated++;
            }
            inst.Status = InstallationStatus.Present;
            inst.LastSeenAt = now;
            return;
        }

        // Moved? Look for a single file with the same name in the user's game folders (bounded depth).
        var fileName = inst.ExecutablePath is null ? null : Path.GetFileName(inst.ExecutablePath);
        if (fileName is not null)
        {
            var matches = folders.Where(f => Directory.Exists(f.Path))
                .SelectMany(f => SafeFind(f.Path, fileName))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToList();
            if (matches.Count == 1 && !inst.UserEdited)
            {
                var old = inst.ExecutablePath;
                inst.ExecutablePath = matches[0];
                inst.InstallPath = Path.GetDirectoryName(matches[0]);
                inst.WorkingDirectory = inst.InstallPath;
                inst.ExternalId = ScanEngine.ManualExePrefix + PathNormalizer.Key(matches[0]);
                inst.Status = InstallationStatus.Present;
                inst.LastSeenAt = now;
                run.Moved++;
                Item(ScanItemAction.Moved, inst, null, $"{old} → {matches[0]}");
                return;
            }
        }

        if (inst.Status != InstallationStatus.Missing)
        {
            inst.Status = InstallationStatus.Missing;
            run.Missing++;
            Item(ScanItemAction.Missing, inst, null, $"Executável não encontrado: {inst.ExecutablePath}. Use \"Corrigir caminho\" se o jogo foi movido.");
        }
    }

    private static List<string> SafeFind(string root, string fileName)
    {
        try
        {
            return Directory.EnumerateFiles(root, fileName, new EnumerationOptions
            {
                RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint,
            }).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void RecomputeInstallState(Game game, List<GameInstallation> all)
    {
        var mine = all.Where(i => i.Game == game).ToList();
        game.InstallState = mine.Count == 0 ? InstallState.Unknown
            : mine.Any(i => i.Status != InstallationStatus.Missing) ? InstallState.Installed
            : InstallState.Missing;
    }

    private static bool Set(string? current, string? discovered, Action<string?> setter)
    {
        if (discovered is null || string.Equals(current, discovered, StringComparison.Ordinal)) return false;
        setter(discovered);
        return true;
    }

    private void Item(ScanItemAction action, GameInstallation inst, Dictionary<int, string>? platformKeys, string? detail)
    {
        run.Items.Add(new ScanRunItem
        {
            InstallationId = inst.Id,
            GameId = inst.GameId,
            PlatformKey = (platformKeys ?? _platformKeys).GetValueOrDefault(inst.PlatformId),
            Title = inst.Game?.Title,
            Action = action,
            Detail = detail,
        });
    }
}
