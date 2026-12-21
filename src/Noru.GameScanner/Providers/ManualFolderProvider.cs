using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>
/// Independent games in folders the USER chose (Settings → Pastas de jogos). Each direct subfolder is a candidate;
/// the best executable is picked by <see cref="ExecutableValidator"/>. Never scans whole disks.
/// </summary>
public sealed class ManualFolderProvider : IGameLibraryProvider
{
    public const string FolderPrefix = "folder:";

    public string PlatformKey => "manual";

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.UserFolders.Count == 0) return Task.FromResult(new ProviderScanResult(PlatformKey, true, true, [], []));

        var games = new List<DiscoveredGame>();
        var notes = new List<string>();
        var complete = true;
        foreach (var folder in request.UserFolders)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder.Path))
            {
                notes.Add($"Pasta indisponível: {folder.Path}");
                complete = false;
                continue;
            }
            IEnumerable<string> candidates;
            try { candidates = Directory.GetDirectories(folder.Path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                notes.Add($"Sem acesso à pasta: {folder.Path}");
                complete = false;
                continue;
            }

            foreach (var dir in candidates)
            {
                var title = Path.GetFileName(dir);
                var ranked = ExecutableValidator.RankExecutables(dir, title, maxDepth: folder.Recursive ? 3 : 1, ct);
                if (ranked.Count == 0) continue;
                var best = ranked[0];
                games.Add(new DiscoveredGame
                {
                    PlatformKey = PlatformKey,
                    ExternalId = FolderPrefix + PathNormalizer.Key(dir),
                    Title = title,
                    InstallPath = PathNormalizer.Clean(dir),
                    ExecutablePath = best.Path,
                    WorkingDirectory = Path.GetDirectoryName(best.Path),
                    // Folder heuristics are never fully certain; strong matches pass, weak ones ask the user.
                    Confidence = Math.Min(best.Score, 0.85),
                    SourcePath = folder.Path,
                });
            }
        }
        return Task.FromResult(new ProviderScanResult(PlatformKey, true, complete, games, notes));
    }
}
