using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>Ubisoft Connect: HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\{id}\InstallDir. Launch: uplay://launch/{id}/0.</summary>
public sealed class UbisoftProvider(ScanEnvironment env) : IGameLibraryProvider
{
    private const string LauncherKey = @"SOFTWARE\WOW6432Node\Ubisoft\Launcher";

    public string PlatformKey => "ubisoft";

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        if (env.Registry.GetString(RegistryRoot.LocalMachine, LauncherKey, "InstallDir") is null)
            return Task.FromResult(ProviderScanResult.NotInstalled(PlatformKey));

        var uninstall = UninstallRegistry.Read(env.Registry).ToList();
        var games = new List<DiscoveredGame>();
        foreach (var id in env.Registry.GetSubKeyNames(RegistryRoot.LocalMachine, $@"{LauncherKey}\Installs"))
        {
            var dir = PathNormalizer.Clean(env.Registry.GetString(RegistryRoot.LocalMachine, $@"{LauncherKey}\Installs\{id}", "InstallDir"));
            if (dir is null) continue;
            var title = uninstall.FirstOrDefault(u => u.KeyName.Equals($"Uplay Install {id}", StringComparison.OrdinalIgnoreCase))?.DisplayName
                        ?? Path.GetFileName(dir);
            games.Add(new DiscoveredGame
            {
                PlatformKey = PlatformKey,
                ExternalId = id,
                Title = title,
                InstallPath = dir,
                LaunchUri = $"uplay://launch/{id}/0",
                Confidence = Directory.Exists(dir) ? 1.0 : 0.5,
                SourcePath = $@"HKLM\{LauncherKey}\Installs\{id}",
            });
        }
        return Task.FromResult(new ProviderScanResult(PlatformKey, true, true, games, []));
    }
}
