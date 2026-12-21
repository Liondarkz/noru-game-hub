using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Settings;
using Noru.Updates;
using Shouldly;

namespace Noru.IntegrationTests;

/// <summary>UpdateService against real settings and files, with a fake GitHub.</summary>
public sealed class UpdateServiceTests : IAsyncLifetime
{
    private const string Installer = "NORU-GAME-HUB-0.9.1-instalador.exe";
    private readonly byte[] _payload = Encoding.UTF8.GetBytes("installer");
    private readonly ManualClock _clock = new();
    private TestDatabase _db = null!;
    private RoutedHandler _http = null!;
    private HttpClient _client = null!;
    private SettingsService _settings = null!;
    private string _sum = null!;
    private bool _offline;

    public async ValueTask InitializeAsync()
    {
        (_db, _) = await TestDatabase.CreateAsync();
        _settings = new SettingsService(_db.Factory, _db.Clock, NullLogger<SettingsService>.Instance);
        _sum = Convert.ToHexString(SHA256.HashData(_payload));
        _http = new RoutedHandler(r => _offline ? new(HttpStatusCode.ServiceUnavailable) : new(HttpStatusCode.OK)
        {
            Content = r.RequestUri!.AbsolutePath switch
            {
                "/latest" => new StringContent($$"""
                    {"tag_name":"v0.9.1","html_url":"https://gh.test/r","body":"x","assets":[
                    {"name":"{{Installer}}","browser_download_url":"https://gh.test/dl/i"},{"name":"SHA256SUMS.txt","browser_download_url":"https://gh.test/dl/s"}]}
                    """),
                "/dl/s" => new StringContent($"{_sum}  {Installer}"),
                _ => new ByteArrayContent(_payload),
            },
        });
        _client = new HttpClient(_http);
    }

    private UpdateService Service(string current = "0.9.0") => new(_client, _settings, _db.Paths, _clock,
        new UpdateSource("https://gh.test/latest", "https://gh.test/dl/"), new Version(current), NullLogger<UpdateService>.Instance);

    private string Folder => Path.Combine(_db.Root, "updates");

    [Fact]
    public async Task A_known_newer_version_is_offered_again_on_the_next_start()
    {
        (await Service().CheckAsync()).Update!.VersionText.ShouldBe("0.9.1");
        (await Service().CheckAsync()).Outcome.ShouldBe(UpdateCheckOutcome.Available);
    }

    [Fact]
    public async Task Up_to_date_asks_at_most_once_a_day_unless_the_user_asks()
    {
        var service = Service("0.9.1");
        (await service.CheckAsync()).Outcome.ShouldBe(UpdateCheckOutcome.UpToDate);
        (await service.CheckAsync()).Outcome.ShouldBe(UpdateCheckOutcome.Skipped);
        _http.Count("/latest").ShouldBe(1);
        (await service.CheckAsync(force: true)).Outcome.ShouldBe(UpdateCheckOutcome.UpToDate);
        _clock.Advance(TimeSpan.FromHours(25));
        (await service.CheckAsync()).Outcome.ShouldBe(UpdateCheckOutcome.UpToDate);
        _http.Count("/latest").ShouldBe(3);
    }

    [Fact]
    public async Task Turned_off_never_contacts_github_by_itself()
    {
        await _settings.SetAsync(SettingKeys.Updates, new UpdateSettings { Notify = false });
        (await Service().CheckAsync()).Outcome.ShouldBe(UpdateCheckOutcome.Skipped);
        _http.Urls.ShouldBeEmpty();
        (await Service().CheckAsync(force: true)).Outcome.ShouldBe(UpdateCheckOutcome.Available);
        (await _settings.GetAsync<UpdateSettings>(SettingKeys.Updates)).Notify.ShouldBeFalse();
    }

    [Fact]
    public async Task Offline_is_not_an_error_and_is_tried_again()
    {
        _offline = true;
        (await Service().CheckAsync()).Outcome.ShouldBe(UpdateCheckOutcome.Failed);
        _offline = false;
        (await Service().CheckAsync()).Outcome.ShouldBe(UpdateCheckOutcome.Available);
    }

    [Fact]
    public async Task Download_is_verified_and_old_installers_are_removed()
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "NORU-GAME-HUB-0.8.9-instalador.exe"), "old");
        await File.WriteAllTextAsync(Path.Combine(Folder, "other.txt"), "keep");
        var update = (await Service().CheckAsync()).Update!;

        var path = await Service().DownloadInstallerAsync(update);

        (await File.ReadAllBytesAsync(path)).ShouldBe(_payload);
        Directory.GetFiles(Folder).Select(Path.GetFileName).ShouldBe([Installer, "other.txt"], ignoreOrder: true);
        await Service().DownloadInstallerAsync(update);
        _http.Count("/dl/i").ShouldBe(1); // already here and verified
    }

    [Fact]
    public async Task A_file_that_does_not_match_the_checksum_is_discarded()
    {
        var update = (await Service().CheckAsync()).Update!;
        _sum = new string('0', 64);
        await Should.ThrowAsync<UpdateVerificationException>(() => Service().DownloadInstallerAsync(update));
        Directory.GetFiles(Folder).ShouldBeEmpty();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        _http.Dispose();
        await _db.DisposeAsync();
    }
}
