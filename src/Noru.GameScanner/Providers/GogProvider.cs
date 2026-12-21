using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>GOG: HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\{id} (gameName, path, exe, workingDir, launchParam).</summary>
public sealed class GogProvider(ScanEnvironment env) : IGameLibraryProvider
{
    private const string GamesKey = @"SOFTWARE\WOW6432Node\GOG.com\Games";

    public string PlatformKey => "gog";

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        var ids = env.Registry.GetSubKeyNames(RegistryRoot.LocalMachine, GamesKey);
        var galaxy = env.Registry.GetSubKeyNames(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\GOG.com").Count > 0;
        if (ids.Count == 0) return Task.FromResult(galaxy ? new ProviderScanResult(PlatformKey, true, true, [], []) : ProviderScanResult.NotInstalled(PlatformKey));

        var games = new List<DiscoveredGame>();
        foreach (var id in ids)
        {
            var v = env.Registry.GetStringValues(RegistryRoot.LocalMachine, $@"{GamesKey}\{id}");
            var title = v.GetValueOrDefault("gameName") ?? v.GetValueOrDefault("GAMENAME");
            var path = PathNormalizer.Clean(v.GetValueOrDefault("path") ?? v.GetValueOrDefault("PATH"));
            if (string.IsNullOrWhiteSpace(title) || path is null) continue;
            // GOG registers DLCs/dependencies with a "dependsOn" value; they are not separate games.
            if (!string.IsNullOrWhiteSpace(v.GetValueOrDefault("dependsOn"))) continue;
            var exe = PathNormalizer.Clean(v.GetValueOrDefault("exe") ?? v.GetValueOrDefault("EXE"));
            games.Add(new DiscoveredGame
            {
                PlatformKey = PlatformKey,
                ExternalId = id,
                Title = title,
                InstallPath = path,
                ExecutablePath = exe,
                WorkingDirectory = PathNormalizer.Clean(v.GetValueOrDefault("workingDir")) ?? path,
                Arguments = v.GetValueOrDefault("launchParam"),
                Confidence = Directory.Exists(path) && exe is not null && File.Exists(exe) ? 1.0 : 0.5,
                SourcePath = $@"HKLM\{GamesKey}\{id}",
            });
        }
        return Task.FromResult(new ProviderScanResult(PlatformKey, true, true, games, []));
    }
}
