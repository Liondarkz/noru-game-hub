using System.Text.Json;
using System.Text.RegularExpressions;

namespace Noru.Updates;

/// <summary>Where releases come from. Fixed at build time: there is no runtime switch that could point an installed NORU elsewhere.</summary>
/// <param name="LatestReleaseUrl">GitHub's "latest release" API address.</param>
/// <param name="DownloadPrefix">Every downloaded file must start with this address.</param>
public sealed record UpdateSource(string LatestReleaseUrl, string DownloadPrefix);

/// <summary>A published version newer than the one running.</summary>
/// <param name="InstallerUrl">Null when the release has no installer or no checksum list; then only the download page is offered.</param>
public sealed record AvailableUpdate(Version Version, string Notes, string PageUrl, string? InstallerName, string? InstallerUrl, string? ChecksumsUrl)
{
    public string VersionText => Version.ToString(3);
}

/// <summary>Reads GitHub's release description. Anything unexpected means "no update", never an exception.</summary>
public static partial class ReleaseFeed
{
    public const string ChecksumsName = "SHA256SUMS.txt";

    [GeneratedRegex(@"\[(?<text>[^\]]+)\]\([^)]+\)", RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"^#+\s*(baixar|download)\b.*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DownloadHeading();

    public static AvailableUpdate? Parse(string json, UpdateSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (Flag(root, "draft") || Flag(root, "prerelease")) return null;
            if (ParseVersion(Text(root, "tag_name")) is not { } version) return null;
            var page = Text(root, "html_url");
            if (page is null || !Uri.TryCreate(page, UriKind.Absolute, out var pageUri) || pageUri.Scheme is not ("https" or "http")) return null;

            string? installerName = null, installerUrl = null, sumsUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = Text(asset, "name");
                    var url = Text(asset, "browser_download_url");
                    if (name is null || url is null || !url.StartsWith(source.DownloadPrefix, StringComparison.Ordinal)) continue;
                    if (name == ChecksumsName) sumsUrl = url;
                    else if (name == $"NORU-GAME-HUB-{version.ToString(3)}-instalador.exe") (installerName, installerUrl) = (name, url);
                }
            }
            if (installerUrl is null || sumsUrl is null) (installerName, installerUrl, sumsUrl) = (null, null, null);
            return new AvailableUpdate(version, ReadableNotes(Text(root, "body") ?? string.Empty), page, installerName, installerUrl, sumsUrl);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>"v0.9.0" → 0.9.0. Exactly three numbers; anything else is ignored.</summary>
    public static Version? ParseVersion(string? tag) =>
        tag is not null && Version.TryParse(tag.TrimStart('v'), out var v) && v.Build >= 0 && v.Revision < 0 ? v : null;

    /// <summary>The Portuguese news of the release as plain text: stops at the download section or at the English part.</summary>
    public static string ReadableNotes(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var lines = new List<string>();
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (line == "---" || DownloadHeading().IsMatch(line)) break;
            line = Link().Replace(line.TrimStart('#').TrimStart(), "${text}").Replace("**", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal);
            if (line.StartsWith("- ", StringComparison.Ordinal)) line = "•  " + line[2..];
            if (line.Length > 0 || (lines.Count > 0 && lines[^1].Length > 0)) lines.Add(line);
        }
        return string.Join("\n", lines).Trim();
    }

    /// <summary>The SHA-256 of a file in a "hash  name" list; null when it is missing or malformed.</summary>
    public static string? ChecksumOf(string list, string fileName)
    {
        ArgumentNullException.ThrowIfNull(list);
        foreach (var line in list.Split('\n'))
        {
            var parts = line.Trim('\uFEFF', '\r', ' ').Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && parts[1] == fileName && parts[0].Length == 64 && parts[0].All(char.IsAsciiHexDigit)) return parts[0];
        }
        return null;
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
