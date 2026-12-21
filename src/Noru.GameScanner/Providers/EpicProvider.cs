using System.Text.Json;
using Microsoft.Extensions.Logging;
using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>Epic Games Store: ProgramData\Epic\EpicGamesLauncher\Data\Manifests\*.item (JSON).</summary>
public sealed class EpicProvider(ScanEnvironment env, ILogger<EpicProvider> logger) : IGameLibraryProvider
{
    public string PlatformKey => "epic";

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        var epicRoot = Path.Combine(env.ProgramData, "Epic", "EpicGamesLauncher");
        if (!Directory.Exists(epicRoot)) return Task.FromResult(ProviderScanResult.NotInstalled(PlatformKey));

        var manifests = Path.Combine(epicRoot, "Data", "Manifests");
        if (!Directory.Exists(manifests))
        {
            // Launcher present, no game ever installed (the case on the reference PC).
            return Task.FromResult(new ProviderScanResult(PlatformKey, true, true, [], ["Epic instalado, nenhum jogo encontrado."]));
        }

        var games = new List<DiscoveredGame>();
        var notes = new List<string>();
        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var game = ParseItem(File.ReadAllText(file), file);
                if (game is not null) games.Add(game);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not read Epic manifest {File}", file);
                notes.Add($"Manifesto Epic ilegível: {Path.GetFileName(file)}");
            }
        }
        return Task.FromResult(new ProviderScanResult(PlatformKey, true, true, games, notes));
    }

    internal static DiscoveredGame? ParseItem(string json, string sourcePath)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string? S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        var appName = S("AppName");
        var title = S("DisplayName");
        if (string.IsNullOrWhiteSpace(appName) || string.IsNullOrWhiteSpace(title)) return null;

        // Unreal Engine builds, plugins and other non-game items share the same folder.
        if (r.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array)
        {
            var categories = cats.EnumerateArray().Select(c => c.GetString() ?? string.Empty).ToList();
            if (categories.Count > 0 && !categories.Contains("games", StringComparer.OrdinalIgnoreCase)) return null;
        }

        var incomplete = r.TryGetProperty("bIsIncompleteInstall", out var inc) && inc.ValueKind == JsonValueKind.True;
        var installPath = PathNormalizer.Clean(S("InstallLocation"));
        var exe = S("LaunchExecutable");
        var exePath = installPath is not null && !string.IsNullOrWhiteSpace(exe) ? Path.Combine(installPath, exe) : null;
        var ns = S("CatalogNamespace");
        var item = S("CatalogItemId");
        var uri = ns is not null && item is not null
            ? $"com.epicgames.launcher://apps/{Uri.EscapeDataString(ns)}%3A{Uri.EscapeDataString(item)}%3A{Uri.EscapeDataString(appName)}?action=launch&silent=true"
            : $"com.epicgames.launcher://apps/{Uri.EscapeDataString(appName)}?action=launch&silent=true";

        return new DiscoveredGame
        {
            PlatformKey = "epic",
            ExternalId = appName,
            Title = title,
            InstallPath = installPath,
            ExecutablePath = exePath,
            LaunchUri = uri,
            Confidence = !incomplete && installPath is not null && Directory.Exists(installPath) ? 1.0 : 0.5,
            SourcePath = sourcePath,
        };
    }
}
