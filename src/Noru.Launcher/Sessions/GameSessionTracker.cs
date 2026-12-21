using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Database;
using Noru.Launcher.Platform;
using Noru.Settings;

namespace Noru.Launcher.Sessions;

public enum LaunchOutcome { Started, AlreadyRunning, Failed }

public sealed record LaunchResult(LaunchOutcome Outcome, string Message, long? SessionId = null);

public enum SessionPhase { Starting, Running, Ended }

/// <summary>Snapshot of a session NORU is tracking (for the UI).</summary>
public sealed record ActiveSession(long SessionId, Guid GameId, string Title, SessionPhase Phase, DateTimeOffset LaunchedAt,
    DateTimeOffset? DetectedAt, SessionEndReason? EndReason = null, long DurationSeconds = 0, SteamLaunchState Steam = SteamLaunchState.None)
{
    /// <summary>Why the game is not open yet (Starting).</summary>
    public string StartingText => Steam switch
    {
        SteamLaunchState.WaitingEula => "A Steam está esperando você aceitar o contrato do jogo. Responda na janela da Steam.",
        SteamLaunchState.WaitingOption => "A Steam está perguntando como abrir o jogo. Escolha uma opção na janela da Steam.",
        SteamLaunchState.WaitingUser => "A Steam está esperando uma resposta sua. Veja a janela da Steam.",
        _ => "Iniciando… aguardando o jogo abrir.",
    };

    /// <summary>Why a launch ended without the game appearing (NotDetected).</summary>
    public string NotDetectedText => Steam switch
    {
        SteamLaunchState.Failed => "A Steam não conseguiu abrir o jogo. Veja o aviso na Steam e tente de novo.",
        SteamLaunchState.WaitingEula => "O jogo não abriu: a Steam ficou esperando a resposta ao contrato. Se você já aceitou, clique em Jogar de novo.",
        SteamLaunchState.WaitingOption or SteamLaunchState.WaitingUser => "O jogo não abriu: a Steam ficou esperando uma resposta sua. Clique em Jogar para tentar de novo.",
        _ => "O jogo não abriu; nenhum tempo foi contado. Clique em Jogar para tentar de novo.",
    };
}

public sealed record TrackerOptions(TimeSpan PollInterval, TimeSpan CheckpointInterval)
{
    public static TrackerOptions Default { get; } = new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30));
}

