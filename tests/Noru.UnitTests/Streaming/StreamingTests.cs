using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Noru.Streaming.Network;
using Noru.Streaming.Sunshine;
using Noru.Streaming.Tv;
using Shouldly;
using Xunit;

namespace Noru.UnitTests.Streaming;

public sealed class SunshineFilesTests
{
    [Fact]
    public void Encoders_come_from_the_latest_detection_block()
    {
        string[] log =
        [
            "[2026-12-19 10:00:00.000]: Info: Found H.264 encoder: h264_nvenc [nvenc]",
            "[2026-12-19 10:00:01.000]: Info: Desktop resolution [1920x1080]",
            "[2026-12-20 15:09:04.935]: Info: Found H.264 encoder: h264_amf [amdvce]",
            "[2026-12-20 15:09:04.935]: Info: Found HEVC encoder: hevc_amf [amdvce]",
            "[2026-12-20 15:09:04.935]: Info: Found AV1 encoder: av1_amf [amdvce]",
            "[2026-12-20 15:09:05.000]: Info: Open the Web UI to set your new username and password and getting started",
        ];
        var result = SunshineFiles.ParseEncoders(log);
        result.Encoders.Select(e => e.Codec).ShouldBe(["H.264", "HEVC", "AV1"]);
        result.Encoders.ShouldAllBe(e => e.Api == "amdvce");
        result.Encoders[1].Encoder.ShouldBe("hevc_amf");
        result.DetectedAt!.Value.LocalDateTime.ShouldBe(new DateTime(2026, 12, 20, 15, 9, 4));
    }

    [Fact]
    public void No_encoder_lines_means_nothing_detected()
    {
        var result = SunshineFiles.ParseEncoders(["[2026-12-20 15:09:04.935]: Info: Desktop format [DXGI_FORMAT_B8G8R8A8_UNORM]"]);
        result.Encoders.ShouldBeEmpty();
        result.DetectedAt.ShouldBeNull();
    }

    [Fact]
    public void Conf_parsing_ignores_comments_and_keeps_values_with_equals()
    {
        var conf = SunshineFiles.ParseConf("# comentário\nsunshine_name = PC-SALA\n\nport=47989\ncmd = a=b\nlixo\n");
        conf["sunshine_name"].ShouldBe("PC-SALA");
        conf["port"].ShouldBe("47989");
        conf["cmd"].ShouldBe("a=b");
        conf.Count.ShouldBe(3);
    }

    [Fact]
    public void Session_events_keep_only_relevant_lines()
    {
        var events = SunshineFiles.SessionEvents(
        [
            "[2026-12-20 15:09:04.935]: Info: Desktop resolution [1920x1080]",
            "[2026-12-20 21:00:00.000]: Info: New streaming session started [active sessions: 1]",
            "[2026-12-20 21:30:00.000]: Info: CLIENT DISCONNECTED",
            "Red Primary        : [0.639648,0.330078]",
        ], 10);
        events.Count.ShouldBe(2);
    }

    [Fact]
    public void Encoder_merge_keeps_other_settings_and_sets_recommended()
    {
        var merged = EncoderSettings.Merge(new Dictionary<string, string> { ["sunshine_name"] = "PC", ["encoder"] = "software" });
        merged["sunshine_name"].ShouldBe("PC");
        merged["encoder"].ShouldBe("amdvce");
        merged["amd_usage"].ShouldBe("ultralowlatency");
        merged.Count.ShouldBe(5);
        EncoderSettings.Compare(merged).ShouldAllBe(s => s.Current == s.Recommended);
    }
}

public sealed class DisplayMatchTests
{
    private static Dictionary<string, string> Conf(params (string Key, string Value)[] values) => values.ToDictionary(v => v.Key, v => v.Value);

