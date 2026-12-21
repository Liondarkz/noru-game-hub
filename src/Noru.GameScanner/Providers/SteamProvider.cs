using Microsoft.Extensions.Logging;
using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>Steam: registry → libraryfolders.vdf (every library on every disk) → appmanifest_*.acf.</summary>
public sealed class SteamProvider(ScanEnvironment env, ILogger<SteamProvider> logger) : IGameLibraryProvider
{
    /// <summary>Tools/runtimes that Steam installs as "apps" but are not games.</summary>
    public static readonly HashSet<string> NonGameAppIds =
    [
        "228980",  // Steamworks Common Redistributables
        "250820",  // SteamVR
        "1070560", "1391110", "1628350", // Steam Linux Runtime
        "1493710", "1420170", "961940", "1054830", "1113280", "1245040", "1580130", "2180100", "2348590", "2805730", // Proton
        "1007",    // Steam client
        "243750",  // Source SDK Base 2013 Multiplayer
        "1826330", // Steam Audio
    ];

    public string PlatformKey => "steam";

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        if (FindSteam(env) is not { } steamPath) return Task.FromResult(ProviderScanResult.NotInstalled(PlatformKey));

        var notes = new List<string>();
        var libraries = ReadLibraries(steamPath, notes, logger);
        var games = new List<DiscoveredGame>();
        var complete = true;

        foreach (var library in libraries)
        {
            ct.ThrowIfCancellationRequested();
            var steamapps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamapps))
            {
                notes.Add($"Biblioteca Steam indisponível: {library}");
                complete = false; // disk may be disconnected: don't mark its games missing
                continue;
            }

            foreach (var manifest in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
            {
                try
                {
                    var game = ParseManifest(manifest, steamapps);
                    if (game is not null) games.Add(game);
                }
                catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "Could not read Steam manifest {Manifest}", manifest);
                    notes.Add($"Manifesto Steam ilegível: {Path.GetFileName(manifest)}");
                }
            }
        }

        return Task.FromResult(new ProviderScanResult(PlatformKey, true, complete, games, notes));
    }

    internal static string? FindSteam(ScanEnvironment env)
    {
        var path = PathNormalizer.Clean(env.Registry.GetString(RegistryRoot.CurrentUser, @"Software\Valve\Steam", "SteamPath")
                                        ?? env.Registry.GetString(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"));
        return path is not null && Directory.Exists(path) ? path : null;
    }

    internal static List<string> ReadLibraries(string steamPath, List<string>? notes, ILogger? logger)
    {
        var libraries = new List<string> { steamPath };
        var vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfPath)) return libraries;
        try
        {
            var root = VdfParser.Parse(File.ReadAllText(vdfPath));
            var folders = root.Child("libraryfolders") ?? root.Child("LibraryFolders");
            if (folders is null) return libraries;
            foreach (var entry in folders.Children.Values)
            {
                if (PathNormalizer.Clean(entry.Get("path")) is { } p) libraries.Add(p);
            }
            foreach (var (key, value) in folders.Values) // legacy format: "1" "D:\\SteamLibrary"
            {
                if (int.TryParse(key, out _) && PathNormalizer.Clean(value) is { } p) libraries.Add(p);
            }
        }
        catch (Exception ex) when (ex is FormatException or IOException)
        {
            logger?.LogWarning(ex, "Could not read {File}", vdfPath);
            notes?.Add("libraryfolders.vdf ilegível; usando apenas a biblioteca principal.");
        }
        return libraries.DistinctBy(PathNormalizer.Key).ToList();
    }

    internal static DiscoveredGame? ParseManifest(string manifestPath, string steamappsDir)
    {
        var state = VdfParser.Parse(File.ReadAllText(manifestPath)).Child("AppState")
                    ?? throw new FormatException("AppState missing");
        var appId = state.Get("appid");
        var name = state.Get("name");
        var installDir = state.Get("installdir");
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name) || NonGameAppIds.Contains(appId)) return null;

        _ = int.TryParse(state.Get("StateFlags"), out var flags);
        var fullyInstalled = (flags & 4) != 0;
        var installPath = string.IsNullOrWhiteSpace(installDir) ? null : Path.Combine(steamappsDir, "common", installDir);
        var exists = installPath is not null && Directory.Exists(installPath);

        return new DiscoveredGame
        {
            PlatformKey = "steam",
            ExternalId = appId,
            Title = name,
            InstallPath = installPath,
            LaunchUri = $"steam://rungameid/{appId}",
            // Partially installed / updating games or missing folders need the user's attention.
            Confidence = fullyInstalled && exists ? 1.0 : 0.5,
            SourcePath = manifestPath,
        };
    }
}
