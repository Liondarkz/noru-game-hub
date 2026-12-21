using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Noru.Core.Domain;

namespace Noru.Metadata.Sources;

public sealed record SgdbAsset(int Id, string Url, string? Thumb, int Width, int Height, string? Style);

/// <summary>
/// SteamGridDB API v2 (requires the user's own API key; https://www.steamgriddb.com/profile/preferences/api).
/// The key is sent only as a Bearer header to www.steamgriddb.com and never logged.
/// </summary>
public sealed class SteamGridDbClient(HttpClient http, RequestGate gate)
{
    public const string ApiBase = "https://www.steamgriddb.com/api/v2";

    private static string Endpoint(ImageKind kind) => kind switch
    {
        ImageKind.Cover => "grids",
        ImageKind.Background => "heroes",
        ImageKind.Logo => "logos",
        ImageKind.Icon => "icons",
        ImageKind.Banner => "grids",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string Filter(ImageKind kind) => kind switch
    {
        ImageKind.Cover => "?dimensions=600x900,342x482,660x930&mimes=image/png,image/jpeg&nsfw=false&humor=false",
        ImageKind.Banner => "?dimensions=460x215,920x430&mimes=image/png,image/jpeg&nsfw=false&humor=false",
        _ => "?mimes=image/png,image/jpeg&nsfw=false&humor=false",
    };

    public Task<IReadOnlyList<SgdbAsset>> GetBySteamAppAsync(string apiKey, int steamAppId, ImageKind kind, CancellationToken ct) =>
        GetAssetsAsync(apiKey, $"{ApiBase}/{Endpoint(kind)}/steam/{steamAppId}{Filter(kind)}", ct);

    public Task<IReadOnlyList<SgdbAsset>> GetByGameAsync(string apiKey, int sgdbGameId, ImageKind kind, CancellationToken ct) =>
        GetAssetsAsync(apiKey, $"{ApiBase}/{Endpoint(kind)}/game/{sgdbGameId}{Filter(kind)}", ct);

    public async Task<IReadOnlyList<CatalogMatch>> SearchAsync(string apiKey, string term, CancellationToken ct)
    {
        using var doc = await GetJsonAsync(apiKey, $"{ApiBase}/search/autocomplete/{Uri.EscapeDataString(term.Trim())}", ct);
        if (doc is null || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return [];
        return data.EnumerateArray().Select(e => new CatalogMatch("SteamGridDB", e.GetProperty("id").GetInt32(),
            e.TryGetProperty("name", out var n) ? n.GetString() ?? "?" : "?", null)).ToList();
    }

    /// <summary>True if the key is accepted (performs one lightweight search).</summary>
    public async Task<bool> ValidateKeyAsync(string apiKey, CancellationToken ct)
    {
        try
        {
            await SearchAsync(apiKey, "portal", ct);
            return true;
        }
        catch (UnauthorizedSourceException)
        {
            return false;
        }
    }

    private async Task<IReadOnlyList<SgdbAsset>> GetAssetsAsync(string apiKey, string url, CancellationToken ct)
    {
        using var doc = await GetJsonAsync(apiKey, url, ct);
        if (doc is null || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return [];
        return data.EnumerateArray()
            .Where(e => e.TryGetProperty("url", out _))
            .Select(e => new SgdbAsset(
                e.GetProperty("id").GetInt32(), e.GetProperty("url").GetString()!,
                e.TryGetProperty("thumb", out var t) ? t.GetString() : null,
                e.TryGetProperty("width", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetInt32() : 0,
                e.TryGetProperty("height", out var h) && h.ValueKind == JsonValueKind.Number ? h.GetInt32() : 0,
                e.TryGetProperty("style", out var s) ? s.GetString() : null))
            .ToList();
    }

    private async Task<JsonDocument?> GetJsonAsync(string apiKey, string url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) throw new UnauthorizedSourceException("SteamGridDB");
        await gate.WaitAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        using var response = await http.SendAsync(request, ct);
        NoruHttp.ThrowIfRateLimited(response);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new UnauthorizedSourceException("SteamGridDB");
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // game unknown to SteamGridDB
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsByteArrayAsync(ct);
        // An unknown search term can come back as an empty body: treat it as "no results", not as an error.
        if (body.AsSpan().Trim(" \t\r\n"u8).IsEmpty) return null;
        return JsonDocument.Parse(body);
    }
}
