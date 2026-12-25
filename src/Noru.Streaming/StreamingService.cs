using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Database;
using Noru.Database.Seed;
using Noru.Settings;
using Noru.Streaming.Network;
using Noru.Streaming.Sunshine;
using Noru.Streaming.Tv;

namespace Noru.Streaming;

/// <summary>Path of NORU's own executable, used in the commands of the apps created in Sunshine.</summary>
public sealed record StreamingHostOptions(string NoruExecutable);

public sealed record SunshineStatus(SunshineInstall? Install, bool Running, bool WebUiListening, EncoderDetection Encoders,
    bool HasCredentials, bool ParsecRunning, int WebUiPort)
{
    public bool Installed => Install is not null;
    public bool HasHevc => Encoders.Encoders.Any(e => e.Codec == "HEVC");
    public bool HasH264 => Encoders.Encoders.Any(e => e.Codec == "H.264");
}

public sealed record StreamingResult(bool Success, string Message);

public sealed record SyncResult(int Created, int Updated, int Removed, int Unchanged, IReadOnlyList<string> Names)
{
    public string Message => $"{Created} app(s) criado(s), {Updated} atualizado(s), {Removed} removido(s), {Unchanged} sem mudança.";
}

public sealed record PairingInfo(IReadOnlyList<PendingPairing>? Pending, IReadOnlyList<PairedClient> Clients);

public sealed record TvSetup(string Name, string? IpAddress, TvSystem System, TvConnection Connection, string? Model);

public sealed record NetworkReport(IReadOnlyList<LocalAdapter> Adapters, NetworkEnvironment Environment, PingStats? Ping, IReadOnlyList<Finding> Findings);

public sealed record TvPlayCheck(bool Ready, string? AppName, IReadOnlyList<Finding> Checks);

