using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Launcher;
using Noru.Launcher.Platform;
using Noru.Launcher.Sessions;
using Noru.Settings;
using Shouldly;
using Xunit;

namespace Noru.IntegrationTests;

internal sealed class ManualClock : IClock
{
    private DateTimeOffset _now = new(2026, 12, 20, 20, 0, 0, TimeSpan.Zero);
    private readonly Lock _lock = new();
    public DateTimeOffset UtcNow { get { lock (_lock) return _now; } }
    public void Advance(TimeSpan by) { lock (_lock) _now += by; }
}

internal sealed class FakeLauncher : IProcessLauncher
{
    public List<LaunchPlan> Started { get; } = [];
    public int? Pid { get; set; }
    public Exception? Throw { get; set; }
    public int? Start(LaunchPlan plan)
    {
        if (Throw is not null) throw Throw;
        Started.Add(plan);
        return Pid;
    }
}

internal sealed class FakeInspector : IProcessInspector
{
    private readonly Lock _lock = new();
    private readonly List<RunningProcess> _list = [];
    public List<int> Fronted { get; } = [];
    public void Set(params RunningProcess[] processes) { lock (_lock) { _list.Clear(); _list.AddRange(processes); } }
    private int _snapshots;
    /// <summary>How many times the tracker looked at the process list (tests wait on it instead of fixed delays).</summary>
    public int Snapshots => Volatile.Read(ref _snapshots);
    public IReadOnlyList<RunningProcess> Snapshot() { Interlocked.Increment(ref _snapshots); lock (_lock) return [.. _list]; }
    public bool BringToFront(IEnumerable<int> pids) { Fronted.AddRange(pids); return true; }
}

internal sealed class FakeSteamProgress : ISteamLaunchProgress
{
    public SteamLaunchState State { get; set; }
    public SteamLaunchState Read(int appId, DateTimeOffset since) => State;
}

internal sealed class FakeSteamSignal : ISteamRunningSignal
{
    public int? Value { get; set; }
    public int? RunningAppId() => Value;
}

public sealed class GameSessionTrackerTests : IAsyncDisposable
{
    private const string SteamDir = @"D:\SteamLibrary\steamapps\common\Stardew Valley";
    private TestDatabase _db = null!;
    private readonly ManualClock _clock = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeInspector _inspector = new();
    private readonly FakeSteamSignal _steam = new();
    private readonly FakeSteamProgress _progress = new();
    private GameSessionTracker _tracker = null!;
    private readonly List<ActiveSession> _events = [];

    private async Task InitAsync()
    {
        (_db, _) = await TestDatabase.CreateAsync();
        var settings = new SettingsService(_db.Factory, _db.Clock, NullLogger<SettingsService>.Instance);
        await settings.SetAsync(SettingKeys.Launcher, new LauncherSettings { StartTimeoutSeconds = 60, ExitGraceSeconds = 10 });
        _tracker = new GameSessionTracker(_db.Factory, _launcher, _inspector, _steam, settings, _clock,
            NullLogger<GameSessionTracker>.Instance, new TrackerOptions(TimeSpan.FromMilliseconds(15), TimeSpan.FromSeconds(30)), _progress);
        _tracker.SessionChanged += (_, e) => { lock (_events) _events.Add(e); };
    }

    private async Task<Guid> AddGameAsync(string platform, string externalId, string? installPath, string? uri = null, string? exe = null,
        InstallationStatus status = InstallationStatus.Present, bool needsConfirmation = false)
    {
        await using var ctx = await _db.Factory.CreateDbContextAsync();
        var p = await ctx.Platforms.FirstAsync(x => x.Key == platform);
        var game = new Game { Title = "Jogo " + externalId, AddedAt = _clock.UtcNow, UpdatedAt = _clock.UtcNow, NeedsConfirmation = needsConfirmation };
        game.Installations.Add(new GameInstallation
        {
            ExternalId = externalId, PlatformId = p.Id, InstallPath = installPath, LaunchUri = uri, ExecutablePath = exe, Status = status,
        });
        ctx.Games.Add(game);
        await ctx.SaveChangesAsync();
        return game.Id;
    }