/// <summary>
/// Starts games and measures real play time. The launched process is not assumed to be the game: a session starts when
/// a process inside the installation folder (or Steam's own "running" flag) appears, and ends after a grace period
/// without any. Nothing seen before the timeout → "não detectado" with no invented time. NORU never closes games.
/// </summary>
public sealed class GameSessionTracker(
    IDbContextFactory<NoruDbContext> factory,
    IProcessLauncher launcher,
    IProcessInspector inspector,
    ISteamRunningSignal steam,
    ISettingsService settings,
    IClock clock,
    ILogger<GameSessionTracker> logger,
    TrackerOptions? options = null,
    ISteamLaunchProgress? steamProgress = null) : IAsyncDisposable
{
    private readonly TrackerOptions _options = options ?? TrackerOptions.Default;
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Tracked> _active = [];
    private readonly Dictionary<Guid, (string? InstallPath, int? SteamAppId, GameBehindLauncher? Behind)> _known = [];
    private readonly CancellationTokenSource _stop = new();

    /// <summary>The executable NORU starts is a launcher; only the game it opens counts.</summary>
    private sealed record GameBehindLauncher(string GameExe, string? LauncherExe);

    private static GameBehindLauncher? BehindLauncher(GameInstallation i) => i.GameExecutablePath is { } exe ? new(exe, i.ExecutablePath) : null;

    private sealed class Tracked
    {
        public GameBehindLauncher? Behind { get; init; }
        public required long SessionId { get; init; }
        public required Guid GameId { get; init; }
        public required string Title { get; init; }
        public required string? InstallPath { get; init; }
        public required int? SteamAppId { get; init; }
        public required int? LaunchedPid { get; init; }
        public required bool TrustLaunchedPid { get; init; }
        public required DateTimeOffset LaunchedAt { get; init; }
        /// <summary>Launchers that ask for login first (Riot, Battle.net, EA, Ubisoft, Epic) get more time to open the game.</summary>
        public bool SlowStart { get; init; }
        public DateTimeOffset? DetectedAt { get; set; }
        public DateTimeOffset LastSeen { get; set; }
        public List<int> Pids { get; set; } = [];
        public Task? Monitor { get; set; }
        public bool Finalized { get; set; }
        public SteamLaunchState Steam { get; set; }

        public ActiveSession ToSnapshot(SessionPhase phase, SessionEndReason? reason = null, long duration = 0) =>
            new(SessionId, GameId, Title, phase, LaunchedAt, DetectedAt, reason, duration, Steam);
    }

    /// <summary>Raised on a background thread whenever a session starts, is detected or ends.</summary>
    public event EventHandler<ActiveSession>? SessionChanged;

    public IReadOnlyList<ActiveSession> Active
    {
        get
        {
            lock (_lock)
                return _active.Values.Select(t => t.ToSnapshot(t.DetectedAt is null ? SessionPhase.Starting : SessionPhase.Running)).ToList();
        }
    }

    public bool IsActive(Guid gameId)
    {
        lock (_lock) return _active.ContainsKey(gameId);
    }

    public async Task<LaunchResult> LaunchAsync(Guid gameId, PlayMode mode = PlayMode.Local, CancellationToken ct = default)
    {
        if (!await MakeRoomForRetryAsync(gameId))
            return new LaunchResult(LaunchOutcome.AlreadyRunning, Active.Any(a => a.GameId == gameId && a.Phase == SessionPhase.Starting)
                ? "O jogo já está iniciando." : "O jogo já foi iniciado pelo NORU.");

        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.AsNoTracking().Include(g => g.Installations).ThenInclude(i => i.Platform)
            .AsSplitQuery().FirstOrDefaultAsync(g => g.Id == gameId, ct);
        if (game is null) return Fail("Jogo não encontrado.");
        if (game.NeedsConfirmation) return Fail("Confirme que este item é um jogo antes de iniciá-lo.");

        var inst = game.Installations.OrderBy(i => i.Status == InstallationStatus.Present ? 0 : 1).ThenByDescending(i => i.Confidence).FirstOrDefault();
        if (inst is null) return Fail("Este jogo não tem instalação registrada.");
        var emulated = inst.Platform?.Key == "emulated";
        if (inst.Status == InstallationStatus.Missing)
            return Fail(emulated
                ? "O arquivo do jogo ou o emulador não foi encontrado. Confira a pasta de ROMs e o emulador na página Emuladores."
                : "A instalação não foi encontrada na última varredura. Reinstale pelo launcher original ou use \"Corrigir caminho…\".");
        if (emulated && inst.ExecutablePath is null)
            return Fail("Nenhum emulador configurado para este console. Adicione um na página Emuladores.");

        var plan = LaunchPlanner.Create(inst.LaunchUri, inst.ExecutablePath, inst.Arguments, inst.WorkingDirectory, inst.RunAsAdmin, out var error);
        if (plan is null) return Fail(error!);

        int? steamAppId = inst.Platform?.Key == "steam" && int.TryParse(inst.ExternalId, out var appId) ? appId : null;
        var behind = BehindLauncher(inst);
        lock (_lock) _known[gameId] = (inst.InstallPath, steamAppId, behind);

        // Already running (started outside NORU or before NORU opened)? Never start a duplicate: follow the open game
        // and count from now. An emulator that is already open may be running another game, so that one is refused.
        var alreadyRunning = IsRunningNow(inst.InstallPath, null, false, behind).Count > 0 || (steamAppId is { } sid && steam.RunningAppId() == sid);
        if (alreadyRunning && emulated)
            return new LaunchResult(LaunchOutcome.AlreadyRunning, "O emulador já está aberto. Feche-o antes de iniciar outro jogo.");

        int? pid = null;
        try
        {
            if (!alreadyRunning) pid = launcher.Start(plan);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return Fail("Inicialização cancelada (a permissão de administrador foi negada).");
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Launch failed for game {GameId} ({Kind})", gameId, plan.Kind);
            return Fail(plan.Kind == LaunchKind.Uri
                ? "O Windows não conseguiu abrir o launcher deste jogo. Verifique se ele está instalado."
                : "Não foi possível iniciar o jogo: " + ex.Message);
        }

        var now = clock.UtcNow;
        var session = new PlaySession { GameId = gameId, InstallationId = inst.Id, StartedAt = now, Mode = mode, EndReason = SessionEndReason.Running };
        db.PlaySessions.Add(session);
        await db.SaveChangesAsync(ct);

        // The process we started is only trusted as "the game" when it lives in the game folder. Store/Xbox activation
        // returns a helper (GameLaunchHelper.exe in WindowsApps) that can sit idle without the game ever opening, so for
        // packaged apps with a known folder only processes inside that folder count.
        var hasFolder = inst.InstallPath is { } dir && Directory.Exists(dir);
        var trustPid = (plan.Kind == LaunchKind.PackagedApp && !hasFolder) ||
                       (plan.Kind == LaunchKind.Executable && PathNormalizer.IsSameOrInside(plan.Target, inst.InstallPath));
        var tracked = new Tracked
        {
            SessionId = session.Id, GameId = gameId, Title = game.Title, InstallPath = inst.InstallPath, SteamAppId = steamAppId, Behind = behind,
            LaunchedPid = pid, TrustLaunchedPid = trustPid, LaunchedAt = now,
            SlowStart = inst.Platform?.Key is "riot" or "battlenet" or "ea" or "ubisoft" or "epic" || behind is not null,
        };
        if (alreadyRunning)
        {
            // Seen right now: the session is "Rodando" at once and counts from this moment.
            tracked.DetectedAt = now;
            tracked.LastSeen = now;
            tracked.Pids = IsRunningNow(inst.InstallPath, null, false, behind).Select(p => p.Pid).ToList();
            await MarkDetectedAsync(tracked, ct);
        }
        lock (_lock) _active[gameId] = tracked;
        if (alreadyRunning) logger.LogInformation("Game {GameId} was already open; following it in session {SessionId}", gameId, session.Id);
        else logger.LogInformation("Launched {GameId} via {Kind} (pid {Pid}); session {SessionId}", gameId, plan.Kind, pid, session.Id);
        Raise(tracked.ToSnapshot(alreadyRunning ? SessionPhase.Running : SessionPhase.Starting));
        tracked.Monitor = Task.Run(() => MonitorAsync(tracked), CancellationToken.None); // outlives the caller

        if (alreadyRunning)
            return new LaunchResult(LaunchOutcome.Started, "O jogo já estava aberto. O NORU passou a contar o tempo a partir de agora.", session.Id);
        var via = plan.Kind switch
        {
            LaunchKind.Uri => "pelo launcher oficial",
            LaunchKind.PackagedApp => "pela Microsoft Store/Xbox",
            _ when emulated => "pelo emulador",
            _ => plan.RunAsAdmin ? "como administrador" : "pelo executável",
        };
        return new LaunchResult(LaunchOutcome.Started, $"Iniciando {via}… aguardando o jogo abrir.", session.Id);
    }

    /// <summary>A second click this long after a launch that produced nothing asks the launcher again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(10);

    /// <summary>
    /// True when the game can be launched: nothing tracked, or a launch that is still waiting, is old enough and has no
    /// process of its own alive (so asking again cannot open the game twice).
    /// </summary>
    private async Task<bool> MakeRoomForRetryAsync(Guid gameId)
    {
        Tracked? t;
        lock (_lock)
        {
            if (!_active.TryGetValue(gameId, out t)) return true;
            if (t.DetectedAt is not null || clock.UtcNow - t.LaunchedAt < RetryAfter) return false;
        }
        // Behind a launcher, asking again only brings the launcher back: the game itself is not running yet.
        if (t.Behind is null && t.LaunchedPid is { } pid && inspector.Snapshot().Any(p => p.Pid == pid)) return false;
        return await FinalizeAsync(t, SessionEndReason.NotDetected, 0, CancellationToken.None, onlyIfStarting: true, notify: false);
    }

    /// <summary>"Parar de esperar": gives up on a launch whose game has not appeared. Closes nothing.</summary>
    public async Task<bool> StopWaitingAsync(Guid gameId)
    {
        Tracked? t;
        lock (_lock) { if (!_active.TryGetValue(gameId, out t)) return false; }
        return await FinalizeAsync(t, SessionEndReason.NotDetected, 0, CancellationToken.None, onlyIfStarting: true);
    }

    /// <summary>Time a launcher that asks for login (Riot Client, Battle.net…) gets before the session becomes "não detectado".</summary>
    public static readonly TimeSpan SlowStartTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Longest wait for a game while its own launcher stays open.</summary>
    public static readonly TimeSpan LauncherOpenTimeout = TimeSpan.FromHours(2);

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    /// <summary>True when the game is open but NORU is not following it (started outside NORU or before it opened).</summary>
    public async Task<bool> IsRunningUntrackedAsync(Guid gameId, CancellationToken ct = default)
    {
        if (IsActive(gameId)) return false;
        await using var db = await factory.CreateDbContextAsync(ct);
        var inst = await db.GameInstallations.AsNoTracking().Include(i => i.Platform)
            .Where(i => i.GameId == gameId && i.Status != InstallationStatus.Missing).OrderByDescending(i => i.Confidence).FirstOrDefaultAsync(ct);
        if (inst is null || inst.Platform?.Key == "emulated") return false;
        int? steamAppId = inst.Platform?.Key == "steam" && int.TryParse(inst.ExternalId, out var appId) ? appId : null;
        var behind = BehindLauncher(inst);
        lock (_lock) _known[gameId] = (inst.InstallPath, steamAppId, behind);
        return IsRunningNow(inst.InstallPath, null, false, behind).Count > 0 || (steamAppId is { } sid && steam.RunningAppId() == sid);
    }

    /// <summary>"Voltar ao jogo": restores and focuses the game's window, if Windows allows it.</summary>
    public bool BringToFront(Guid gameId)
    {
        List<int> pids;
        lock (_lock)
        {
            if (_active.TryGetValue(gameId, out var t)) pids = [.. t.Pids];
            else if (_known.TryGetValue(gameId, out var k)) pids = IsRunningNow(k.InstallPath, null, false, k.Behind).Select(p => p.Pid).ToList();
            else return false;
        }
        return pids.Count > 0 && inspector.BringToFront(pids);
    }

    private List<RunningProcess> IsRunningNow(string? installPath, int? pid, bool trustPid, GameBehindLauncher? behind)
    {
        if (behind is not null) return [.. GameProcessMatcher.MatchGame(inspector.Snapshot(), behind.GameExe, behind.LauncherExe)];
        if (installPath is null && pid is null) return [];
        return [.. GameProcessMatcher.Match(inspector.Snapshot(), installPath, pid, trustPid)];
    }

    private async Task MonitorAsync(Tracked t)
    {
        var ct = _stop.Token;
        try
        {
            var cfg = await settings.GetAsync<LauncherSettings>(SettingKeys.Launcher, ct);
            var startTimeout = TimeSpan.FromSeconds(Math.Max(10, cfg.StartTimeoutSeconds));
            var grace = TimeSpan.FromSeconds(Math.Max(1, cfg.ExitGraceSeconds));
            var lastCheckpoint = clock.UtcNow;
            using var timer = new PeriodicTimer(_options.PollInterval);
            while (await timer.WaitForNextTickAsync(ct))
            {
                var matches = IsRunningNow(t.InstallPath, t.LaunchedPid, t.TrustLaunchedPid, t.Behind);
                var seen = matches.Count > 0 || (t.SteamAppId is { } sid && steam.RunningAppId() == sid);
                var now = clock.UtcNow;
                if (seen)
                {
                    bool first;
                    lock (_lock)
                    {
                        if (t.Finalized) return; // the user stopped waiting or asked again
                        t.Pids = matches.Select(m => m.Pid).ToList();
                        t.LastSeen = now;
                        first = t.DetectedAt is null;
                        if (first) t.DetectedAt = now;
                    }
                    if (first)
                    {
                        await MarkDetectedAsync(t, ct);
                        logger.LogInformation("Game {GameId} detected running: {Processes}{SteamFlag}", t.GameId,
                            string.Join(", ", matches.Select(m => $"{m.Name} ({m.Pid})")), matches.Count == 0 ? " [Steam RunningAppID]" : string.Empty);
                        Raise(t.ToSnapshot(SessionPhase.Running));
                    }
                    if (now - lastCheckpoint >= _options.CheckpointInterval)
                    {
                        lastCheckpoint = now;
                        await CheckpointAsync(t, (long)(now - t.DetectedAt!.Value).TotalSeconds, ct);
                    }
                }
                else if (t.DetectedAt is null)
                {
                    lock (_lock) { if (t.Finalized) return; }
                    if (t.SteamAppId is { } app && steamProgress is not null)
                    {
                        var state = steamProgress.Read(app, t.LaunchedAt);
                        if (state != t.Steam)
                        {
                            t.Steam = state;
                            logger.LogInformation("Steam launch state for {GameId}: {State}", t.GameId, state);
                            if (state == SteamLaunchState.Failed)
                            {
                                await FinalizeAsync(t, SessionEndReason.NotDetected, 0, CancellationToken.None);
                                return;
                            }
                            Raise(t.ToSnapshot(SessionPhase.Starting));
                        }
                    }
                    // The player may be updating the game: wait while the launcher is open.
                    if (t.Behind is not null && now - t.LaunchedAt < LauncherOpenTimeout && IsRunningNow(t.InstallPath, null, false, null).Count > 0) continue;
                    if (now - t.LaunchedAt >= (t.SlowStart ? Max(startTimeout, SlowStartTimeout) : startTimeout))
                    {
                        await FinalizeAsync(t, SessionEndReason.NotDetected, 0, CancellationToken.None);
                        return;
                    }
                }
                else if (now - t.LastSeen >= grace)
                {
                    await FinalizeAsync(t, SessionEndReason.Exited, (long)(t.LastSeen - t.DetectedAt.Value).TotalSeconds, CancellationToken.None);
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // NORU is closing: StopAllAsync finalizes the session.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Session monitor failed for {GameId}", t.GameId);
            await FinalizeAsync(t, SessionEndReason.AppClosed,
                t.DetectedAt is { } d ? (long)(t.LastSeen - d).TotalSeconds : 0, CancellationToken.None);
        }
    }

    private async Task MarkDetectedAsync(Tracked t, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Games.Where(g => g.Id == t.GameId).ExecuteUpdateAsync(s => s.SetProperty(g => g.LastPlayedAt, t.DetectedAt), ct);
    }

    private async Task CheckpointAsync(Tracked t, long seconds, CancellationToken ct)
    {
        // Partial duration survives a crash; RecoverInterruptedSessionsAsync turns it into play time on next start.
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.PlaySessions.Where(s => s.Id == t.SessionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.DurationSeconds, seconds), ct);
    }

    private async Task<bool> FinalizeAsync(Tracked t, SessionEndReason reason, long seconds, CancellationToken ct,
        bool onlyIfStarting = false, bool notify = true)
    {
        lock (_lock)
        {
            if (t.Finalized || (onlyIfStarting && t.DetectedAt is not null)) return false;
            t.Finalized = true;
            _active.Remove(t.GameId);
        }
        seconds = Math.Max(0, seconds);
        var end = clock.UtcNow;
        await using var db = await factory.CreateDbContextAsync(ct);
        var session = await db.PlaySessions.FirstAsync(s => s.Id == t.SessionId, ct);
        session.EndedAt = end;
        session.EndReason = reason;
        session.DurationSeconds = seconds;
        if (t.DetectedAt is not null)
        {
            var game = await db.Games.FirstAsync(g => g.Id == t.GameId, ct);
            game.PlaytimeSeconds += seconds;
            game.PlayCount++;
            game.LastPlayedAt = reason == SessionEndReason.Exited ? t.LastSeen : end;
        }
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Session {SessionId} for {GameId} ended: {Reason}, {Seconds}s", t.SessionId, t.GameId, reason, seconds);
        if (notify) Raise(t.ToSnapshot(SessionPhase.Ended, reason, seconds));
        return true;
    }

    /// <summary>
    /// Sessions left "running" by a crash or power loss: close them with the last saved partial duration.
    /// Called once at startup, before any launch.
    /// </summary>
    public async Task<int> RecoverInterruptedSessionsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var open = await db.PlaySessions.Where(s => s.EndReason == SessionEndReason.Running).ToListAsync(ct);
        foreach (var s in open)
        {
            s.EndReason = SessionEndReason.AppClosed;
            s.EndedAt = s.StartedAt.AddSeconds(s.DurationSeconds);
            if (s.DurationSeconds > 0)
            {
                var game = await db.Games.FirstOrDefaultAsync(g => g.Id == s.GameId, ct);
                if (game is not null)
                {
                    game.PlaytimeSeconds += s.DurationSeconds;
                    game.PlayCount++;
                }
            }
        }
        await db.SaveChangesAsync(ct);
        if (open.Count > 0) logger.LogWarning("Recovered {Count} interrupted play sessions", open.Count);
        return open.Count;
    }

    /// <summary>NORU is closing: stop watching and record time played so far. Games keep running.</summary>
    public async Task StopAllAsync()
    {
        if (!_stop.IsCancellationRequested) await _stop.CancelAsync();
        List<Tracked> all;
        lock (_lock) all = [.. _active.Values];
        foreach (var t in all)
        {
            try { if (t.Monitor is { } m) await m; } catch (OperationCanceledException) { }
            var seconds = t.DetectedAt is { } d ? (long)(clock.UtcNow - d).TotalSeconds : 0;
            await FinalizeAsync(t, SessionEndReason.AppClosed, seconds, CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAllAsync();
        _stop.Dispose();
    }

    private void Raise(ActiveSession s) => SessionChanged?.Invoke(this, s);

    private static LaunchResult Fail(string message) => new(LaunchOutcome.Failed, message);
}