/// <summary>
/// NORU TV: checks Sunshine and the network, keeps NORU's games as apps in Sunshine, sends pairing PINs and prepares
/// "Jogar na TV". NORU cannot open or control Moonlight on the TV: the user picks the app there.
/// Never installs anything, never changes Windows settings or the firewall; Sunshine settings only on confirmation.
/// </summary>
public sealed class StreamingService(
    IDbContextFactory<NoruDbContext> factory,
    ISunshineHost host,
    ISunshineConnectionFactory connections,
    INetworkProbe network,
    ISettingsService settings,
    ISecretStore secrets,
    IClock clock,
    StreamingHostOptions options,
    ILogger<StreamingService> logger)
{
    public const string NoruAppName = "NORU";
    public const int DefaultWebUiPort = 47990;

    // ---------------- Sunshine status ----------------

    public async Task<SunshineStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var install = host.Find();
        var encoders = new EncoderDetection([], null);
        var port = DefaultWebUiPort;
        if (install is not null)
        {
            var log = await SunshineFiles.ReadSharedAsync(install.LogPath, ct);
            if (log is not null) encoders = SunshineFiles.ParseEncoders(log.Split('\n'));
            port = await WebUiPortAsync(install, ct);
        }
        return new SunshineStatus(install, install is not null && host.IsRunning(), host.IsWebUiListening(port), encoders,
            await secrets.HasAsync(SettingKeys.SunshineCredentialsSecret, ct), host.IsProcessRunning("parsecd"), port);
    }

    public bool StartSunshine()
    {
        logger.LogInformation("User asked to start the Sunshine service (UAC)");
        return host.StartService();
    }

    public async Task<IReadOnlyList<string>> GetSessionEventsAsync(int max, CancellationToken ct = default)
    {
        var install = host.Find();
        if (install is null) return [];
        var log = await SunshineFiles.ReadSharedAsync(install.LogPath, ct);
        return log is null ? [] : SunshineFiles.SessionEvents(log.Split('\n').Select(l => l.TrimEnd('\r')), max);
    }

    // ---------------- Connection (Web UI credentials, DPAPI) ----------------

    public async Task<StreamingResult> ConnectAsync(string userName, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password))
            return new(false, "Informe o usuário e a senha que você criou no painel do Sunshine.");
        var creds = new SunshineCredentials(userName.Trim(), password);
        try
        {
            await WithClientAsync(creds, (c, t) => c.GetConfigAsync(t), ct);
        }
        catch (SunshineApiException ex)
        {
            logger.LogWarning("Sunshine connection test failed: {Error}", ex.Error);
            return new(false, ex.Message);
        }
        await secrets.SetAsync(SettingKeys.SunshineCredentialsSecret, JsonSerializer.Serialize(new[] { creds.UserName, creds.Password }), ct);
        logger.LogInformation("Connected to Sunshine; credentials stored with DPAPI");
        return new(true, "Conectado ao Sunshine. Usuário e senha guardados com criptografia do Windows (DPAPI).");
    }

    public async Task ForgetConnectionAsync(CancellationToken ct = default)
    {
        await secrets.RemoveAsync(SettingKeys.SunshineCredentialsSecret, ct);
        var cfg = await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct);
        cfg.SunshineCertificateThumbprint = null;
        await settings.SetAsync(SettingKeys.Streaming, cfg, ct);
        logger.LogInformation("Sunshine connection forgotten");
    }

    // ---------------- Pairing ----------------

    public Task<PairingInfo> GetPairingAsync(CancellationToken ct = default) => WithClientAsync(async (c, t) =>
        new PairingInfo(await c.GetPendingPairingsAsync(t), await c.GetClientsAsync(t)), ct);

    public async Task<StreamingResult> SendPinAsync(string pin, string deviceName, string? pairingId, CancellationToken ct = default)
    {
        pin = pin?.Trim() ?? string.Empty;
        if (pin.Length != 4 || !pin.All(char.IsAsciiDigit)) return new(false, "O PIN tem 4 números (aparece na TV quando você escolhe o PC no Moonlight).");
        var name = string.IsNullOrWhiteSpace(deviceName) ? "TV" : deviceName.Trim();
        try
        {
            if (string.IsNullOrEmpty(pairingId))
            {
                // Newer Sunshine needs the id of the pending request; without one there is nothing to pair.
                var pending = await WithClientAsync((c, t) => c.GetPendingPairingsAsync(t), ct);
                if (pending is { Count: 0 })
                    return new(false, "Não há pedido de pareamento aberto. Se a TV já aparece em \"Aparelhos pareados\", não precisa de PIN. " +
                        "Senão, escolha o PC no Moonlight da TV e envie o PIN enquanto ele aparece na tela.");
                if (pending is { Count: 1 }) pairingId = pending[0].Id;
            }
            logger.LogInformation("Sending pairing PIN (pairing id length {Length})", pairingId?.Length ?? 0);
            var ok = await WithClientAsync((c, t) => c.SendPinAsync(pin, name, pairingId, t), ct);
            logger.LogInformation("Pairing PIN sent for {Device}: {Result}", name, ok);
            return ok
                ? new(true, $"Pareado! \"{name}\" já pode ver os jogos deste PC no Moonlight.")
                : new(false, "O Sunshine não aceitou o PIN. Confira os números e se a TV ainda está mostrando o PIN (ele expira).");
        }
        catch (SunshineApiException ex)
        {
            return new(false, ex.Message);
        }
    }

    // ---------------- Encoder (AMD AMF) ----------------

    public async Task<IReadOnlyList<EncoderSetting>> GetEncoderSettingsAsync(CancellationToken ct = default)
    {
        var install = host.Find();
        var text = install is null ? null : await SunshineFiles.ReadSharedAsync(install.ConfPath, ct);
        return EncoderSettings.Compare(SunshineFiles.ParseConf(text ?? string.Empty));
    }

    /// <summary>Writes the recommended AMF settings through Sunshine's API, keeping every other explicit setting.</summary>
    public async Task<StreamingResult> ApplyRecommendedEncoderAsync(CancellationToken ct = default)
    {
        var install = host.Find();
        if (install is null) return new(false, "Sunshine não encontrado.");
        if (!(await GetStatusAsync(ct)).Encoders.UsesAmd) return new(false, "Esta configuração é só para placas AMD, e o Sunshine não detectou o encoder da AMD neste PC. Nada foi alterado.");
        if (await ChangeConfigAsync(install, EncoderSettings.Merge, ct) is { } error) return new(false, error);
        logger.LogInformation("Applied recommended AMF settings to Sunshine");
        return new(true, "Configuração do encoder salva no Sunshine. Ela vale a partir do próximo início do Sunshine (reinicie-o pela bandeja, ou o PC).");
    }

    /// <summary>Rewrites Sunshine's settings through its API, starting from the ones the user has. Returns the error, or null.</summary>
    private async Task<string?> ChangeConfigAsync(SunshineInstall install, Func<IReadOnlyDictionary<string, string>, Dictionary<string, string>> change, CancellationToken ct)
    {
        var text = await SunshineFiles.ReadSharedAsync(install.ConfPath, ct);
        if (text is null) return "Não consegui ler o sunshine.conf para preservar suas configurações. Nada foi alterado.";
        var values = change(SunshineFiles.ParseConf(text));
        try
        {
            await WithClientAsync(async (c, t) => { await c.SaveConfigAsync(values, t); return true; }, ct);
            return null;
        }
        catch (SunshineApiException ex)
        {
            return ex.Message;
        }
    }

    // ---------------- Monitor refresh rate while streaming ----------------

    public async Task<DisplayMatchState> GetDisplayMatchAsync(CancellationToken ct = default)
    {
        var install = host.Find();
        var text = install is null ? null : await SunshineFiles.ReadSharedAsync(install.ConfPath, ct);
        return DisplayMatch.State(SunshineFiles.ParseConf(text ?? string.Empty));
    }

    public async Task<StreamingResult> SetDisplayMatchAsync(bool on, CancellationToken ct = default)
    {
        var install = host.Find();
        if (install is null) return new(false, "Sunshine não encontrado.");
        if (await ChangeConfigAsync(install, on ? DisplayMatch.Enable : DisplayMatch.Disable, ct) is { } error) return new(false, error);
        logger.LogInformation("Monitor refresh rate match in Sunshine: {On}", on);
        return new(true, (on ? "Pronto: o monitor vai acompanhar a TV durante a transmissão." : "Pronto: o Sunshine não vai mais mudar a taxa do monitor.") +
            " Vale a partir do próximo início do Sunshine (reinicie-o pela bandeja, ou o PC).");
    }

    // ---------------- Apps (games → Sunshine) ----------------

    public async Task<SyncResult> SyncAppsAsync(CancellationToken ct = default)
    {
        var cfg = await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct);
        var games = await SelectGamesAsync(cfg, ct);
        return await WithClientAsync((c, t) => SyncAsync(c, games, t), ct);
    }

    /// <summary>"Jogar na TV": checks what can be checked from the PC and makes sure the game is an app in Sunshine.</summary>
    public async Task<TvPlayCheck> PrepareTvPlayAsync(Guid gameId, CancellationToken ct = default)
    {
        var checks = new List<Finding>();
        var status = await GetStatusAsync(ct);
        if (!status.Installed) return new(false, null, [new(FindingLevel.Problem, "Sunshine não está instalado neste PC. Veja a página Jogar na TV.", "real")]);
        if (!status.Running || !status.WebUiListening)
            return new(false, null, [new(FindingLevel.Problem, "O Sunshine não está rodando. Abra-o (ou use \"Iniciar Sunshine\" na página Jogar na TV).", "real")]);
        checks.Add(new(FindingLevel.Ok, "Sunshine rodando.", "real"));
        checks.Add(status.HasHevc || status.HasH264
            ? new(FindingLevel.Ok, "Encoder da GPU detectado pelo Sunshine: " + string.Join(", ", status.Encoders.Encoders.Select(e => $"{e.Codec} ({e.Encoder})")) + ".", "real")
            : new(FindingLevel.Warning, "O log do Sunshine não mostra encoder de GPU detectado.", "real"));
        if (status.ParsecRunning) checks.Add(new(FindingLevel.Warning, "O Parsec está aberto: feche-o antes de jogar pela TV para não disputar a captura de tela.", "real"));
        if (!status.HasCredentials)
            return new(false, null, [.. checks, new(FindingLevel.Problem, "Conecte o NORU ao Sunshine (usuário e senha) na página Jogar na TV.", "real")]);

        var cfg = await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct);
        if (!cfg.ExtraGameIds.Contains(gameId))
        {
            cfg.ExtraGameIds.Add(gameId);
            await settings.SetAsync(SettingKeys.Streaming, cfg, ct);
        }
        SyncResult sync;
        try
        {
            sync = await SyncAppsAsync(ct);
        }
        catch (SunshineApiException ex)
        {
            return new(false, null, [.. checks, new(FindingLevel.Problem, ex.Message, "real")]);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var link = await db.SunshineAppLinks.AsNoTracking().FirstOrDefaultAsync(l => l.GameId == gameId, ct);
        if (link is null) return new(false, null, [.. checks, new(FindingLevel.Problem, "Não consegui criar o app do jogo no Sunshine (o jogo está instalado?).", "real")]);
        checks.Add(new(FindingLevel.Ok, $"App \"{link.SunshineAppName}\" pronto no Sunshine ({sync.Message})", "real"));

        var device = await GetTvAsync(ct);
        if (device?.IpAddress is { } ip && IPAddress.TryParse(ip, out var addr))
        {
            var ping = await network.PingAsync(addr, 4, ct);
            checks.Add(ping.Received > 0
                ? new(ping.LossPercent > 0 ? FindingLevel.Warning : FindingLevel.Ok, $"TV respondeu: {ping.AvgMs:0.#} ms, perda {ping.LossPercent:0}%.", "real")
                : new(FindingLevel.Warning, "A TV não respondeu ao ping (desligada? algumas TVs não respondem a ping).", "real"));
        }
        else checks.Add(new(FindingLevel.Info, "Cadastre a TV (IP) na página Jogar na TV para o NORU testar a rede até ela.", "derivado"));
        return new(true, link.SunshineAppName, checks);
    }

    internal async Task<SyncResult> SyncAsync(SunshineApiClient client, IReadOnlyList<Game> games, CancellationToken ct)
    {
        var exe = options.NoruExecutable;
        var exeName = Path.GetFileName(exe);
        var workDir = Path.GetDirectoryName(exe);
        var apps = await client.GetAppsAsync(ct);
        bool IsOurs(SunshineApp a) => a.Detached.Any(d => d.Contains(exeName, StringComparison.OrdinalIgnoreCase))
            || (a.Cmd?.Contains(exeName, StringComparison.OrdinalIgnoreCase) ?? false);
        var takenByUser = apps.Where(a => !IsOurs(a)).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Desired apps, keyed by game id (Guid.Empty = the "NORU" app).
        var desired = new Dictionary<Guid, SunshineAppSpec>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string UniqueName(string title)
        {
            var name = takenByUser.Contains(title) ? $"{title} (NORU)" : title;
            for (var i = 2; !usedNames.Add(name); i++) name = $"{title} ({i})";
            return name;
        }
        // The "NORU" app opens Big Picture (Phase 7) so the TV gets a controller-friendly screen instead of the desktop.
        desired[Guid.Empty] = new SunshineAppSpec(UniqueName(NoruAppName), [$"{Quote(exe)} --bigpicture"], null, workDir);
        foreach (var g in games)
        {
            var cover = g.Images.FirstOrDefault(i => i.IsSelected && i.Kind == ImageKind.Cover)?.LocalPath;
            var image = cover is not null && cover.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && File.Exists(cover) ? cover : null;
            desired[g.Id] = new SunshineAppSpec(UniqueName(g.Title), [$"{Quote(exe)} --launch {g.Id:D} --tv"], image, workDir);
        }

        int created = 0, updated = 0, removed = 0, unchanged = 0;
        // 1. Remove NORU apps that are no longer wanted (and duplicates), highest index first.
        var toRemove = apps.Where(IsOurs).GroupBy(KeyOf)
            .SelectMany(g => desired.ContainsKey(g.Key) ? g.OrderBy(a => a.Index).Skip(1) : g)
            .OrderByDescending(a => a.Index).ToList();
        foreach (var app in toRemove)
        {
            await client.DeleteAppAsync(app.Index, ct);
            removed++;
        }

        // 2. Create or update. Sunshine re-sorts apps after each save, so indexes are re-read every time.
        foreach (var (key, spec) in desired)
        {
            var current = (await client.GetAppsAsync(ct)).Where(IsOurs).FirstOrDefault(a => KeyOf(a) == key);
            if (current is null)
            {
                await client.SaveAppAsync(spec, -1, ct);
                created++;
            }
            else if (current.Name != spec.Name || !current.Detached.SequenceEqual(spec.Detached) || (current.ImagePath ?? string.Empty) != (spec.ImagePath ?? string.Empty))
            {
                await client.SaveAppAsync(spec, current.Index, ct);
                updated++;
            }
            else unchanged++;
        }

        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            db.SunshineAppLinks.RemoveRange(await db.SunshineAppLinks.ToListAsync(ct));
            foreach (var (key, spec) in desired.Where(d => d.Key != Guid.Empty))
                db.SunshineAppLinks.Add(new SunshineAppLink { GameId = key, SunshineAppName = spec.Name, SyncedAt = clock.UtcNow, LastSyncHash = string.Join("|", spec.Detached) });
            await db.SaveChangesAsync(ct);
        }
        var result = new SyncResult(created, updated, removed, unchanged, desired.Values.Select(d => d.Name).ToList());
        logger.LogInformation("Sunshine apps synced: {Created} created, {Updated} updated, {Removed} removed, {Unchanged} unchanged", created, updated, removed, unchanged);
        return result;
    }

    private static Guid KeyOf(SunshineApp app)
    {
        var command = (app.Detached.Count > 0 ? app.Detached[0] : null) ?? app.Cmd ?? string.Empty;
        var at = command.IndexOf("--launch ", StringComparison.Ordinal);
        return at >= 0 && Guid.TryParse(command.AsSpan(at + 9, Math.Min(36, command.Length - at - 9)), out var id) ? id : Guid.Empty;
    }

    private async Task<List<Game>> SelectGamesAsync(StreamingSettings cfg, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var extra = cfg.ExtraGameIds;
        return await db.Games.AsNoTracking().Include(g => g.Images)
            .Where(g => !g.IsHidden && g.Installations.Any(i => i.Status != InstallationStatus.Missing))
            .Where(g => cfg.SyncMode == 1 || g.IsFavorite || extra.Contains(g.Id))
            .OrderBy(g => g.Title).ToListAsync(ct);
    }

    public async Task<int> GetSyncModeAsync(CancellationToken ct = default) => (await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct)).SyncMode;

    public async Task SetSyncModeAsync(int mode, CancellationToken ct = default)
    {
        var cfg = await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct);
        cfg.SyncMode = mode == 1 ? 1 : 0;
        await settings.SetAsync(SettingKeys.Streaming, cfg, ct);
    }

    public async Task<IReadOnlyList<SunshineAppLink>> GetLinksAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.SunshineAppLinks.AsNoTracking().OrderBy(l => l.SunshineAppName).ToListAsync(ct);
    }

    // ---------------- TV and profile ----------------

    public async Task<TvSetup?> GetTvAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var device = await db.StreamingDevices.AsNoTracking().OrderBy(d => d.Id).FirstOrDefaultAsync(ct);
        if (device is null) return null;
        var cfg = await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct);
        return new TvSetup(device.Name, device.IpAddress, (TvSystem)cfg.TvSystem, (TvConnection)cfg.TvConnection, device.Model);
    }

    public async Task<StreamingResult> SaveTvAsync(TvSetup setup, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var ip = setup.IpAddress?.Trim();
        if (!string.IsNullOrEmpty(ip) && (ip.Count(c => c == '.') != 3 || !IPAddress.TryParse(ip, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork))
            return new(false, "IP inválido. Use o formato 192.168.0.10 (veja em Configurações → Rede na TV).");
        var advice = TvGuide.Advice(setup.System);
        await using var db = await factory.CreateDbContextAsync(ct);
        var device = await db.StreamingDevices.OrderBy(d => d.Id).FirstOrDefaultAsync(ct);
        if (device is null) db.StreamingDevices.Add(device = new StreamingDevice { Name = "TV" });
        device.Name = string.IsNullOrWhiteSpace(setup.Name) ? "TV" : setup.Name.Trim();
        device.IpAddress = string.IsNullOrEmpty(ip) ? null : ip;
        device.Model = string.IsNullOrWhiteSpace(setup.Model) ? null : setup.Model.Trim();
        device.Manufacturer = setup.System switch { TvSystem.LgWebOs => "LG", TvSystem.SamsungTizen => "Samsung", _ => device.Manufacturer };
        device.OperatingSystem = setup.System == TvSystem.Unknown ? null : TvGuide.Label(setup.System);
        device.MoonlightClient = advice.Client;
        device.CompatibilityStatus = advice.Status;
        device.EthernetMbps = setup.Connection switch { TvConnection.Ethernet100 => 100, TvConnection.Ethernet1000 => 1000, _ => null };
        device.LastCheckedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);

        var cfg = await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct);
        cfg.TvSystem = (int)setup.System;
        cfg.TvConnection = (int)setup.Connection;
        await settings.SetAsync(SettingKeys.Streaming, cfg, ct);
        return new(true, "TV salva.");
    }

    public async Task<StreamingProfile?> GetProfileAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.StreamingProfiles.AsNoTracking().OrderByDescending(p => p.IsDefault).FirstOrDefaultAsync(ct);
    }

    public async Task SetBitrateAsync(int mbps, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var profile = await db.StreamingProfiles.FirstOrDefaultAsync(p => p.Name == SeedData.DefaultStreamingProfileName, ct)
            ?? await db.StreamingProfiles.OrderByDescending(p => p.IsDefault).FirstOrDefaultAsync(ct);
        if (profile is null) return;
        profile.BitrateKbps = Math.Clamp(mbps * 1000, profile.MinBitrateKbps, profile.MaxBitrateKbps);
        await db.SaveChangesAsync(ct);
    }

    // ---------------- Network ----------------

    public async Task<NetworkReport> DiagnoseNetworkAsync(bool pingTv, CancellationToken ct = default)
    {
        var adapters = network.GetAdapters();
        var env = await Task.Run(network.ReadEnvironment, ct);
        var tv = await GetTvAsync(ct);
        var profile = await GetProfileAsync(ct);
        var pc = adapters.FirstOrDefault(a => a.HasGateway) ?? (adapters.Count > 0 ? adapters[0] : null);
        PingStats? ping = null;
        bool? sameSubnet = null;
        if (tv?.IpAddress is { } ip && IPAddress.TryParse(ip, out var addr))
        {
            if (pc is not null) sameSubnet = adapters.Any(a => NetworkMath.SameSubnet(a.Address, addr, a.Mask));
            if (pingTv) ping = await network.PingAsync(addr, 20, ct);
        }
        var findings = TvGuide.Analyze((profile?.BitrateKbps ?? 30000) / 1000, tv?.System ?? TvSystem.Unknown, tv?.Connection ?? TvConnection.Unknown, pc, ping, sameSubnet).ToList();
        if (env.PublicNetworks.Count > 0)
            findings.Add(new(FindingLevel.Info, $"A rede \"{string.Join("\", \"", env.PublicNetworks)}\" está marcada como Pública no Windows. Se o Moonlight não achar o PC, " +
                "mude-a para Privada em Configurações do Windows → Rede (o NORU não altera isso).", "real"));
        if (!env.FirewallReadable) findings.Add(new(FindingLevel.Info, "Não consegui ler as regras do firewall (somente leitura).", "real"));
        else if (env.SunshineRules.Count == 0) findings.Add(new(FindingLevel.Warning, "Nenhuma regra de firewall do Sunshine encontrada. O instalador do Sunshine normalmente as cria.", "real"));
        else
        {
            var inbound = env.SunshineRules.Where(r => r.Inbound && r.Allow && r.Enabled).ToList();
            findings.Add(inbound.Count > 0
                ? new(FindingLevel.Ok, $"Firewall: {inbound.Count} regra(s) de entrada do Sunshine ativas (perfis: {string.Join("; ", inbound.Select(r => r.Profiles).Distinct())}).", "real")
                : new(FindingLevel.Warning, "Há regras do Sunshine no firewall, mas nenhuma de entrada ativa permitindo conexões.", "real"));
        }
        return new NetworkReport(adapters, env, ping, findings);
    }

    // ---------------- helpers ----------------

    private static async Task<int> WebUiPortAsync(SunshineInstall install, CancellationToken ct)
    {
        var text = await SunshineFiles.ReadSharedAsync(install.ConfPath, ct);
        var conf = SunshineFiles.ParseConf(text ?? string.Empty);
        // Sunshine's Web UI listens on base port + 1 (default base 47989).
        return conf.TryGetValue("port", out var p) && int.TryParse(p, out var basePort) && basePort is > 0 and < 65535 ? basePort + 1 : DefaultWebUiPort;
    }

    private async Task<T> WithClientAsync<T>(Func<SunshineApiClient, CancellationToken, Task<T>> action, CancellationToken ct)
    {
        var raw = await secrets.GetAsync(SettingKeys.SunshineCredentialsSecret, ct);
        var parts = raw is null ? null : JsonSerializer.Deserialize<string[]>(raw);
        if (parts is not { Length: 2 }) throw new SunshineApiException(SunshineApiError.Unauthorized, "Conecte o NORU ao Sunshine (usuário e senha do painel do Sunshine).");
        return await WithClientAsync(new SunshineCredentials(parts[0], parts[1]), action, ct);
    }

    private async Task<T> WithClientAsync<T>(SunshineCredentials creds, Func<SunshineApiClient, CancellationToken, Task<T>> action, CancellationToken ct)
    {
        var cfg = await settings.GetAsync<StreamingSettings>(SettingKeys.Streaming, ct);
        var install = host.Find();
        var port = install is null ? DefaultWebUiPort : await WebUiPortAsync(install, ct);
        var pin = new CertificatePin(cfg.SunshineCertificateThumbprint);
        using var http = connections.Create(pin);
        var client = new SunshineApiClient(http, new Uri($"https://localhost:{port}/"), creds, pin);
        var result = await action(client, ct);
        if (cfg.SunshineCertificateThumbprint is null && pin.Observed is not null)
        {
            cfg.SunshineCertificateThumbprint = pin.Observed;
            await settings.SetAsync(SettingKeys.Streaming, cfg, ct);
            logger.LogInformation("Pinned Sunshine certificate {Thumbprint}", pin.Observed);
        }
        return result;
    }

    private static string Quote(string path) => $"\"{path}\"";
}
