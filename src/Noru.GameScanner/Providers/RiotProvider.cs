using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>
/// Riot: ProgramData\Riot Games\Metadata\{product}.{patchline}\*.product_settings.yaml (product_install_full_path)
/// and RiotClientInstalls.json (client path). Launch: RiotClientServices.exe --launch-product=X --launch-patchline=Y.
/// </summary>
public sealed partial class RiotProvider(ScanEnvironment env, ILogger<RiotProvider> logger) : IGameLibraryProvider
{
    private static readonly Dictionary<string, string> KnownTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["league_of_legends"] = "League of Legends",
        ["teamfighttactics"] = "Teamfight Tactics",
        ["valorant"] = "VALORANT",
        ["bacon"] = "Legends of Runeterra",
        ["lion"] = "2XKO",
    };

    public string PlatformKey => "riot";

    [GeneratedRegex("""^\s*product_install_full_path:\s*"?(?<p>[^"\r\n]+)"?\s*$""", RegexOptions.Multiline)]
    private static partial Regex InstallPathRegex();

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        var riotRoot = Path.Combine(env.ProgramData, "Riot Games");
        var metadata = Path.Combine(riotRoot, "Metadata");
        if (!Directory.Exists(metadata)) return Task.FromResult(ProviderScanResult.NotInstalled(PlatformKey));

        var client = ReadClientPath(Path.Combine(riotRoot, "RiotClientInstalls.json"));
        var notes = new List<string>();
        if (client is null) notes.Add("Riot Client não encontrado; jogos listados, mas a inicialização pode falhar.");

        var games = new List<DiscoveredGame>();
        foreach (var dir in Directory.EnumerateDirectories(metadata))
        {
            ct.ThrowIfCancellationRequested();
            var folder = Path.GetFileName(dir);
            var dot = folder.LastIndexOf('.');
            if (dot <= 0) continue; // "Riot Client" itself
            var product = folder[..dot];
            var patchline = folder[(dot + 1)..];
            var settings = Directory.EnumerateFiles(dir, "*.product_settings.yaml").FirstOrDefault();
            if (settings is null) continue;

            string text;
            try { text = File.ReadAllText(settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not read {File}", settings);
                continue;
            }
            var match = InstallPathRegex().Match(text);
            if (!match.Success) continue; // region-only settings (e.g. league_of_legends.br1)
            var installPath = PathNormalizer.Clean(match.Groups["p"].Value);

            games.Add(new DiscoveredGame
            {
                PlatformKey = PlatformKey,
                ExternalId = folder,
                Title = KnownTitles.TryGetValue(product, out var t) ? t : Prettify(product),
                InstallPath = installPath,
                ExecutablePath = client,
                Arguments = $"--launch-product={product} --launch-patchline={patchline}",
                Confidence = installPath is not null && Directory.Exists(installPath) && client is not null ? 1.0 : 0.5,
                SourcePath = settings,
            });
        }
        return Task.FromResult(new ProviderScanResult(PlatformKey, true, true, games, notes));
    }

    private string? ReadClientPath(string installsJson)
    {
        if (!File.Exists(installsJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(installsJson));
            foreach (var key in new[] { "rc_default", "rc_live" })
            {
                if (doc.RootElement.TryGetProperty(key, out var v) && PathNormalizer.Clean(v.GetString()) is { } p && File.Exists(p)) return p;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            logger.LogWarning(ex, "Could not read {File}", installsJson);
        }
        return null;
    }

    private static string Prettify(string product) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(product.Replace('_', ' '));
}
