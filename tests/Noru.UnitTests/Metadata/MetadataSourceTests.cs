using System.Net;
using System.Text.Json;
using Noru.Core.Domain;
using Noru.Metadata.Cache;
using Noru.Metadata.Sources;
using Shouldly;
using Xunit;

namespace Noru.UnitTests.Metadata;

public sealed class SteamDateTests
{
    [Theory]
    [InlineData("26/mai./2026", 2026, 5, 26)]
    [InlineData("12 de mar. de 2020", 2020, 3, 12)]
    [InlineData("1 dez. 2019", 2019, 12, 1)]
    [InlineData("May 26, 2026", 2026, 5, 26)]
    [InlineData("26 Feb, 2016", 2016, 2, 26)]
    public void Parses_localized_dates(string text, int y, int m, int d) =>
        SteamStoreClient.ParseSteamDate(text).ShouldBe(new DateOnly(y, m, d));

    [Theory]
    [InlineData("Em breve")]
    [InlineData("2026")]
    [InlineData("31/fev./2026")]
    [InlineData("")]
    public void Unknown_dates_are_null(string text) => SteamStoreClient.ParseSteamDate(text).ShouldBeNull();
}

public sealed class SteamStoreParsingTests
{
    private const string Sample = """
        {"413150":{"success":true,"data":{"type":"game","name":"Stardew Valley",
          "short_description":"Você herdou a antiga fazenda do seu avô &amp; <b>mais</b>.",
          "developers":["ConcernedApe"],"publishers":["ConcernedApe"],
          "genres":[{"id":"23","description":"Indie"},{"id":"3","description":"RPG"}],
          "release_date":{"coming_soon":false,"date":"26/fev./2016"},
          "header_image":"https://cdn.example/header.jpg","background_raw":"https://cdn.example/bg.jpg"}}}
        """;

    [Fact]
    public void Parses_appdetails()
    {
        using var doc = JsonDocument.Parse(Sample);
        var d = SteamStoreClient.ParseAppDetails(doc.RootElement, 413150).ShouldNotBeNull();
        d.Name.ShouldBe("Stardew Valley");
        d.ShortDescription.ShouldBe("Você herdou a antiga fazenda do seu avô & mais .");
        d.Developers.ShouldBe(["ConcernedApe"]);
        d.Genres.ShouldBe(["Indie", "RPG"]);
        d.ReleaseDate.ShouldBe(new DateOnly(2016, 2, 26));
        d.HeaderImage.ShouldBe("https://cdn.example/header.jpg");
    }

    [Fact]
    public void Unavailable_app_returns_null()
    {
        using var doc = JsonDocument.Parse("""{"1":{"success":false}}""");
        SteamStoreClient.ParseAppDetails(doc.RootElement, 1).ShouldBeNull();
    }

    [Fact]
    public async Task Search_returns_apps_only()
    {
        var handler = new FakeHttpHandler(_ => FakeHttpHandler.Json("""
            {"total":2,"items":[{"type":"app","name":"Minecraft Dungeons","id":1672970,"tiny_image":"x"},{"type":"sub","name":"Bundle","id":5}]}
            """));
        using var http = new HttpClient(handler);
        using var gate = new RequestGate(TimeSpan.Zero);
        var results = await new SteamStoreClient(http, gate).SearchAsync("Minecraft Dungeons", CancellationToken.None);
        results.Count.ShouldBe(1);
        results[0].Id.ShouldBe(1672970);
        handler.Requests[0].RequestUri!.Query.ShouldContain("term=Minecraft%20Dungeons");
    }

    [Fact]
    public async Task Http_429_becomes_rate_limited_exception()
    {
        var handler = new FakeHttpHandler(_ =>
        {
            var r = FakeHttpHandler.Status(HttpStatusCode.TooManyRequests);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            return r;
        });
        using var http = new HttpClient(handler);
        using var gate = new RequestGate(TimeSpan.Zero);
        var ex = await Should.ThrowAsync<RateLimitedException>(() => new SteamStoreClient(http, gate).GetAppDetailsAsync(1, "brazilian", CancellationToken.None));
        ex.RetryAfter.ShouldBe(TimeSpan.FromSeconds(7));
    }
}

public sealed class SteamGridDbClientTests
{
    [Fact]
    public async Task Sends_bearer_key_only_in_header_and_parses_assets()
    {
        var handler = new FakeHttpHandler(_ => FakeHttpHandler.Json("""
            {"success":true,"data":[{"id":10,"url":"https://cdn2.steamgriddb.com/grid/a.png","thumb":"https://t/a.png","width":600,"height":900,"style":"alternate"}]}
            """));
        using var http = new HttpClient(handler);
        using var gate = new RequestGate(TimeSpan.Zero);
        var assets = await new SteamGridDbClient(http, gate).GetBySteamAppAsync("secret-key", 413150, ImageKind.Cover, CancellationToken.None);

        assets.Single().Width.ShouldBe(600);
        var req = handler.Requests.Single();
        req.Headers.Authorization!.Scheme.ShouldBe("Bearer");
        req.Headers.Authorization.Parameter.ShouldBe("secret-key");
        req.RequestUri!.ToString().ShouldStartWith("https://www.steamgriddb.com/api/v2/grids/steam/413150");
        req.RequestUri.ToString().ShouldNotContain("secret-key");
    }

