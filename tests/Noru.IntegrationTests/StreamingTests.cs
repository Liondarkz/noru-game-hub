using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Core.Domain;
using Noru.Settings;
using Noru.Streaming;
using Noru.Streaming.Network;
using Noru.Streaming.Sunshine;
using Noru.Streaming.Tv;
using Shouldly;
using Xunit;

namespace Noru.IntegrationTests;

/// <summary>In-memory Sunshine Web UI API: Basic auth, apps sorted by name after each save, delete by index, PIN.</summary>
internal sealed class FakeSunshine : HttpMessageHandler
{
    public List<JsonObject> Apps { get; } = [];
    public List<string> Requests { get; } = [];
    public string User { get; set; } = "admin";
    public string Password { get; set; } = "secreta";
    public string? ExpectedPin { get; set; } = "1234";
    public JsonObject? LastPinBody { get; private set; }
    public JsonObject? LastConfig { get; private set; }
    public List<string> Clients { get; } = [];
    public bool NoPending { get; set; }

    public void AddUserApp(string name, string? cmd = null) =>
        Apps.Add(new JsonObject { ["name"] = name, ["cmd"] = cmd ?? string.Empty });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add($"{request.Method} {path}");
        var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{User}:{Password}"));
        if (request.Headers.Authorization?.ToString() != expected) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken)) as JsonObject;

        if (request.Method == HttpMethod.Get && path == "/api/apps")
            return Ok(new JsonObject { ["env"] = new JsonObject(), ["apps"] = new JsonArray(Apps.Select(a => (JsonNode)a.DeepClone()).ToArray()) });
        if (request.Method == HttpMethod.Post && path == "/api/apps")
        {
            var index = body!["index"]!.GetValue<int>();
            var app = (JsonObject)body.DeepClone();
            app.Remove("index");
            if (index == -1) Apps.Add(app);
            else Apps[index] = app;
            Apps.Sort((x, y) => string.Compare(x["name"]!.GetValue<string>(), y["name"]!.GetValue<string>(), StringComparison.Ordinal));
            return Ok(new JsonObject { ["status"] = true });
        }
        if (request.Method == HttpMethod.Delete && path.StartsWith("/api/apps/", StringComparison.Ordinal))
        {
            Apps.RemoveAt(int.Parse(path["/api/apps/".Length..], System.Globalization.CultureInfo.InvariantCulture));
            return Ok(new JsonObject { ["status"] = true, ["result"] = "deleted" });
        }
        if (request.Method == HttpMethod.Get && path == "/api/config") return Ok(new JsonObject { ["status"] = true, ["platform"] = "windows" });
        if (request.Method == HttpMethod.Post && path == "/api/config") { LastConfig = body; return Ok(new JsonObject { ["status"] = true }); }
        if (request.Method == HttpMethod.Get && path == "/api/clients/list")
            return Ok(new JsonObject { ["status"] = true, ["named_certs"] = new JsonArray(Clients.Select(c => (JsonNode)new JsonObject { ["name"] = c, ["uuid"] = Guid.NewGuid().ToString() }).ToArray()) });
        if (request.Method == HttpMethod.Get && path == "/api/pin")
            return Ok(NoPending ? new JsonObject { ["pairings"] = new JsonArray() } : new JsonObject { ["pairings"] = new JsonArray(new JsonObject { ["id"] = new string('a', 32), ["name"] = "LG webOS TV", ["address"] = "192.168.100.50" }) });
        if (request.Method == HttpMethod.Post && path == "/api/pin")
        {
            LastPinBody = body;
            var ok = body!["pin"]!.GetValue<string>() == ExpectedPin;
            if (ok) Clients.Add(body["name"]!.GetValue<string>());
            return Ok(new JsonObject { ["status"] = ok });
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Ok(JsonObject json) => new(HttpStatusCode.OK) { Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json") };
}

internal sealed class FakeConnections(HttpMessageHandler handler) : ISunshineConnectionFactory
{
    public HttpClient Create(CertificatePin pin) => new(handler, disposeHandler: false);
}

internal sealed class FakeSunshineHost(string dir) : ISunshineHost
{
    public bool Running { get; set; } = true;
    public bool Parsec { get; set; }
    public SunshineInstall? Find() => new(dir, "2026.914.233613", true, true);
    public bool IsRunning() => Running;
    public bool IsWebUiListening(int port) => Running && port == 47990;
    public bool IsProcessRunning(string processName) => processName == "parsecd" ? Parsec : Running;
    public bool StartService() => false;
}

internal sealed class FakeProbe : INetworkProbe
{
    public PingStats Ping { get; set; } = NetworkMath.Stats(4, [1, 1, 2, 1]);
    public IReadOnlyList<LocalAdapter> GetAdapters() =>
        [new LocalAdapter("Ethernet", "Realtek PCIe GbE Family Controller", false, 1000, IPAddress.Parse("192.168.100.204"), IPAddress.Parse("255.255.255.0"), true)];
    public Task<PingStats> PingAsync(IPAddress target, int count, CancellationToken ct) => Task.FromResult(Ping);
    public NetworkEnvironment ReadEnvironment() => new(["Rede"], [new FirewallRule("Sunshine", true, true, true, "todas")], true);
}

/// <summary>StreamingService against a real SQLite DB, fake Sunshine files and an in-memory Sunshine API.</summary>
public sealed class StreamingServiceTests : IAsyncDisposable
{
    private const string Exe = @"C:\NORU\NoruGameHub.exe";
    private TestDatabase _db = null!;
    private SettingsService _settings = null!;
    private MemorySecrets _secrets = null!;
    private FakeSunshine _sunshine = null!;
    private FakeSunshineHost _host = null!;
    private StreamingService _service = null!;
    private string _sunshineDir = null!;

    private async Task InitAsync()
    {
        (_db, _) = await TestDatabase.CreateAsync();
        _sunshineDir = Path.Combine(_db.Root, "Sunshine");
        Directory.CreateDirectory(Path.Combine(_sunshineDir, "config"));
        await File.WriteAllTextAsync(Path.Combine(_sunshineDir, "config", "sunshine.log"),
            "[2026-12-20 15:09:04.935]: Info: Found H.264 encoder: h264_amf [amdvce]\n[2026-12-20 15:09:04.935]: Info: Found HEVC encoder: hevc_amf [amdvce]\n");
        await File.WriteAllTextAsync(Path.Combine(_sunshineDir, "config", "sunshine.conf"), "sunshine_name = PC-SALA\nlocale = pt_BR\n");
        _settings = new SettingsService(_db.Factory, _db.Clock, NullLogger<SettingsService>.Instance);
        _secrets = new MemorySecrets();
        _sunshine = new FakeSunshine();
        _sunshine.AddUserApp("Desktop");
        _sunshine.AddUserApp("Steam Big Picture", "steam://open/bigpicture");
        _host = new FakeSunshineHost(_sunshineDir);
        _service = new StreamingService(_db.Factory, _host, new FakeConnections(_sunshine), new FakeProbe(), _settings, _secrets, _db.Clock,
            new StreamingHostOptions(Exe), NullLogger<StreamingService>.Instance);
    }

    public async ValueTask DisposeAsync()
    {
        if (_db is not null) await _db.DisposeAsync();
    }

    private async Task<Guid> AddGameAsync(string title, bool favorite, bool missing = false)
    {
        await using var ctx = await _db.Factory.CreateDbContextAsync();
        var p = await ctx.Platforms.FirstAsync(x => x.Key == "manual");
        var game = new Game { Title = title, IsFavorite = favorite, AddedAt = _db.Clock.UtcNow, UpdatedAt = _db.Clock.UtcNow };
        game.Installations.Add(new GameInstallation { ExternalId = title, PlatformId = p.Id, ExecutablePath = @"C:\Games\" + title + ".exe",
            Status = missing ? InstallationStatus.Missing : InstallationStatus.Present });
        ctx.Games.Add(game);
        await ctx.SaveChangesAsync();
        return game.Id;
    }

    private Task<StreamingResult> ConnectAsync() => _service.ConnectAsync("admin", "secreta");

    private List<string> AppNames() => _sunshine.Apps.Select(a => a["name"]!.GetValue<string>()).ToList();

    private string? Detached(string name) => (_sunshine.Apps.Single(a => a["name"]!.GetValue<string>() == name)["detached"] as JsonArray)?[0]?.GetValue<string>();

    [Fact]
    public async Task Status_reads_encoders_from_sunshine_log()
    {
        await InitAsync();
        var status = await _service.GetStatusAsync();
        status.Installed.ShouldBeTrue();
        status.HasHevc.ShouldBeTrue();
        status.HasH264.ShouldBeTrue();
        status.WebUiListening.ShouldBeTrue();
        status.HasCredentials.ShouldBeFalse();
    }

    [Fact]
    public async Task Wrong_password_is_reported_and_not_stored()
    {
        await InitAsync();
        var result = await _service.ConnectAsync("admin", "errada");
        result.Success.ShouldBeFalse();
        result.Message.ShouldContain("incorretos");
        (await _secrets.HasAsync(SettingKeys.SunshineCredentialsSecret)).ShouldBeFalse();
        (await ConnectAsync()).Success.ShouldBeTrue();
        (await _secrets.HasAsync(SettingKeys.SunshineCredentialsSecret)).ShouldBeTrue();
    }

    [Fact]
    public async Task Phase6_noru_app_is_updated_in_place_to_open_big_picture()
    {
        await InitAsync();
        _sunshine.Apps.Add(new JsonObject { ["name"] = "NORU", ["cmd"] = string.Empty, ["detached"] = new JsonArray($"\"{Exe}\"") });
        await ConnectAsync();
        var result = await _service.SyncAppsAsync();
        result.Updated.ShouldBe(1);
        result.Created.ShouldBe(0);
        _sunshine.Apps.Count(a => a["name"]!.GetValue<string>() == "NORU").ShouldBe(1);
        Detached("NORU").ShouldBe($"\"{Exe}\" --bigpicture");
    }

    [Fact]
    public async Task Sync_creates_noru_and_favorite_games_and_leaves_user_apps_alone()
    {
        await InitAsync();
        var hades = await AddGameAsync("Hades", favorite: true);
        await AddGameAsync("Celeste", favorite: false);
        await AddGameAsync("Removido", favorite: true, missing: true);
        var desktopGame = await AddGameAsync("Desktop", favorite: true); // same name as a user app
        await ConnectAsync();

        var first = await _service.SyncAppsAsync();
        first.Created.ShouldBe(3);
        AppNames().ShouldBe(["Desktop", "Desktop (NORU)", "Hades", "NORU", "Steam Big Picture"], ignoreOrder: true);
        Detached("Hades").ShouldBe($"\"{Exe}\" --launch {hades:D} --tv");
        Detached("Desktop (NORU)").ShouldBe($"\"{Exe}\" --launch {desktopGame:D} --tv");
        Detached("NORU").ShouldBe($"\"{Exe}\" --bigpicture"); // Phase 7: the NORU app opens Big Picture
        _sunshine.Apps.Single(a => a["name"]!.GetValue<string>() == "Steam Big Picture")["cmd"]!.GetValue<string>().ShouldBe("steam://open/bigpicture");

        var again = await _service.SyncAppsAsync();
        (again.Created, again.Updated, again.Removed, again.Unchanged).ShouldBe((0, 0, 0, 3));

        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            (await ctx.SunshineAppLinks.CountAsync()).ShouldBe(2);
            await ctx.Games.Where(g => g.Id == hades).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsFavorite, false));
        }
        var third = await _service.SyncAppsAsync();
        third.Removed.ShouldBe(1);
        AppNames().ShouldBe(["Desktop", "Desktop (NORU)", "NORU", "Steam Big Picture"], ignoreOrder: true);

        await _service.SetSyncModeAsync(1);
        (await _service.SyncAppsAsync()).Created.ShouldBe(2); // Hades and Celeste; the missing game is never added
        AppNames().ShouldContain("Celeste");
        AppNames().ShouldNotContain("Removido");
    }

    [Fact]
    public async Task Play_on_tv_adds_the_game_even_outside_favorites_and_checks_the_tv()
    {
        await InitAsync();
        var celeste = await AddGameAsync("Celeste", favorite: false);
        var noCreds = await _service.PrepareTvPlayAsync(celeste);
        noCreds.Ready.ShouldBeFalse();
        noCreds.Checks[^1].Text.ShouldContain("Conecte o NORU");

        await ConnectAsync();
        (await _service.SaveTvAsync(new TvSetup("TV da sala", "192.168.100.50", TvSystem.LgWebOs, TvConnection.Ethernet100, null))).Success.ShouldBeTrue();
        var check = await _service.PrepareTvPlayAsync(celeste);
        check.Ready.ShouldBeTrue();
        check.AppName.ShouldBe("Celeste");
        check.Checks.ShouldContain(c => c.Text.Contains("TV respondeu"));
        AppNames().ShouldContain("Celeste");
        (await _service.SyncAppsAsync()).Removed.ShouldBe(0); // stays after a normal sync

        _host.Running = false;
        (await _service.PrepareTvPlayAsync(celeste)).Checks.Single().Text.ShouldContain("não está rodando");
    }

    [Fact]
    public async Task Pin_goes_to_the_pending_pairing_and_wrong_pin_fails()
    {
        await InitAsync();
        (await _service.SendPinAsync("12a4", "TV", null)).Success.ShouldBeFalse();
        await ConnectAsync();
        var info = await _service.GetPairingAsync();
        var pending = info.Pending!.Single();
        (await _service.SendPinAsync("9999", "TV da sala", pending.Id)).Success.ShouldBeFalse();
        var ok = await _service.SendPinAsync("1234", "TV da sala", pending.Id);
        ok.Success.ShouldBeTrue();
        _sunshine.LastPinBody!["pairing_id"]!.GetValue<string>().ShouldBe(pending.Id);
        (await _service.GetPairingAsync()).Clients.Single().Name.ShouldBe("TV da sala");

        _sunshine.NoPending = true;
        var none = await _service.SendPinAsync("1234", "TV da sala", null);
        none.Success.ShouldBeFalse();
        none.Message.ShouldContain("Não há pedido de pareamento aberto");
    }

    [Fact]
    public async Task Encoder_settings_keep_the_users_other_sunshine_settings()
    {
        await InitAsync();
        (await _service.GetEncoderSettingsAsync()).ShouldAllBe(s => s.Current == null);
        await ConnectAsync();
        (await _service.ApplyRecommendedEncoderAsync()).Success.ShouldBeTrue();
        var sent = _sunshine.LastConfig!;
        sent["sunshine_name"]!.GetValue<string>().ShouldBe("PC-SALA");
        sent["locale"]!.GetValue<string>().ShouldBe("pt_BR");
        sent["encoder"]!.GetValue<string>().ShouldBe("amdvce");
        sent["amd_usage"]!.GetValue<string>().ShouldBe("ultralowlatency");
        sent["amd_rc"]!.GetValue<string>().ShouldBe("cbr");
        sent["amd_quality"]!.GetValue<string>().ShouldBe("speed");
    }

    [Fact]
    public async Task Matching_the_monitor_keeps_the_users_other_sunshine_settings()
    {
        await InitAsync();
        (await _service.GetDisplayMatchAsync()).ShouldBe(DisplayMatchState.Off);
        (await _service.SetDisplayMatchAsync(true)).Success.ShouldBeFalse(); // not connected yet
        _sunshine.LastConfig.ShouldBeNull();
        await ConnectAsync();
        (await _service.SetDisplayMatchAsync(true)).Success.ShouldBeTrue();
        var sent = _sunshine.LastConfig!;
        sent["sunshine_name"]!.GetValue<string>().ShouldBe("PC-SALA");
        sent["locale"]!.GetValue<string>().ShouldBe("pt_BR");
        sent["dd_configuration_option"]!.GetValue<string>().ShouldBe("verify_only");
        sent["dd_refresh_rate_option"]!.GetValue<string>().ShouldBe("auto");
    }

    [Fact]
    public async Task Amd_encoder_settings_are_refused_without_an_amd_encoder()
    {
        await InitAsync();
        await ConnectAsync();
        await File.WriteAllTextAsync(Path.Combine(_sunshineDir, "config", "sunshine.log"),
            "[2026-12-21 10:00:00.000]: Info: Found H.264 encoder: h264_nvenc [nvenc]\n");
        (await _service.ApplyRecommendedEncoderAsync()).Success.ShouldBeFalse();
        _sunshine.LastConfig.ShouldBeNull();
    }

    [Fact]
    public async Task Tv_setup_validates_ip_and_network_report_uses_it()
    {
        await InitAsync();
        (await _service.SaveTvAsync(new TvSetup("TV", "192.168.1", TvSystem.LgWebOs, TvConnection.Ethernet100, null))).Success.ShouldBeFalse();
        (await _service.SaveTvAsync(new TvSetup("TV da sala", "192.168.100.50", TvSystem.LgWebOs, TvConnection.Ethernet100, "55UQ8050"))).Success.ShouldBeTrue();
        var tv = await _service.GetTvAsync();
        tv!.System.ShouldBe(TvSystem.LgWebOs);
        tv.Model.ShouldBe("55UQ8050");
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            var device = await ctx.StreamingDevices.SingleAsync();
            device.Manufacturer.ShouldBe("LG");
            device.EthernetMbps.ShouldBe(100);
            device.CompatibilityStatus.ShouldBe(CompatibilityStatus.NeedsVerification);
        }
        var report = await _service.DiagnoseNetworkAsync(pingTv: true);
        report.Findings.ShouldContain(f => f.Text.Contains("porta de 100 Mbps") && f.Level == FindingLevel.Ok);
        report.Findings.ShouldContain(f => f.Text.Contains("Pública"));
        report.Findings.ShouldContain(f => f.Text.StartsWith("Ping até a TV", StringComparison.Ordinal));
        report.Findings.ShouldNotContain(f => f.Level == FindingLevel.Problem);
    }
}
