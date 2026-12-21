using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Noru.Core.Domain;

namespace Noru.Metadata.Sources;

public sealed record SteamAppDetails(
    int AppId, string Name, string? ShortDescription, IReadOnlyList<string> Developers, IReadOnlyList<string> Publishers,
    DateOnly? ReleaseDate, IReadOnlyList<string> Genres, string? HeaderImage, string? BackgroundImage, string Type);

public sealed record CatalogMatch(string Source, int Id, string Name, string? ThumbnailUrl);

/// <summary>Public Steam Store endpoints (no key). Requests to store.steampowered.com are spaced by a gate.</summary>
public sealed partial class SteamStoreClient(HttpClient http, RequestGate storeGate)
{
    public const string StoreHost = "https://store.steampowered.com";
    public const string CdnHost = "https://shared.steamstatic.com/store_item_assets/steam/apps";

    /// <summary>Returns null when Steam reports the app as unavailable (delisted, region-locked...).</summary>
    public async Task<SteamAppDetails?> GetAppDetailsAsync(int appId, string language, CancellationToken ct)
    {
        await storeGate.WaitAsync(ct);
        var url = $"{StoreHost}/api/appdetails?appids={appId}&l={Uri.EscapeDataString(language)}";
        using var response = await http.GetAsync(url, ct);
        NoruHttp.ThrowIfRateLimited(response);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return ParseAppDetails(doc.RootElement, appId);
    }

    internal static SteamAppDetails? ParseAppDetails(JsonElement root, int appId)
    {
        if (!root.TryGetProperty(appId.ToString(CultureInfo.InvariantCulture), out var entry)) return null;
        if (!entry.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True) return null;
        if (!entry.TryGetProperty("data", out var d)) return null;

        static string? S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? StripControls(v.GetString()) : null;
        static List<string> Arr(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => StripControls(x.GetString())!).Where(x => x.Length > 0).ToList() : [];

        var genres = d.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array
            ? g.EnumerateArray().Select(x => S(x, "description")).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList() : [];
        DateOnly? date = null;
        if (d.TryGetProperty("release_date", out var rd) && S(rd, "date") is { } ds) date = ParseSteamDate(ds);

        return new SteamAppDetails(appId, S(d, "name") ?? string.Empty, CleanText(S(d, "short_description")),
            Arr(d, "developers"), Arr(d, "publishers"), date, genres, S(d, "header_image"),
            S(d, "background_raw") ?? S(d, "background"), S(d, "type") ?? "game");
    }

    /// <summary>Store search by name (used to identify non-Steam games and for "Corrigir identificação").</summary>
    public async Task<IReadOnlyList<CatalogMatch>> SearchAsync(string term, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(term)) return [];
        await storeGate.WaitAsync(ct);
        var url = $"{StoreHost}/api/storesearch/?term={Uri.EscapeDataString(term.Trim())}&l=english&cc=US";
        using var response = await http.GetAsync(url, ct);
        NoruHttp.ThrowIfRateLimited(response);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        return items.EnumerateArray()
            .Where(i => i.TryGetProperty("type", out var t) && t.GetString() == "app" && i.TryGetProperty("id", out _))
            .Select(i => new CatalogMatch("Steam", i.GetProperty("id").GetInt32(), i.GetProperty("name").GetString() ?? "?",
                i.TryGetProperty("tiny_image", out var img) ? img.GetString() : null))
            .ToList();
    }

    /// <summary>Predictable public CDN URLs (work for most titles; newer titles use hashed paths and 404 here).</summary>
    public static IEnumerable<string> CdnCandidates(int appId, ImageKind kind) => kind switch
    {
        ImageKind.Cover => [$"{CdnHost}/{appId}/library_600x900_2x.jpg", $"{CdnHost}/{appId}/library_600x900.jpg"],
        ImageKind.Background => [$"{CdnHost}/{appId}/library_hero.jpg"],
        ImageKind.Logo => [$"{CdnHost}/{appId}/logo.png"],
        ImageKind.Banner => [$"{CdnHost}/{appId}/header.jpg"],
        _ => [],
    };

    [GeneratedRegex("[\u200B-\u200F\u202A-\u202E\u2066-\u2069\uFEFF]")]
    private static partial Regex BidiControls();

    /// <summary>Removes invisible direction/zero-width marks some store entries carry (e.g. "\u202aDouble Eleven").</summary>
    internal static string? StripControls(string? text) => text is null ? null : BidiControls().Replace(text, string.Empty).Trim();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlTag();

    internal static string? CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var plain = WebUtility.HtmlDecode(HtmlTag().Replace(text, " "));
        return string.Join(' ', plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jan"] = 1, ["fev"] = 2, ["feb"] = 2, ["mar"] = 3, ["abr"] = 4, ["apr"] = 4, ["mai"] = 5, ["may"] = 5,
        ["jun"] = 6, ["jul"] = 7, ["ago"] = 8, ["aug"] = 8, ["set"] = 9, ["sep"] = 9, ["out"] = 10, ["oct"] = 10,
        ["nov"] = 11, ["dez"] = 12, ["dec"] = 12,
    };

    [GeneratedRegex(@"^(?<d>\d{1,2})\s*(?:/|de\s+)?\s*(?<m>[A-Za-zçÇ]{3})[a-zçÇ]*\.?,?\s*(?:/|de\s+)?\s*(?<y>\d{4})$")]
    private static partial Regex DayMonthYear();

    [GeneratedRegex(@"^(?<m>[A-Za-z]{3})[a-z]*\.?\s+(?<d>\d{1,2}),\s*(?<y>\d{4})$")]
    private static partial Regex MonthDayYear();

    /// <summary>Parses Steam's localized dates ("26/mai./2026", "12 de mar. de 2020", "May 26, 2026"). Null if unknown.</summary>
    public static DateOnly? ParseSteamDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        var m = DayMonthYear().Match(t);
        if (!m.Success) m = MonthDayYear().Match(t);
        if (!m.Success || !Months.TryGetValue(m.Groups["m"].Value[..3], out var month)) return null;
        var day = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
        var year = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
        return day is >= 1 and <= 31 && day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, day) : null;
    }
}
