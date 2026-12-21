using System.Buffers.Binary;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Metadata.Cache;
using Noru.Metadata.Engine;
using Noru.Metadata.Sources;
using Noru.Settings;
using Shouldly;
using Xunit;

namespace Noru.IntegrationTests;

internal sealed class RoutedHandler(Func<HttpRequestMessage, HttpResponseMessage> route) : HttpMessageHandler
{
    public List<string> Urls { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Urls) Urls.Add(request.RequestUri!.ToString());
        var r = route(request);
        r.RequestMessage = request;
        return Task.FromResult(r);
    }

    public int Count(string fragment)
    {
        lock (Urls) return Urls.Count(u => u.Contains(fragment, StringComparison.Ordinal));
    }
}

internal sealed class MemorySecrets : ISecretStore
{
    private readonly Dictionary<string, string> _values = [];
    public Task<string?> GetAsync(string key, CancellationToken ct = default) => Task.FromResult(_values.GetValueOrDefault(key));
    public Task SetAsync(string key, string value, CancellationToken ct = default) { _values[key] = value; return Task.CompletedTask; }
    public Task<bool> RemoveAsync(string key, CancellationToken ct = default) => Task.FromResult(_values.Remove(key));
    public Task<bool> HasAsync(string key, CancellationToken ct = default) => Task.FromResult(_values.ContainsKey(key));
}

internal sealed class DirLocator(string? path) : ISteamLocator
{
    public string? GetSteamPath() => path;
}

/// <summary>MetadataService against a real SQLite DB, a fake Steam folder and a fake network.</summary>
public sealed class MetadataServiceTests : IAsyncDisposable
{
    private TestDatabase _db = null!;
    private RoutedHandler _http = null!;
    private HttpClient _client = null!;
    private MetadataService _service = null!;
    private readonly MemorySecrets _secrets = new();
    private string _steam = null!;

