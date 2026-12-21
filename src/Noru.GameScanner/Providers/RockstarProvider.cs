using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>
/// Rockstar Games Launcher: HKLM\SOFTWARE\WOW6432Node\Rockstar Games\{game}\InstallFolder.
/// Entries that only carry InstallFolderSteam/InstallFolderEpic belong to those stores and are skipped
/// (the Steam/Epic providers already import them), avoiding duplicates.
/// </summary>
public sealed class RockstarProvider(ScanEnvironment env) : IGameLibraryProvider
{
    private const string RootKey = @"SOFTWARE\WOW6432Node\Rockstar Games";
    private static readonly HashSet<string> NonGameKeys = new(StringComparer.OrdinalIgnoreCase)
        { "Launcher", "Rockstar Games Social Club", "Social Club", "Steam", "Epic" };

    public string PlatformKey => "rockstar";

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        var launcher = PathNormalizer.Clean(env.Registry.GetString(RegistryRoot.LocalMachine, $@"{RootKey}\Launcher", "InstallFolder"));
        if (launcher is null) return Task.FromResult(ProviderScanResult.NotInstalled(PlatformKey));

        var games = new List<DiscoveredGame>();
        var notes = new List<string>();
        foreach (var key in env.Registry.GetSubKeyNames(RegistryRoot.LocalMachine, RootKey))
        {
            ct.ThrowIfCancellationRequested();
            if (NonGameKeys.Contains(key)) continue;
            var values = env.Registry.GetStringValues(RegistryRoot.LocalMachine, $@"{RootKey}\{key}");
            var dir = PathNormalizer.Clean(values.GetValueOrDefault("InstallFolder"));
            if (dir is null)
            {
                if (values.Keys.Any(k => k.StartsWith("InstallFolder", StringComparison.OrdinalIgnoreCase)))
                    notes.Add($"{key}: instalado por outra loja (importado pelo provedor dela).");
                continue;
            }
            var ranked = ExecutableValidator.RankExecutables(dir, key, maxDepth: 1, ct);
            var exe = ranked.Count > 0 ? ranked[0] : null;
            games.Add(new DiscoveredGame
            {
                PlatformKey = PlatformKey,
                ExternalId = key,
                Title = key,
                InstallPath = dir,
                ExecutablePath = exe?.Path,
                WorkingDirectory = dir,
                Confidence = exe is not null ? Math.Max(exe.Score, 0.7) : 0.4,
                SourcePath = $@"HKLM\{RootKey}\{key}",
            });
        }
        return Task.FromResult(new ProviderScanResult(PlatformKey, true, true, games, notes));
    }
}
