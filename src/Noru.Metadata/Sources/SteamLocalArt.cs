using System.Runtime.Versioning;
using Microsoft.Win32;
using Noru.Core.Domain;

namespace Noru.Metadata.Sources;

public interface ISteamLocator
{
    /// <summary>Steam install folder, or null when Steam is not installed.</summary>
    string? GetSteamPath();
}

[SupportedOSPlatform("windows")]
public sealed class RegistrySteamLocator : ISteamLocator
{
    public string? GetSteamPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam", writable: false);
        var path = key?.GetValue("SteamPath") as string;
        if (string.IsNullOrWhiteSpace(path)) return null;
        var full = Path.GetFullPath(path.Replace('/', '\\'));
        return Directory.Exists(full) ? full : null;
    }
}

/// <summary>
/// Art the Steam client already keeps on disk (appcache\librarycache\{appid}). Read-only: files are copied
/// into NORU's cache, never moved or modified. Works offline.
/// </summary>
public sealed class SteamLocalArt(ISteamLocator locator)
{
    private static readonly Dictionary<ImageKind, string[]> FileNames = new()
    {
        [ImageKind.Cover] = ["library_600x900"],
        [ImageKind.Background] = ["library_hero"],
        [ImageKind.Logo] = ["logo"],
        [ImageKind.Banner] = ["header", "library_header"],
    };

    /// <summary>Lower-resolution local art used only when nothing better exists (newer clients keep a 300×450 capsule).</summary>
    private static readonly Dictionary<ImageKind, string[]> FallbackNames = new()
    {
        [ImageKind.Cover] = ["library_capsule"],
    };

    /// <summary>Best local file for the kind; localized variant (e.g. "_brazilian") preferred when present.</summary>
    public string? Find(int appId, ImageKind kind, string language) =>
        FileNames.TryGetValue(kind, out var names) ? Find(appId, names, language) : null;

    /// <summary>Lower-quality local art (tried after remote sources).</summary>
    public string? FindFallback(int appId, ImageKind kind, string language) =>
        FallbackNames.TryGetValue(kind, out var names) ? Find(appId, names, language) : null;

    private string? Find(int appId, string[] names, string language)
    {
        var steam = locator.GetSteamPath();
        if (steam is null) return null;
        var dir = Path.Combine(steam, "appcache", "librarycache", appId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!Directory.Exists(dir)) return null;

        List<string> files;
        try
        {
            files = Directory.EnumerateFiles(dir, "*.*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true })
                .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        foreach (var name in names)
        {
            var localized = files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals($"{name}_{language}", StringComparison.OrdinalIgnoreCase));
            if (localized is not null) return localized;
            var plain = files.Where(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => new FileInfo(f).LastWriteTimeUtc).FirstOrDefault();
            if (plain is not null) return plain;
        }
        return null;
    }
}