    private static async Task WaitUntil(Func<bool> condition, string what)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(10);
        condition().ShouldBeTrue($"timed out waiting: {what}");
    }

    /// <summary>Waits until the tracker has polled at least twice more, so the current process list and clock were seen.</summary>
    private async Task PolledAsync()
    {
        var target = _inspector.Snapshots + 2;
        await WaitUntil(() => _inspector.Snapshots >= target, "tracker poll");
    }

    private bool HasEvent(SessionPhase phase) { lock (_events) return _events.Any(e => e.Phase == phase); }

    private async Task<(Game Game, List<PlaySession> Sessions)> LoadAsync(Guid id)
    {
        await using var ctx = await _db.Factory.CreateDbContextAsync();
        return (await ctx.Games.AsNoTracking().FirstAsync(g => g.Id == id), await ctx.PlaySessions.AsNoTracking().Where(s => s.GameId == id).ToListAsync());
    }

    private static RunningProcess Game(int pid = 100) => new(pid, "Stardew Valley", SteamDir + @"\Stardew Valley.exe");

    [Fact]
    public async Task Counts_only_time_the_game_process_was_seen()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");

        var result = await _tracker.LaunchAsync(id);
        result.Outcome.ShouldBe(LaunchOutcome.Started);
        _launcher.Started.Single().Kind.ShouldBe(LaunchKind.Uri);
        _tracker.IsActive(id).ShouldBeTrue();

        _clock.Advance(TimeSpan.FromSeconds(20)); // Steam starting: not counted
        _inspector.Set(Game());
        await WaitUntil(() => HasEvent(SessionPhase.Running), "detected");
        (await LoadAsync(id)).Game.LastPlayedAt.ShouldNotBeNull();

        _clock.Advance(TimeSpan.FromSeconds(125));
        await PolledAsync();                  // seen at +125 s
        _inspector.Set();                           // game closed
        await PolledAsync();
        _clock.Advance(TimeSpan.FromSeconds(11));   // grace elapsed
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "ended");

        var (game, sessions) = await LoadAsync(id);
        var s = sessions.Single();
        s.EndReason.ShouldBe(SessionEndReason.Exited);
        s.DurationSeconds.ShouldBe(125);
        game.PlaytimeSeconds.ShouldBe(125);
        game.PlayCount.ShouldBe(1);
        _tracker.IsActive(id).ShouldBeFalse();
    }

    [Fact]
    public async Task Short_gap_within_grace_keeps_one_session()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        await _tracker.LaunchAsync(id);
        _inspector.Set(Game(1));
        await WaitUntil(() => HasEvent(SessionPhase.Running), "detected");

        _inspector.Set();                          // launcher restarts the game (e.g. after an update)
        await PolledAsync();
        _clock.Advance(TimeSpan.FromSeconds(5));
        await PolledAsync();
        _inspector.Set(Game(2));
        await PolledAsync();
        _clock.Advance(TimeSpan.FromSeconds(30));
        await PolledAsync();
        _inspector.Set();
        await PolledAsync();
        _clock.Advance(TimeSpan.FromSeconds(11));
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "ended");

        var (game, sessions) = await LoadAsync(id);
        sessions.Count.ShouldBe(1);
        game.PlaytimeSeconds.ShouldBe(35);
    }

    [Fact]
    public async Task Never_detected_records_no_time()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        await _tracker.LaunchAsync(id);
        _clock.Advance(TimeSpan.FromSeconds(61));
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "timeout");

        var (game, sessions) = await LoadAsync(id);
        sessions.Single().EndReason.ShouldBe(SessionEndReason.NotDetected);
        sessions.Single().DurationSeconds.ShouldBe(0);
        game.PlaytimeSeconds.ShouldBe(0);
        game.PlayCount.ShouldBe(0);
        game.LastPlayedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Steam_running_flag_counts_as_running()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        await _tracker.LaunchAsync(id);
        _steam.Value = 413150;
        await WaitUntil(() => HasEvent(SessionPhase.Running), "detected by Steam flag");
    }

    [Fact]
    public async Task Already_running_game_is_followed_not_started_again()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        _inspector.Set(Game());
        (await _tracker.IsRunningUntrackedAsync(id)).ShouldBeTrue();
        var result = await _tracker.LaunchAsync(id);
        result.Outcome.ShouldBe(LaunchOutcome.Started);
        result.Message.ShouldContain("já estava aberto");
        _launcher.Started.ShouldBeEmpty();
        HasEvent(SessionPhase.Running).ShouldBeTrue(); // "Rodando" at once, no "Iniciando…"
        (await _tracker.IsRunningUntrackedAsync(id)).ShouldBeFalse();
        _tracker.BringToFront(id).ShouldBeTrue();
        _inspector.Fronted.ShouldBe([100]);

        _clock.Advance(TimeSpan.FromSeconds(40));
        await PolledAsync();
        _inspector.Set();
        await PolledAsync();
        _clock.Advance(TimeSpan.FromSeconds(11));
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "ended");
        (await LoadAsync(id)).Sessions.Single().DurationSeconds.ShouldBe(40);
    }

    [Fact]
    public async Task Riot_client_left_open_after_closing_the_game_does_not_count()
    {
        await InitAsync();
        var id = await AddGameAsync("riot", "league_of_legends.live", @"C:\Riot Games\League of Legends",
            exe: @"C:\Riot Games\Riot Client\RiotClientServices.exe");
        _launcher.Pid = 4;
        var riotClient = new RunningProcess(4, "RiotClientServices", @"C:\Riot Games\Riot Client\RiotClientServices.exe");
        await _tracker.LaunchAsync(id);

        _inspector.Set(riotClient);
        _clock.Advance(TimeSpan.FromMinutes(5));     // login in the Riot Client: longer than the normal 3 min timeout
        await PolledAsync();
        HasEvent(SessionPhase.Ended).ShouldBeFalse();

        _inspector.Set(riotClient,
            new RunningProcess(9, "LeagueClient", @"C:\Riot Games\League of Legends\LeagueClient.exe"),
            new RunningProcess(10, "League of Legends", @"C:\Riot Games\League of Legends\Game\League of Legends.exe"));
        await WaitUntil(() => HasEvent(SessionPhase.Running), "detected");
        _clock.Advance(TimeSpan.FromSeconds(600));
        await PolledAsync();

        // Game and League client closed; Riot Client and League's crash handler stay open.
        _inspector.Set(riotClient, new RunningProcess(11, "LeagueCrashHandler64", @"C:\Riot Games\League of Legends\LeagueCrashHandler64.exe"));
        await PolledAsync();
        _clock.Advance(TimeSpan.FromSeconds(16));
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "ended with the Riot Client still open");
        var (game, sessions) = await LoadAsync(id);
        sessions.Single().DurationSeconds.ShouldBe(600);
        game.PlaytimeSeconds.ShouldBe(600);
    }

    [Fact]
    public async Task Second_launch_while_tracking_is_blocked()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        (await _tracker.LaunchAsync(id)).Outcome.ShouldBe(LaunchOutcome.Started);
        (await _tracker.LaunchAsync(id)).Outcome.ShouldBe(LaunchOutcome.AlreadyRunning);
        _launcher.Started.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Asking_again_retries_a_launch_whose_game_never_appeared()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        await _tracker.LaunchAsync(id);
        _progress.State = SteamLaunchState.WaitingEula;
        await WaitUntil(() => _tracker.Active.Any(a => a.Steam == SteamLaunchState.WaitingEula), "Steam is waiting for the player");
        _tracker.Active.Single().Phase.ShouldBe(SessionPhase.Starting);

        _clock.Advance(TimeSpan.FromSeconds(11));
        (await _tracker.LaunchAsync(id)).Outcome.ShouldBe(LaunchOutcome.Started);
        _launcher.Started.Count.ShouldBe(2);
        _inspector.Set(Game());
        await WaitUntil(() => _tracker.Active.Any(a => a.Phase == SessionPhase.Running), "second launch detected");

        var (game, sessions) = await LoadAsync(id);
        sessions.Count(s => s.EndReason == SessionEndReason.NotDetected).ShouldBe(1);
        sessions.Count(s => s.EndReason == SessionEndReason.Running).ShouldBe(1);
        game.PlayCount.ShouldBe(0); // the failed attempt does not count
        _clock.Advance(TimeSpan.FromSeconds(11));
        (await _tracker.LaunchAsync(id)).Outcome.ShouldBe(LaunchOutcome.AlreadyRunning); // an open game is never started twice
        _launcher.Started.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Stop_waiting_ends_only_a_launch_that_did_not_open()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        await _tracker.LaunchAsync(id);
        (await _tracker.StopWaitingAsync(id)).ShouldBeTrue();
        _tracker.Active.ShouldBeEmpty();
        (await LoadAsync(id)).Sessions.Single().EndReason.ShouldBe(SessionEndReason.NotDetected);

        _inspector.Set(Game());
        await _tracker.LaunchAsync(id);
        (await _tracker.StopWaitingAsync(id)).ShouldBeFalse();
        _tracker.IsActive(id).ShouldBeTrue();
    }

    [Fact]
    public async Task Steam_failure_ends_the_launch_at_once()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        _progress.State = SteamLaunchState.Failed;
        await _tracker.LaunchAsync(id);
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "ended without waiting for the timeout");
        lock (_events) _events.Last().NotDetectedText.ShouldContain("Steam não conseguiu");
    }

    [Fact]
    public async Task Launcher_process_outside_the_game_folder_is_not_the_game()
    {
        await InitAsync();
        var id = await AddGameAsync("riot", "league_of_legends.live", @"C:\Riot Games\League of Legends",
            exe: @"C:\Riot Games\Riot Client\RiotClientServices.exe");
        _launcher.Pid = 4;
        await _tracker.LaunchAsync(id);
        _inspector.Set(new RunningProcess(4, "RiotClientServices", @"C:\Riot Games\Riot Client\RiotClientServices.exe"));
        await PolledAsync();
        HasEvent(SessionPhase.Running).ShouldBeFalse();
        _inspector.Set(new RunningProcess(9, "LeagueClient", @"C:\Riot Games\League of Legends\LeagueClient.exe"));
        await WaitUntil(() => HasEvent(SessionPhase.Running), "game client detected");
    }

    [Fact]
    public async Task Store_launch_helper_alone_is_not_the_game()
    {
        await InitAsync();
        var folder = Path.Combine(_db.Root, "XboxGames", "Minecraft Launcher", "Content");
        Directory.CreateDirectory(folder);
        var id = await AddGameAsync("xbox", "Microsoft.4297127D64EC6_8wekyb3d8bbwe", folder,
            uri: @"shell:AppsFolder\Microsoft.4297127D64EC6_8wekyb3d8bbwe!Minecraft");
        _launcher.Pid = 50;
        await _tracker.LaunchAsync(id);
        _launcher.Started.Single().Kind.ShouldBe(LaunchKind.PackagedApp);
        // Windows reports the helper both under WindowsApps and (GDK) under the game's own Content folder.
        _inspector.Set(new RunningProcess(50, "gamelaunchhelper", @"C:\Program Files\WindowsApps\Microsoft.4297127D64EC6_2.6.2.0_x64__8wekyb3d8bbwe\GameLaunchHelper.exe"),
            new RunningProcess(52, "gamelaunchhelper", Path.Combine(folder, "gamelaunchhelper.exe")));
        await PolledAsync();
        HasEvent(SessionPhase.Running).ShouldBeFalse();
        _inspector.Set(new RunningProcess(51, "Minecraft", Path.Combine(folder, "Minecraft.exe")));
        await WaitUntil(() => HasEvent(SessionPhase.Running), "real launcher detected");
    }

    [Fact]
    public async Task Closing_NORU_records_time_so_far_and_crash_recovery_counts_checkpoint()
    {
        await InitAsync();
        var id = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        await _tracker.LaunchAsync(id);
        _inspector.Set(Game());
        await WaitUntil(() => HasEvent(SessionPhase.Running), "detected");
        _clock.Advance(TimeSpan.FromSeconds(90));
        await _tracker.StopAllAsync();

        var (game, sessions) = await LoadAsync(id);
        sessions.Single().EndReason.ShouldBe(SessionEndReason.AppClosed);
        game.PlaytimeSeconds.ShouldBe(90);

        // A session left "running" by a crash, with a 300 s checkpoint.
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            ctx.PlaySessions.Add(new PlaySession { GameId = id, StartedAt = _clock.UtcNow, DurationSeconds = 300, EndReason = SessionEndReason.Running });
            await ctx.SaveChangesAsync();
        }
        (await _tracker.RecoverInterruptedSessionsAsync()).ShouldBe(1);
        var after = await LoadAsync(id);
        after.Game.PlaytimeSeconds.ShouldBe(390);
        after.Sessions.ShouldAllBe(s => s.EndReason != SessionEndReason.Running);
    }

    [Fact]
    public async Task Refuses_missing_unconfirmed_and_failed_launches()
    {
        await InitAsync();
        var missing = await AddGameAsync("steam", "1", SteamDir, uri: "steam://rungameid/1", status: InstallationStatus.Missing);
        var unconfirmed = await AddGameAsync("manual", "exe:x", @"C:\G", exe: @"C:\G\g.exe", needsConfirmation: true);
        var broken = await AddGameAsync("manual", "exe:y", @"C:\H", exe: @"C:\H\h.exe");

        (await _tracker.LaunchAsync(missing)).Outcome.ShouldBe(LaunchOutcome.Failed);
        (await _tracker.LaunchAsync(unconfirmed)).Outcome.ShouldBe(LaunchOutcome.Failed);
        _launcher.Throw = new FileNotFoundException("x");
        var r = await _tracker.LaunchAsync(broken);
        r.Outcome.ShouldBe(LaunchOutcome.Failed);
        _launcher.Throw = new System.ComponentModel.Win32Exception(1223);
        (await _tracker.LaunchAsync(broken)).Message.ShouldContain("cancelada");
        (await LoadAsync(broken)).Sessions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Behind_a_launcher_only_the_game_counts()
    {
        await InitAsync();
        const string dir = @"C:\Jogos\Silver";
        const string launcherExe = dir + @"\launcher.exe", gameExe = dir + @"\Game\Silver.exe";
        var id = await AddGameAsync("manual", "exe:silver", dir, exe: launcherExe);
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
            await ctx.GameInstallations.Where(i => i.GameId == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.GameExecutablePath, gameExe));
        var launcher = new RunningProcess(10, "launcher", launcherExe);
        var game = new RunningProcess(11, "Silver", gameExe);
        _launcher.Pid = 10;
        _inspector.Set(launcher); // already in the tray: must still be asked to open

        (await _tracker.LaunchAsync(id)).Outcome.ShouldBe(LaunchOutcome.Started);
        _launcher.Started.Single().Target.ShouldBe(launcherExe);
        _clock.Advance(TimeSpan.FromMinutes(30)); // updating the game: still waiting, nothing counted
        await PolledAsync();
        _tracker.Active.Single().Phase.ShouldBe(SessionPhase.Starting);

        _inspector.Set(launcher, game);
        await WaitUntil(() => HasEvent(SessionPhase.Running), "running");
        _clock.Advance(TimeSpan.FromMinutes(5));
        await PolledAsync();
        _inspector.Set(launcher); // game closed, launcher stays open
        await PolledAsync();
        _clock.Advance(TimeSpan.FromMinutes(20));
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "ended");
        (await LoadAsync(id)).Game.PlaytimeSeconds.ShouldBe(300);
    }

    [Fact]
    public async Task Launcher_closed_without_playing_stops_waiting()
    {
        await InitAsync();
        const string dir = @"C:\Jogos\Silver";
        var id = await AddGameAsync("manual", "exe:silver", dir, exe: dir + @"\launcher.exe");
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
            await ctx.GameInstallations.Where(i => i.GameId == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.GameExecutablePath, @"E:\Silver\Silver.exe"));
        await _tracker.LaunchAsync(id);
        _clock.Advance(TimeSpan.FromMinutes(11));
        await WaitUntil(() => HasEvent(SessionPhase.Ended), "ended");
        (await LoadAsync(id)).Game.PlaytimeSeconds.ShouldBe(0);
    }

    [Fact]
    public async Task Launch_options_are_saved_and_preserved_for_executables_only()
    {
        await InitAsync();
        var exeGame = await AddGameAsync("manual", "exe:z", _db.Root, exe: Path.Combine(_db.Root, "g.exe"));
        var uriGame = await AddGameAsync("steam", "413150", SteamDir, uri: "steam://rungameid/413150");
        var service = new LaunchOptionsService(_db.Factory, _clock, NullLogger<LaunchOptionsService>.Instance);

        await using var ctx = await _db.Factory.CreateDbContextAsync();
        var exeInst = await ctx.GameInstallations.FirstAsync(i => i.GameId == exeGame);
        var uriInst = await ctx.GameInstallations.FirstAsync(i => i.GameId == uriGame);

        (await service.UpdateAsync(exeInst.Id, " -windowed ", _db.Root, true)).ShouldBeNull();
        (await service.UpdateAsync(exeInst.Id, null, Path.Combine(_db.Root, "nao-existe"), false)).ShouldNotBeNull();
        (await service.UpdateAsync(uriInst.Id, "-x", null, false)).ShouldNotBeNull();
        (await service.UpdateAsync(exeInst.Id, null, null, false, Path.Combine(_db.Root, "nao-existe.exe"))).ShouldNotBeNull();
        var game = Path.Combine(_db.Root, "jogo.exe");
        await File.WriteAllTextAsync(game, "x");
        (await service.UpdateAsync(exeInst.Id, " -windowed ", _db.Root, true, game)).ShouldBeNull();

        await using var check = await _db.Factory.CreateDbContextAsync();
        var saved = await check.GameInstallations.AsNoTracking().FirstAsync(i => i.Id == exeInst.Id);
        saved.Arguments.ShouldBe("-windowed");
        saved.RunAsAdmin.ShouldBeTrue();
        saved.GameExecutablePath.ShouldBe(game);
        saved.UserEdited.ShouldBeTrue();
    }

    public async ValueTask DisposeAsync()
    {
        if (_tracker is not null) await _tracker.DisposeAsync();
        if (_db is not null) await _db.DisposeAsync();
    }
}
