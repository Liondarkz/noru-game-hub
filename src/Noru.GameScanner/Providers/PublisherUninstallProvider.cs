using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>
/// Best-effort providers for launchers without a documented install manifest (EA App, Battle.net):
/// "Programs and Features" entries from the publisher + executable validation. Results below the confidence
/// threshold require user confirmation. Marked as not validated on real installs (none on the reference PC).
/// </summary>
public abstract class PublisherUninstallProvider(ScanEnvironment env) : IGameLibraryProvider
{
    public abstract string PlatformKey { get; }
    protected abstract string[] PublisherFragments { get; }
    protected abstract string[] LauncherDisplayNames { get; }
    protected abstract string LauncherNote { get; }

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        var entries = UninstallRegistry.Read(env.Registry)
            .Where(e => e.Publisher is not null && PublisherFragments.Any(p => e.Publisher.Contains(p, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var launcherInstalled = entries.Any(e => LauncherDisplayNames.Any(n => e.DisplayName.Contains(n, StringComparison.OrdinalIgnoreCase)));
        if (!launcherInstalled && entries.Count == 0) return Task.FromResult(ProviderScanResult.NotInstalled(PlatformKey));

        var games = new List<DiscoveredGame>();
        foreach (var e in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (LauncherDisplayNames.Any(n => e.DisplayName.Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
            var dir = PathNormalizer.Clean(e.InstallLocation);
            if (dir is null || !Directory.Exists(dir)) continue;
            var ranked = ExecutableValidator.RankExecutables(dir, e.DisplayName, maxDepth: 3, ct);
            if (ranked.Count == 0) continue;
            var best = ranked[0];
            games.Add(new DiscoveredGame
            {
                PlatformKey = PlatformKey,
                ExternalId = e.KeyName,
                Title = e.DisplayName,
                InstallPath = dir,
                ExecutablePath = best.Path,
                WorkingDirectory = Path.GetDirectoryName(best.Path),
                // Heuristic identification: capped so the user confirms unless the executable is a clear match.
                Confidence = Math.Min(best.Score, 0.9),
                SourcePath = e.SourcePath,
            });
        }
        // Leftover uninstall entries without the launcher are reported only when they produced candidates.
        IReadOnlyList<string> notes = launcherInstalled || games.Count > 0 ? [LauncherNote] : [];
        return Task.FromResult(new ProviderScanResult(PlatformKey, launcherInstalled, true, games, notes));
    }
}

public sealed class EaProvider(ScanEnvironment env) : PublisherUninstallProvider(env)
{
    public override string PlatformKey => "ea";
    protected override string[] PublisherFragments => ["Electronic Arts"];
    protected override string[] LauncherDisplayNames => ["EA app", "EA Desktop", "Origin"];
    protected override string LauncherNote => "EA App: identificação heurística (sem manifesto documentado); confirme jogos marcados.";
}

public sealed class BattleNetProvider(ScanEnvironment env) : PublisherUninstallProvider(env)
{
    public override string PlatformKey => "battlenet";
    protected override string[] PublisherFragments => ["Blizzard Entertainment"];
    protected override string[] LauncherDisplayNames => ["Battle.net"];
    protected override string LauncherNote => "Battle.net: identificação heurística (sem manifesto documentado); confirme jogos marcados.";
}