    public static byte[] Png(int w, int h, byte salt)
    {
        var b = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        "IHDR"u8.CopyTo(b.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), w);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), h);
        b[32] = salt;
        return b;
    }

    private static HttpResponseMessage Json(string s) => new(HttpStatusCode.OK) { Content = new StringContent(s, Encoding.UTF8, "application/json") };
    private static HttpResponseMessage NotFound() => new(HttpStatusCode.NotFound) { Content = new StringContent("") };

    /// <summary>Default network: appdetails for 413150, CDN images for 413150 only, storesearch knows "Minecraft Dungeons".</summary>
    private HttpResponseMessage DefaultRoute(HttpRequestMessage r)
    {
        var url = r.RequestUri!.ToString();
        if (url.Contains("/api/appdetails", StringComparison.Ordinal))
        {
            var id = url.Contains("413150", StringComparison.Ordinal) ? "413150" : url.Contains("1672970", StringComparison.Ordinal) ? "1672970" : null;
            if (id is null) return Json("""{"0":{"success":false}}""");
            return Json("{\"" + id + "\":" + """{"success":true,"data":{"type":"game","name":"Nome Steam","short_description":"Descrição da Steam.","developers":["Dev"],"publishers":["Pub"],"genres":[{"description":"Indie"},{"description":"RPG"}],"release_date":{"date":"26/fev./2016"}}}""" + "}");
        }
        if (url.Contains("/api/storesearch", StringComparison.Ordinal))
            return Json("""{"items":[{"type":"app","name":"Minecraft Dungeons","id":1672970},{"type":"app","name":"Minecraft Legends","id":1928870}]}""");
        if (url.Contains("steamstatic.com", StringComparison.Ordinal) && (url.Contains("/413150/", StringComparison.Ordinal) || url.Contains("/1672970/", StringComparison.Ordinal)))
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png(600, 900, (byte)url.Length)) };
        return NotFound();
    }

    private async Task InitAsync(Func<HttpRequestMessage, HttpResponseMessage>? route = null)
    {
        (_db, _) = await TestDatabase.CreateAsync();
        _steam = Path.Combine(_db.Root, "steam");
        _http = new RoutedHandler(route ?? DefaultRoute);
        _client = new HttpClient(_http);
        var settings = new SettingsService(_db.Factory, _db.Clock, NullLogger<SettingsService>.Instance);
        _service = new MetadataService(_db.Factory, new SteamLocalArt(new DirLocator(_steam)),
            new SteamStoreClient(_client, new RequestGate(TimeSpan.Zero)), new SteamGridDbClient(_client, new RequestGate(TimeSpan.Zero)),
            new ImageCache(_db.Paths, _client), settings, _secrets, _db.Clock, NullLogger<MetadataService>.Instance);
    }

    private async Task<Guid> AddGameAsync(string title, string platformKey, string externalId)
    {
        await using var ctx = await _db.Factory.CreateDbContextAsync();
        var platform = await ctx.Platforms.FirstAsync(p => p.Key == platformKey);
        var game = new Game
        {
            Title = title, SortTitle = TitleNormalizer.SortKey(title), NormalizedTitle = TitleNormalizer.Normalize(title),
            AddedAt = _db.Clock.UtcNow, UpdatedAt = _db.Clock.UtcNow,
        };
        game.Installations.Add(new GameInstallation { ExternalId = externalId, PlatformId = platform.Id, Status = InstallationStatus.Present });
        ctx.Games.Add(game);
        await ctx.SaveChangesAsync();
        return game.Id;
    }

    private void PutLocalArt(int appId, string file, byte salt)
    {
        var dir = Path.Combine(_steam, "appcache", "librarycache", appId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, file), Png(600, 900, salt));
    }

    private async Task<Game> LoadAsync(Guid id)
    {
        await using var ctx = await _db.Factory.CreateDbContextAsync();
        return await ctx.Games.Include(g => g.Images).Include(g => g.Genres).ThenInclude(x => x.Genre).AsNoTracking().FirstAsync(g => g.Id == id);
    }

    [Fact]
    public async Task Steam_game_uses_local_art_then_never_downloads_again()
    {
        await InitAsync();
        var id = await AddGameAsync("Stardew Valley", "steam", "413150");
        PutLocalArt(413150, "library_600x900.jpg", 1);
        PutLocalArt(413150, "library_hero.jpg", 2);

        var first = await _service.RefreshAsync(id, new RefreshOptions(), CancellationToken.None);
        first.Success.ShouldBeTrue();
        _http.Count("library_600x900").ShouldBe(0); // cover came from the local Steam cache
        _http.Count("library_hero").ShouldBe(0);

        var game = await LoadAsync(id);
        game.SteamAppId.ShouldBe(413150);
        game.MetadataFetchedAt.ShouldNotBeNull();
        game.Description.ShouldBe("Descrição da Steam.");
        game.Developer.ShouldBe("Dev");
        game.ReleaseDate.ShouldBe(new DateOnly(2016, 2, 26));
        game.Genres.Select(g => g.Genre!.Name).Order().ShouldBe(["Indie", "RPG"]);
        var cover = game.Images.Single(i => i.Kind == ImageKind.Cover && i.IsSelected);
        File.Exists(cover.LocalPath).ShouldBeTrue();
        cover.LocalPath.ShouldStartWith(_db.Paths.ImageCacheDirectory);
        cover.Width.ShouldBe(600);
        game.Images.Count(i => i.IsSelected).ShouldBe(4); // cover+hero local, logo+banner from CDN

        // The Steam client's own files are untouched.
        File.Exists(Path.Combine(_steam, "appcache", "librarycache", "413150", "library_600x900.jpg")).ShouldBeTrue();

        var imageRequestsBefore = _http.Count("steamstatic.com");
        var second = await _service.RefreshAsync(id, new RefreshOptions(), CancellationToken.None);
        second.Downloads.ShouldBe(0);
        _http.Count("steamstatic.com").ShouldBe(imageRequestsBefore);
        (await LoadAsync(id)).Images.Count.ShouldBe(game.Images.Count);
    }

    [Fact]
    public async Task Forced_refresh_reuses_known_urls_without_downloading()
    {
        await InitAsync();
        var id = await AddGameAsync("Stardew Valley", "steam", "413150");
        await _service.RefreshAsync(id, new RefreshOptions(), CancellationToken.None);
        var before = _http.Count("steamstatic.com");
        before.ShouldBeGreaterThan(0);

        var again = await _service.RefreshAsync(id, new RefreshOptions(ReplaceAutomaticImages: true), CancellationToken.None);
        again.ImagesAdded.ShouldBe(0);
        _http.Count("steamstatic.com").ShouldBe(before);
    }

    [Fact]
    public async Task User_edits_and_user_images_survive_refresh()
    {
        await InitAsync();
        var id = await AddGameAsync("Stardew Valley", "steam", "413150");
        await _service.UpdateDetailsAsync(id, "Meu Stardew", "Minha descrição", "Eu", null, new DateOnly(2020, 1, 2));
        var file = Path.Combine(_db.Root, "minha-capa.png");
        await File.WriteAllBytesAsync(file, Png(300, 450, 9));
        await _service.SetUserImageAsync(id, ImageKind.Cover, file);

        await _service.RefreshAsync(id, new RefreshOptions(ReplaceAutomaticImages: true), CancellationToken.None);

        var game = await LoadAsync(id);
        game.Title.ShouldBe("Meu Stardew");
        game.Description.ShouldBe("Minha descrição");
        game.Developer.ShouldBe("Eu");
        game.ReleaseDate.ShouldBe(new DateOnly(2020, 1, 2));
        game.MetadataLocked.ShouldBeTrue();
        var cover = game.Images.Single(i => i.Kind == ImageKind.Cover && i.IsSelected);
        cover.Source.ShouldBe(ImageSource.User);
        cover.Width.ShouldBe(300);
        File.Exists(file).ShouldBeTrue(); // user's original file is only read
    }

    [Fact]
    public async Task Non_steam_game_is_matched_only_by_exact_title()
    {
        await InitAsync();
        var exact = await AddGameAsync("Minecraft Dungeons", "xbox", "Microsoft.Lovika_8wekyb3d8bbwe!Game");
        var fuzzy = await AddGameAsync("Minecraft", "xbox", "Microsoft.MinecraftUWP_8wekyb3d8bbwe!App");

        await _service.RefreshAsync(exact, new RefreshOptions(), CancellationToken.None);
        await _service.RefreshAsync(fuzzy, new RefreshOptions(), CancellationToken.None);

        (await LoadAsync(exact)).SteamAppId.ShouldBe(1672970);
        var unmatched = await LoadAsync(fuzzy);
        unmatched.SteamAppId.ShouldBeNull();
        unmatched.Images.ShouldBeEmpty(); // default art stays
        unmatched.MetadataStatus!.ShouldContain("chave do SteamGridDB"); // no key configured in this test
        unmatched.MetadataFetchedAt.ShouldNotBeNull(); // not retried automatically every start
    }

    [Fact]
    public async Task Offline_fetch_is_not_marked_done()
    {
        await InitAsync(_ => throw new HttpRequestException("offline"));
        var id = await AddGameAsync("Hades", "steam", "1145360");
        var result = await _service.RefreshAsync(id, new RefreshOptions(), CancellationToken.None);
        result.Success.ShouldBeFalse();
        (await LoadAsync(id)).MetadataFetchedAt.ShouldBeNull(); // retried on the next start
    }

    [Fact]
    public async Task SteamGridDb_is_used_only_with_a_key_and_first_for_non_steam_games()
    {
        await InitAsync(r =>
        {
            var url = r.RequestUri!.ToString();
            if (url.Contains("steamgriddb.com/api/v2/search", StringComparison.Ordinal))
                return Json("""{"success":true,"data":[{"id":777,"name":"Valorant"}]}""");
            if (url.Contains("steamgriddb.com/api/v2/grids/game/777", StringComparison.Ordinal))
                return Json("""{"success":true,"data":[{"id":1,"url":"https://cdn2.steamgriddb.com/grid/v.png","width":600,"height":900}]}""");
            if (url.Contains("steamgriddb.com/api/v2", StringComparison.Ordinal)) return Json("""{"success":true,"data":[]}""");
            if (url.StartsWith("https://cdn2.steamgriddb.com/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png(600, 900, 5)) };
            if (url.Contains("storesearch", StringComparison.Ordinal)) return Json("""{"items":[]}""");
            return NotFound();
        });
        var id = await AddGameAsync("VALORANT", "riot", "valorant");

        await _service.RefreshAsync(id, new RefreshOptions(), CancellationToken.None);
        _http.Count("steamgriddb.com").ShouldBe(0); // no key → never contacted
        (await LoadAsync(id)).Images.ShouldBeEmpty();

        await _secrets.SetAsync(SettingKeys.SteamGridDbApiKeySecret, "k");
        await _service.RefreshAsync(id, new RefreshOptions(), CancellationToken.None);
        var game = await LoadAsync(id);
        game.SteamGridDbId.ShouldBe(777);
        game.Images.Single(i => i.Kind == ImageKind.Cover).Source.ShouldBe(ImageSource.SteamGridDb);
    }

    [Fact]
    public async Task Identity_correction_switches_source_and_keeps_user_images()
    {
        await InitAsync();
        var id = await AddGameAsync("Jogo Estranho", "riot", "x");
        var file = Path.Combine(_db.Root, "fundo.png");
        await File.WriteAllBytesAsync(file, Png(1920, 620, 3));
        await _service.SetUserImageAsync(id, ImageKind.Background, file);

        var result = await _service.SetIdentityAsync(id, new CatalogMatch("Steam", 413150, "Stardew Valley", null));
        result.Success.ShouldBeTrue();
        var game = await LoadAsync(id);
        game.SteamAppId.ShouldBe(413150);
        game.Images.Single(i => i.Kind == ImageKind.Cover && i.IsSelected).Source.ShouldBe(ImageSource.SteamCdn);
        game.Images.Single(i => i.Kind == ImageKind.Background && i.IsSelected).Source.ShouldBe(ImageSource.User);
    }

    [Fact]
    public async Task Invalid_image_content_is_rejected()
    {
        await InitAsync();
        var id = await AddGameAsync("Stardew Valley", "steam", "413150");
        var file = Path.Combine(_db.Root, "fake.png");
        await File.WriteAllTextAsync(file, "<html>not an image</html>");
        await Should.ThrowAsync<InvalidDataException>(() => _service.SetUserImageAsync(id, ImageKind.Cover, file));
    }

    [Fact]
    public async Task Queue_waits_on_rate_limit_and_retries()
    {
        var calls = 0;
        await InitAsync(r =>
        {
            if (r.RequestUri!.ToString().Contains("appdetails", StringComparison.Ordinal) && Interlocked.Increment(ref calls) == 1)
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("") };
                limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
                return limited;
            }
            return DefaultRoute(r);
        });
        var id = await AddGameAsync("Stardew Valley", "steam", "413150");
        var waits = new List<TimeSpan>();
        await using var queue = new DownloadManager(_service, _db.Factory, NullLogger<DownloadManager>.Instance,
            (t, _) => { lock (waits) waits.Add(t); return Task.CompletedTask; });

        (await queue.EnqueueMissingAsync()).ShouldBe(1);
        queue.Enqueue(id, "dup").ShouldBeFalse(); // already pending
        await queue.WhenIdleAsync(TimeSpan.FromSeconds(20));

        waits.ShouldBe([TimeSpan.FromSeconds(30)]);
        var item = queue.Snapshot().Single();
        item.State.ShouldBe(DownloadState.Done);
        (await LoadAsync(id)).MetadataFetchedAt.ShouldNotBeNull();
        (await queue.EnqueueMissingAsync()).ShouldBe(0); // nothing left to fetch
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_db is not null) await _db.DisposeAsync();
    }
}