    [Fact]
    public async Task Invalid_key_is_reported()
    {
        var handler = new FakeHttpHandler(_ => FakeHttpHandler.Status(HttpStatusCode.Unauthorized));
        using var http = new HttpClient(handler);
        using var gate = new RequestGate(TimeSpan.Zero);
        var client = new SteamGridDbClient(http, gate);
        (await client.ValidateKeyAsync("bad", CancellationToken.None)).ShouldBeFalse();
        await Should.ThrowAsync<UnauthorizedSourceException>(() => client.GetBySteamAppAsync("", 1, ImageKind.Cover, CancellationToken.None));
    }

    [Fact]
    public async Task Unknown_game_returns_empty()
    {
        var handler = new FakeHttpHandler(_ => FakeHttpHandler.Status(HttpStatusCode.NotFound));
        using var http = new HttpClient(handler);
        using var gate = new RequestGate(TimeSpan.Zero);
        (await new SteamGridDbClient(http, gate).GetByGameAsync("k", 99, ImageKind.Logo, CancellationToken.None)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Empty_search_response_means_no_results()
    {
        // Seen for real with an unknown term: 200 with an empty body.
        var handler = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Empty) });
        using var http = new HttpClient(handler);
        using var gate = new RequestGate(TimeSpan.Zero);
        (await new SteamGridDbClient(http, gate).SearchAsync("k", "ManualTestGame", CancellationToken.None)).ShouldBeEmpty();
    }
}

public sealed class ImageFormatTests
{
    [Fact]
    public void Detects_formats_and_reads_sizes()
    {
        var png = TestImages.Png(600, 900);
        ImageCache.DetectFormat(png).ShouldBe("png");
        ImageCache.ReadDimensions(png, "png").ShouldBe((600, 900));

        var jpg = TestImages.Jpeg(1920, 620);
        ImageCache.DetectFormat(jpg).ShouldBe("jpg");
        ImageCache.ReadDimensions(jpg, "jpg").ShouldBe((1920, 620));
    }

    [Fact]
    public void Rejects_non_images() => ImageCache.DetectFormat("<html>not found</html>"u8).ShouldBeNull();
}

public sealed class SteamLocalArtTests : IDisposable
{
    private readonly string _steam = Path.Combine(Path.GetTempPath(), "noru-ut-steam", Guid.NewGuid().ToString("N"));

    private sealed class Locator(string? path) : ISteamLocator
    {
        public string? GetSteamPath() => path;
    }

    private string Put(string relative)
    {
        var path = Path.Combine(_steam, "appcache", "librarycache", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.Jpeg(10, 10));
        return path;
    }

    [Fact]
    public void Finds_flat_files_and_prefers_localized_variant()
    {
        Put(@"100\library_600x900.jpg");
        var localized = Put(@"100\library_600x900_brazilian.jpg");
        var hero = Put(@"100\library_hero.jpg");
        var art = new SteamLocalArt(new Locator(_steam));
        art.Find(100, ImageKind.Cover, "brazilian").ShouldBe(localized);
        art.Find(100, ImageKind.Background, "brazilian").ShouldBe(hero);
        art.Find(100, ImageKind.Logo, "brazilian").ShouldBeNull();
    }

    [Fact]
    public void Finds_files_in_hashed_subfolders()
    {
        var cover = Put(@"3768760\1159a0d7e2c4b5a6f7e8d9c0b1a2f3e4d5c6b7a8\library_600x900.jpg");
        new SteamLocalArt(new Locator(_steam)).Find(3768760, ImageKind.Cover, "brazilian").ShouldBe(cover);
    }

    [Fact]
    public void Capsule_is_only_a_fallback_for_covers()
    {
        var capsule = Put(@"200\abc\library_capsule.jpg");
        var art = new SteamLocalArt(new Locator(_steam));
        art.Find(200, ImageKind.Cover, "brazilian").ShouldBeNull();
        art.FindFallback(200, ImageKind.Cover, "brazilian").ShouldBe(capsule);
        art.FindFallback(200, ImageKind.Logo, "brazilian").ShouldBeNull();
    }

    [Fact]
    public void No_steam_means_no_art() => new SteamLocalArt(new Locator(null)).Find(1, ImageKind.Cover, "english").ShouldBeNull();

    public void Dispose()
    {
        if (Directory.Exists(_steam)) Directory.Delete(_steam, true);
    }
}

public sealed class TextCleanupTests
{
    [Fact]
    public void Strips_invisible_direction_marks() =>
        SteamStoreClient.StripControls("\u202aDouble Eleven\u202c ").ShouldBe("Double Eleven");
}