    [Fact]
    public void Turning_on_changes_only_the_refresh_rate_and_can_be_undone()
    {
        var before = Conf(("sunshine_name", "PC"), ("encoder", "amdvce"));
        DisplayMatch.State(before).ShouldBe(DisplayMatchState.Off);

        var on = DisplayMatch.Enable(before);
        DisplayMatch.State(on).ShouldBe(DisplayMatchState.On);
        on["sunshine_name"].ShouldBe("PC");
        on["encoder"].ShouldBe("amdvce");
        on["dd_configuration_option"].ShouldBe("verify_only");
        on["dd_refresh_rate_option"].ShouldBe("auto");
        on["dd_resolution_option"].ShouldBe("disabled");
        on["dd_hdr_option"].ShouldBe("disabled");
        on["dd_config_revert_on_disconnect"].ShouldBe("enabled");

        var off = DisplayMatch.Disable(on);
        DisplayMatch.State(off).ShouldBe(DisplayMatchState.Off);
        off["encoder"].ShouldBe("amdvce");
        DisplayMatch.State(DisplayMatch.Enable(off)).ShouldBe(DisplayMatchState.On);
    }

    [Fact]
    public void A_monitor_setup_the_user_already_made_in_Sunshine_is_kept()
    {
        var mine = Conf(("dd_configuration_option", "ensure_only_display"), ("dd_refresh_rate_option", "disabled"), ("dd_resolution_option", "auto"));
        DisplayMatch.State(mine).ShouldBe(DisplayMatchState.Off);
        var on = DisplayMatch.Enable(mine);
        on["dd_configuration_option"].ShouldBe("ensure_only_display");
        on["dd_resolution_option"].ShouldBe("auto");
        on.ShouldNotContainKey("dd_hdr_option");
        DisplayMatch.State(on).ShouldBe(DisplayMatchState.On);
        var off = DisplayMatch.Disable(on);
        off["dd_configuration_option"].ShouldBe("ensure_only_display");
        DisplayMatch.State(off).ShouldBe(DisplayMatchState.Off);

        DisplayMatch.State(Conf(("dd_configuration_option", "verify_only"), ("dd_refresh_rate_option", "manual"))).ShouldBe(DisplayMatchState.Custom);
        DisplayMatch.State(Conf(("dd_configuration_option", "verify_only"))).ShouldBe(DisplayMatchState.On); // "auto" is Sunshine's default
    }

    [Theory]
    [InlineData(100, "48,60,100", "100 Hz", "pode igualar")]
    [InlineData(60, "60,100", "60 Hz", "não há o que ajustar")]
    [InlineData(59, "59", "59 Hz", "não há o que ajustar")]
    [InlineData(144, "120,144", "144 Hz", "não oferece 60 Hz")]
    public void Says_what_applies_to_this_monitor(int hz, string rates, string shown, string advice)
    {
        var text = DisplayMatch.Describe(new MonitorInfo(1920, 1080, hz, rates.Split(',').Select(int.Parse).ToList()), DisplayMatchState.Off);
        text.ShouldContain(shown);
        text.ShouldContain(advice);
    }
}

public sealed class CertificatePinTests
{
    private static X509Certificate2 SelfSigned(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    [Fact]
    public void Accepts_only_local_hosts_and_pins_the_first_certificate()
    {
        using var cert = SelfSigned("Sunshine Gamestream Host");
        var first = new CertificatePin(null);
        first.Validate(new Uri("https://192.168.0.10:47990/"), cert).ShouldBeFalse();
        first.Validate(new Uri("https://localhost:47990/"), cert).ShouldBeTrue();
        first.Observed.ShouldBe(cert.Thumbprint);

        new CertificatePin(cert.Thumbprint).Validate(new Uri("https://127.0.0.1:47990/"), cert).ShouldBeTrue();

        using var other = SelfSigned("Outro");
        var pinned = new CertificatePin(cert.Thumbprint);
        pinned.Validate(new Uri("https://localhost:47990/"), other).ShouldBeFalse();
        pinned.Mismatch.ShouldBeTrue();
    }
}

public sealed class SunshineApiClientTests
{
    private sealed class Canned(HttpStatusCode status, string body = "", string? location = null) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (location is not null) response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return response;
        }
    }

    private static SunshineApiClient Client(HttpMessageHandler handler) =>
        new(new HttpClient(handler), new Uri("https://localhost:47990/"), new SunshineCredentials("admin", "s3nha"), new CertificatePin(null));

    [Fact]
    public async Task Sends_basic_auth_and_parses_apps_with_their_index()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"env":{},"apps":[{"name":"Desktop","image-path":"desktop.png"},{"name":"Hades","detached":["\"C:\\NORU\\NoruGameHub.exe\" --launch x --tv"]}]}""");
        var apps = await Client(handler).GetAppsAsync(CancellationToken.None);
        handler.Last!.Headers.Authorization!.Scheme.ShouldBe("Basic");
        Encoding.UTF8.GetString(Convert.FromBase64String(handler.Last.Headers.Authorization.Parameter!)).ShouldBe("admin:s3nha");
        apps.Count.ShouldBe(2);
        apps[1].Index.ShouldBe(1);
        apps[1].Detached.Single().ShouldContain("--launch");
        apps[0].ImagePath.ShouldBe("desktop.png");
    }

    [Fact]
    public async Task Save_app_sends_index_and_detached_command()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"status":true}""");
        await Client(handler).SaveAppAsync(new SunshineAppSpec("Hades", ["\"C:\\NORU\\NoruGameHub.exe\" --launch 1 --tv"], null, @"C:\NORU"), -1, CancellationToken.None);
        handler.Last!.Method.ShouldBe(HttpMethod.Post);
        handler.LastBody!.ShouldContain("\"index\":-1");
        handler.LastBody!.ShouldContain("\"detached\":[");
        handler.LastBody!.ShouldContain("\"auto-detach\":true");
    }

    [Fact]
    public async Task Errors_are_translated()
    {
        (await Should.ThrowAsync<SunshineApiException>(() => Client(new Canned(HttpStatusCode.Unauthorized)).GetAppsAsync(CancellationToken.None)))
            .Error.ShouldBe(SunshineApiError.Unauthorized);
        (await Should.ThrowAsync<SunshineApiException>(() => Client(new Canned(HttpStatusCode.TemporaryRedirect, location: "/welcome")).GetAppsAsync(CancellationToken.None)))
            .Error.ShouldBe(SunshineApiError.NotConfigured);
        (await Should.ThrowAsync<SunshineApiException>(() => Client(new Canned(HttpStatusCode.OK, """{"status":false,"error":"x"}""")).DeleteAppAsync(3, CancellationToken.None)))
            .Message.ShouldContain("x");
        (await Client(new Canned(HttpStatusCode.NotFound)).GetPendingPairingsAsync(CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public async Task Rejection_shows_sunshines_reason()
    {
        var ex = await Should.ThrowAsync<SunshineApiException>(() =>
            Client(new Canned(HttpStatusCode.BadRequest, """{"status":false,"error":"pairing_id must contain exactly 32 hexadecimal characters"}""")).SendPinAsync("1234", "TV", "x", CancellationToken.None));
        ex.Message.ShouldContain("pairing_id must contain exactly 32");
        SunshineApiClient.NormalizePairingId("{0123ABCD-4567-89ab-cdef-0123456789AB}").ShouldBe("0123ABCD456789abcdef0123456789AB");
        SunshineApiClient.NormalizePairingId("abc").ShouldBe("abc");
    }

    [Fact]
    public async Task Pin_includes_pairing_id_only_when_known()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"status":true}""");
        (await Client(handler).SendPinAsync("1234", "TV", null, CancellationToken.None)).ShouldBeTrue();
        handler.LastBody!.ShouldNotContain("pairing_id");
        await Client(handler).SendPinAsync("1234", "TV", "abc", CancellationToken.None);
        handler.LastBody!.ShouldContain("\"pairing_id\":\"abc\"");
    }
}

public sealed class TvGuideTests
{
    private static readonly LocalAdapter Wired = new("Ethernet", "Realtek", false, 1000, IPAddress.Parse("192.168.100.204"), IPAddress.Parse("255.255.255.0"), true);

    [Theory]
    [InlineData(30, FindingLevel.Ok)]
    [InlineData(45, FindingLevel.Info)]
    [InlineData(50, FindingLevel.Info)]
    [InlineData(60, FindingLevel.Warning)]
    public void Bitrate_against_a_100_mbps_tv_port(int mbps, FindingLevel expected)
    {
        var f = TvGuide.Analyze(mbps, TvSystem.AndroidTv, TvConnection.Ethernet100, Wired, null, true);
        f.Single(x => x.Text.Contains("100 Mbps")).Level.ShouldBe(expected);
    }

    [Fact]
    public void Lg_above_40_mbps_gets_the_projects_recommendation()
    {
        TvGuide.Analyze(45, TvSystem.LgWebOs, TvConnection.Ethernet100, Wired, null, null)
            .ShouldContain(x => x.Source == "documentação" && x.Level == FindingLevel.Warning);
        TvGuide.Analyze(35, TvSystem.LgWebOs, TvConnection.Ethernet100, Wired, null, null)
            .ShouldNotContain(x => x.Source == "documentação");
    }

    [Fact]
    public void Ping_loss_wifi_and_other_subnet_are_flagged()
    {
        var lossy = NetworkMath.Stats(20, Enumerable.Repeat(1.0, 18).ToList());
        var f = TvGuide.Analyze(30, TvSystem.LgWebOs, TvConnection.WiFi, Wired with { IsWireless = true }, lossy, false);
        f.ShouldContain(x => x.Text.Contains("PC está no Wi-Fi"));
        f.ShouldContain(x => x.Text.Contains("TV no Wi-Fi"));
        f.ShouldContain(x => x.Level == FindingLevel.Problem && x.Text.Contains("sub-rede"));
        f.ShouldContain(x => x.Text.StartsWith("Ping", StringComparison.Ordinal) && x.Level == FindingLevel.Warning);
        TvGuide.Analyze(30, TvSystem.LgWebOs, TvConnection.Ethernet100, Wired, NetworkMath.Stats(4, []), true)
            .ShouldContain(x => x.Text.Contains("não respondeu"));
    }

    [Fact]
    public void Advice_is_honest_about_each_system()
    {
        TvGuide.Advice(TvSystem.LgWebOs).Status.ShouldBe(Noru.Core.Domain.CompatibilityStatus.NeedsVerification);
        TvGuide.Advice(TvSystem.LgWebOs).Summary.ShouldContain("não está na LG Content Store");
        TvGuide.Advice(TvSystem.AndroidTv).Status.ShouldBe(Noru.Core.Domain.CompatibilityStatus.Compatible);
        TvGuide.Advice(TvSystem.Other).Status.ShouldBe(Noru.Core.Domain.CompatibilityStatus.Incompatible);
    }

    [Fact]
    public void Network_math()
    {
        var s = NetworkMath.Stats(5, [1, 3, 1, 3]);
        s.LossPercent.ShouldBe(20);
        s.AvgMs.ShouldBe(2);
        s.JitterMs.ShouldBe(2);
        NetworkMath.SameSubnet(IPAddress.Parse("192.168.100.204"), IPAddress.Parse("192.168.100.50"), IPAddress.Parse("255.255.255.0")).ShouldBeTrue();
        NetworkMath.SameSubnet(IPAddress.Parse("192.168.100.204"), IPAddress.Parse("192.168.1.50"), IPAddress.Parse("255.255.255.0")).ShouldBeFalse();
    }
}
