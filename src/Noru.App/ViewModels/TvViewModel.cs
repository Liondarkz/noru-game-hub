using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Noru.App.Services;
using Noru.Streaming;
using Noru.Streaming.Network;
using Noru.Streaming.Sunshine;
using Noru.Streaming.Tv;

namespace Noru.App.ViewModels;

public sealed record FindingItem(string Mark, string Text, string Source)
{
    public static FindingItem From(Finding f) => new(f.Level switch
    {
        FindingLevel.Ok => "✔",
        FindingLevel.Info => "ℹ",
        FindingLevel.Warning => "⚠",
        _ => "✖",
    }, f.Text, f.Source);
}

public sealed record Option<T>(T Value, string Label);

public sealed record EncoderRow(string Label, string Current, string Recommended, bool Matches);

/// <summary>"Jogar na TV" page (Phase 6): Sunshine status and connection, TV setup and compatibility, PIN pairing,
/// 1080p60 profile, AMF encoder settings, game sync, network diagnosis and real metrics.</summary>
public sealed partial class TvViewModel(
    StreamingService streaming,
    IDialogService dialogs,
    ILogger<TvViewModel> logger) : PageViewModel
{
    public override string Title => "Jogar na TV";

    public IReadOnlyList<Option<TvSystem>> Systems { get; } =
        [.. new[] { TvSystem.Unknown, TvSystem.LgWebOs, TvSystem.AndroidTv, TvSystem.SamsungTizen, TvSystem.Other }.Select(s => new Option<TvSystem>(s, TvGuide.Label(s)))];

    public IReadOnlyList<Option<TvConnection>> Connections { get; } =
    [
        new(TvConnection.Unknown, "Não sei"),
        new(TvConnection.Ethernet100, "Cabo — porta de 100 Mbps"),
        new(TvConnection.Ethernet1000, "Cabo — porta de 1 Gbps"),
        new(TvConnection.WiFi, "Wi-Fi"),
    ];

    public IReadOnlyList<string> SyncModes { get; } = ["Favoritos", "Todos os jogos instalados"];

    public ObservableCollection<FindingItem> Findings { get; } = [];
    public ObservableCollection<string> AdviceSteps { get; } = [];
    public ObservableCollection<PendingPairing> PendingPairings { get; } = [];
    public ObservableCollection<string> PairedClients { get; } = [];
    public ObservableCollection<EncoderRow> Encoder { get; } = [];
    public ObservableCollection<string> SyncedApps { get; } = [];
    public ObservableCollection<string> SessionEvents { get; } = [];

    // Sunshine
    [ObservableProperty] public partial string SunshineText { get; set; } = "Verificando…";
    [ObservableProperty] public partial string EncodersText { get; set; } = string.Empty;
    [ObservableProperty] public partial bool SunshineInstalled { get; set; }
    [ObservableProperty] public partial bool SunshineRunning { get; set; }
    [ObservableProperty] public partial bool HasCredentials { get; set; }
    [ObservableProperty] public partial bool ParsecRunning { get; set; }
    [ObservableProperty] public partial string UserName { get; set; } = string.Empty;
    [ObservableProperty] public partial string? ConnectMessage { get; set; }
    private int _webUiPort = StreamingService.DefaultWebUiPort;

    // TV
    [ObservableProperty] public partial string TvName { get; set; } = "TV da sala";
    [ObservableProperty] public partial string TvIp { get; set; } = string.Empty;
    [ObservableProperty] public partial string TvModel { get; set; } = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AdviceVisible))] public partial Option<TvSystem>? SelectedSystem { get; set; }
    [ObservableProperty] public partial Option<TvConnection>? SelectedConnection { get; set; }
    [ObservableProperty] public partial string AdviceSummary { get; set; } = string.Empty;
    [ObservableProperty] public partial string AdviceTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial string? AdviceLink { get; set; }
    [ObservableProperty] public partial string? TvMessage { get; set; }
    public bool AdviceVisible => SelectedSystem is not null;

    // Pairing
    [ObservableProperty] public partial string Pin { get; set; } = string.Empty;
    [ObservableProperty] public partial PendingPairing? SelectedPairing { get; set; }
    [ObservableProperty] public partial string? PairMessage { get; set; }
    [ObservableProperty] public partial bool HasPending { get; set; }

    // Profile / encoder / sync
    [ObservableProperty] public partial int Bitrate { get; set; } = 30;
    /// <summary>The recommended encoder settings exist only for AMD cards.</summary>
    [ObservableProperty] public partial bool CanTuneEncoder { get; set; }
    [ObservableProperty] public partial string? EncoderHint { get; set; }
    [ObservableProperty] public partial string ProfileText { get; set; } = string.Empty;
    [ObservableProperty] public partial string? EncoderMessage { get; set; }
    [ObservableProperty] public partial bool EncoderMatches { get; set; }
    /// <summary>What the monitor does while streaming, with the refresh rate read from Windows.</summary>
    [ObservableProperty] public partial string DisplayText { get; set; } = string.Empty;
    [ObservableProperty] public partial string? DisplayMessage { get; set; }
    [ObservableProperty] public partial bool CanMatchDisplay { get; set; }
    [ObservableProperty] public partial bool DisplayMatched { get; set; }
    [ObservableProperty] public partial int SyncModeIndex { get; set; }
    [ObservableProperty] public partial string? SyncMessage { get; set; }

    // Network / metrics
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string? NetworkMessage { get; set; }
    [ObservableProperty] public partial string EncodeUsageText { get; set; } = "—";
    [ObservableProperty] public partial string LinkText { get; set; } = "—";
    [ObservableProperty] public partial string PingText { get; set; } = "Use \"Diagnosticar rede\".";

    private bool _loaded;

    public override async Task LoadAsync(CancellationToken ct)
    {
        _loaded = false;
        await RefreshStatusAsync(ct);
        var tv = await streaming.GetTvAsync(ct);
        if (tv is not null)
        {
            TvName = tv.Name;
            TvIp = tv.IpAddress ?? string.Empty;
            TvModel = tv.Model ?? string.Empty;
            SelectedSystem = Systems.First(s => s.Value == tv.System);
            SelectedConnection = Connections.First(c => c.Value == tv.Connection);
        }
        else
        {
            SelectedSystem = Systems[0];
            SelectedConnection = Connections[0];
        }
        var profile = await streaming.GetProfileAsync(ct);
        if (profile is not null) Bitrate = profile.BitrateKbps / 1000;
        UpdateProfileText();
        SyncModeIndex = await streaming.GetSyncModeAsync(ct);
        await LoadEncoderAsync(ct);
        await LoadDisplayAsync(ct);
        await LoadLinksAsync(ct);
        await LoadEventsAsync(ct);
        _loaded = true;
        if (HasCredentials && SunshineRunning) _ = RefreshPairingSafeAsync(ct);
        _ = SampleEncoderLoopAsync(ct);
    }

    private async Task RefreshStatusAsync(CancellationToken ct)
    {
        var s = await streaming.GetStatusAsync(ct);
        SunshineInstalled = s.Installed;
        SunshineRunning = s.Running && s.WebUiListening;
        HasCredentials = s.HasCredentials;
        ParsecRunning = s.ParsecRunning;
        _webUiPort = s.WebUiPort;
        SunshineText = !s.Installed
            ? "Sunshine não encontrado. Instale-o pelo site oficial (LizardByte) — o NORU não instala programas."
            : $"Sunshine {s.Install!.Version ?? "(versão desconhecida)"} em {s.Install.Directory}. " +
              (SunshineRunning ? "Rodando; painel em https://localhost:" + s.WebUiPort + "."
                  : s.Running ? "Processo aberto, mas o painel não respondeu ainda." : "Não está rodando.") +
              (s.Install.ServiceExists ? (s.Install.ServiceAutoStart ? " Serviço do Windows com início automático." : " Serviço do Windows com início manual.") : string.Empty);
        EncodersText = s.Encoders.Encoders.Count == 0
            ? "O log do Sunshine ainda não mostra encoders detectados (abra o Sunshine uma vez)."
            : "Encoders que o próprio Sunshine detectou" + (s.Encoders.DetectedAt is { } at ? $" em {at.LocalDateTime:dd/MM/yyyy HH:mm}" : string.Empty) + ": " +
              string.Join(" · ", s.Encoders.Encoders.Select(e => $"{e.Codec} ({e.Encoder})")) + ".";
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RefreshStatusAsync(CancellationToken.None);
        await LoadEncoderAsync(CancellationToken.None);
        await LoadDisplayAsync(CancellationToken.None);
        await LoadEventsAsync(CancellationToken.None);
        if (HasCredentials && SunshineRunning) await RefreshPairingSafeAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task StartSunshineAsync()
    {
        if (!dialogs.Confirm("Iniciar Sunshine", "O Windows vai pedir permissão de administrador para iniciar o serviço do Sunshine (SunshineService). Continuar?")) return;
        var started = await Task.Run(streaming.StartSunshine);
        ConnectMessage = started ? "Pedido enviado ao Windows. Aguarde alguns segundos e clique em Atualizar." : "Você cancelou a permissão; nada foi feito.";
        await Task.Delay(2500);
        await RefreshStatusAsync(CancellationToken.None);
    }

    [RelayCommand]
    private void OpenSunshine() => OpenUrl($"https://localhost:{_webUiPort}");

    [RelayCommand]
    private async Task ConnectAsync(object? parameter)
    {
        var password = (parameter as PasswordBox)?.Password ?? string.Empty;
        IsBusy = true;
        try
        {
            var result = await streaming.ConnectAsync(UserName, password);
            ConnectMessage = result.Message;
            if (result.Success && parameter is PasswordBox box) box.Clear();
            await RefreshStatusAsync(CancellationToken.None);
            if (result.Success) await RefreshPairingSafeAsync(CancellationToken.None);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ForgetAsync()
    {
        if (!dialogs.Confirm("Esquecer conexão", "Apagar do NORU o usuário/senha do Sunshine? (Nada muda no Sunshine.)")) return;
        await streaming.ForgetConnectionAsync();
        ConnectMessage = "Conexão esquecida.";
        await RefreshStatusAsync(CancellationToken.None);
    }

    // ---------------- TV ----------------

    partial void OnSelectedSystemChanged(Option<TvSystem>? value)
    {
        var advice = TvGuide.Advice(value?.Value ?? TvSystem.Unknown);
        AdviceTitle = $"Cliente: {advice.Client}";
        AdviceSummary = advice.Summary;
        AdviceLink = advice.Link;
        AdviceSteps.Clear();
        var n = 1;
        foreach (var step in advice.Steps) AdviceSteps.Add($"{n++}. {step}");
    }

    [RelayCommand]
    private async Task SaveTvAsync()
    {
        var result = await streaming.SaveTvAsync(new TvSetup(TvName, TvIp, SelectedSystem?.Value ?? TvSystem.Unknown, SelectedConnection?.Value ?? TvConnection.Unknown, TvModel));
        TvMessage = result.Message;
    }

    [RelayCommand]
    private void OpenAdviceLink()
    {
        if (AdviceLink is not null) OpenUrl(AdviceLink);
    }

    // ---------------- Pairing ----------------

    [RelayCommand]
    private Task RefreshPairingAsync() => RefreshPairingSafeAsync(CancellationToken.None);

    private async Task RefreshPairingSafeAsync(CancellationToken ct)
    {
        try
        {
            var info = await streaming.GetPairingAsync(ct);
            var selectedId = SelectedPairing?.Id;
            PendingPairings.Clear();
            foreach (var p in info.Pending ?? []) PendingPairings.Add(p);
            HasPending = PendingPairings.Count > 0;
            SelectedPairing = PendingPairings.FirstOrDefault(p => p.Id == selectedId) ?? PendingPairings.FirstOrDefault();
            PairedClients.Clear();
            foreach (var c in info.Clients) PairedClients.Add(c.Name);
            if (PairedClients.Count == 0) PairedClients.Add("Nenhum aparelho pareado ainda.");
        }
        catch (SunshineApiException ex)
        {
            PairMessage = ex.Message;
        }
        catch (OperationCanceledException) { }
    }

    [RelayCommand]
    private async Task SendPinAsync()
    {
        IsBusy = true;
        try
        {
            await RefreshPairingSafeAsync(CancellationToken.None);
            var result = await streaming.SendPinAsync(Pin, string.IsNullOrWhiteSpace(TvName) ? "TV" : TvName, SelectedPairing?.Id);
            PairMessage = result.Message;
            if (result.Success) Pin = string.Empty;
            await RefreshPairingSafeAsync(CancellationToken.None);
        }
        finally { IsBusy = false; }
    }

    // ---------------- Profile / encoder ----------------

    partial void OnBitrateChanged(int value)
    {
        UpdateProfileText();
        if (_loaded) _ = SaveBitrateAsync(value);
    }

    private async Task SaveBitrateAsync(int value)
    {
        try { await streaming.SetBitrateAsync(value); }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException) { logger.LogWarning(ex, "Could not save bitrate"); }
    }

    private void UpdateProfileText() => ProfileText =
        $"No Moonlight da TV, em Configurações: resolução 1080p, 60 FPS, taxa de bits {Bitrate} Mbps, codec HEVC (se a TV não aceitar, H.264), " +
        "áudio estéreo, \"V-Sync\" desligado e as estatísticas de desempenho ligadas para ver FPS e latência reais. Esses valores são escolhidos no cliente, não no PC.";

    private async Task LoadEncoderAsync(CancellationToken ct)
    {
        var rows = await streaming.GetEncoderSettingsAsync(ct);
        Encoder.Clear();
        var detected = (await streaming.GetStatusAsync(ct)).Encoders;
        CanTuneEncoder = detected.UsesAmd;
        if (!CanTuneEncoder)
        {
            // An earlier version offered the AMD settings on every PC: say how to undo them.
            var forcedAmd = rows.Any(r => r.Key == "encoder" && r.Current == r.Recommended);
            EncoderMatches = false;
            EncoderHint = forcedAmd ? "⚠ O Sunshine está configurado para placa AMD, mas não detectou uma neste PC. No painel dele, volte o Encoder para automático."
                : detected.Encoders.Count == 0 ? "O Sunshine ainda não detectou o encoder da placa de vídeo. Abra o Sunshine uma vez e clique em Atualizar."
                : "Nada a configurar: o Sunshine já escolheu o encoder da sua placa de vídeo.";
            return;
        }
        EncoderHint = null;
        foreach (var r in rows) Encoder.Add(new EncoderRow(r.Label, r.Current ?? "padrão do Sunshine", r.Recommended, string.Equals(r.Current, r.Recommended, StringComparison.OrdinalIgnoreCase)));
        EncoderMatches = Encoder.All(e => e.Matches);
    }

    [RelayCommand]
    private async Task ApplyEncoderAsync()
    {
        if (!dialogs.Confirm("Configurar o encoder do Sunshine",
                "O NORU vai salvar no Sunshine: encoder AMD (amdvce), uso \"ultra low latency\", taxa constante (CBR) e qualidade \"speed\". " +
                "As outras configurações do Sunshine são mantidas. Vale a partir do próximo início do Sunshine. Continuar?")) return;
        IsBusy = true;
        try
        {
            EncoderMessage = (await streaming.ApplyRecommendedEncoderAsync()).Message;
            await LoadEncoderAsync(CancellationToken.None);
        }
        finally { IsBusy = false; }
    }

    private async Task LoadDisplayAsync(CancellationToken ct)
    {
        var state = await streaming.GetDisplayMatchAsync(ct);
        var monitor = await Task.Run(MonitorProbe.Read, ct);
        DisplayText = DisplayMatch.Describe(monitor, state);
        DisplayMatched = state == DisplayMatchState.On;
        CanMatchDisplay = SunshineInstalled && state == DisplayMatchState.Off && monitor is { Offers60: true, Is60: false };
    }

    [RelayCommand]
    private Task MatchDisplayAsync() => ChangeDisplayMatchAsync(true, "Igualar o monitor à TV",
        "O NORU vai salvar no Sunshine: ao começar a transmitir, passar o monitor para a taxa pedida pela TV e, ao desconectar, voltar à taxa de antes. " +
        "A imagem do monitor pode piscar nessas duas horas. Resolução, HDR e as outras configurações ficam como estão. Continuar?");

    [RelayCommand]
    private Task UnmatchDisplayAsync() => ChangeDisplayMatchAsync(false, "Parar de igualar o monitor",
        "O Sunshine deixará de mudar a taxa do monitor durante a transmissão. As outras configurações ficam como estão. Continuar?");

    private async Task ChangeDisplayMatchAsync(bool on, string title, string question)
    {
        if (!dialogs.Confirm(title, question)) return;
        IsBusy = true;
        try
        {
            DisplayMessage = (await streaming.SetDisplayMatchAsync(on)).Message;
            await LoadDisplayAsync(CancellationToken.None);
        }
        finally { IsBusy = false; }
    }

    // ---------------- Sync ----------------

    partial void OnSyncModeIndexChanged(int value)
    {
        if (_loaded) _ = streaming.SetSyncModeAsync(value);
    }

    [RelayCommand]
    private async Task SyncAsync()
    {
        IsBusy = true;
        try
        {
            var result = await streaming.SyncAppsAsync();
            SyncMessage = result.Message + " No Moonlight, os jogos aparecem com estes nomes.";
            await LoadLinksAsync(CancellationToken.None);
        }
        catch (SunshineApiException ex)
        {
            SyncMessage = ex.Message;
        }
        finally { IsBusy = false; }
    }

    private async Task LoadLinksAsync(CancellationToken ct)
    {
        var links = await streaming.GetLinksAsync(ct);
        SyncedApps.Clear();
        foreach (var l in links) SyncedApps.Add(l.SunshineAppName);
    }

    // ---------------- Network / metrics ----------------

    [RelayCommand]
    private async Task DiagnoseAsync()
    {
        IsBusy = true;
        NetworkMessage = "Testando a rede (cerca de 5 segundos)…";
        try
        {
            var report = await streaming.DiagnoseNetworkAsync(pingTv: true);
            Findings.Clear();
            foreach (var f in report.Findings) Findings.Add(FindingItem.From(f));
            var pc = report.Adapters.FirstOrDefault(a => a.HasGateway);
            LinkText = pc is null ? "indisponível" : $"{pc.SpeedMbps} Mbps ({(pc.IsWireless ? "Wi-Fi" : "cabo")})";
            PingText = report.Ping is { Received: > 0 } p ? $"{p.AvgMs:0.#} ms · perda {p.LossPercent:0.#}%" : report.Ping is null ? "cadastre o IP da TV" : "sem resposta";
            NetworkMessage = null;
        }
        finally { IsBusy = false; }
    }

    private async Task LoadEventsAsync(CancellationToken ct)
    {
        var events = await streaming.GetSessionEventsAsync(12, ct);
        SessionEvents.Clear();
        foreach (var e in events) SessionEvents.Add(e);
        if (SessionEvents.Count == 0) SessionEvents.Add("Nenhum evento de sessão no log do Sunshine ainda.");
    }

    /// <summary>Real GPU video-encode usage, sampled once per second while this page is open.</summary>
    private async Task SampleEncoderLoopAsync(CancellationToken ct)
    {
        using var sampler = new EncoderUsageSampler();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var value = await Task.Run(sampler.Sample, ct);
                EncodeUsageText = value is null ? "indisponível neste PC" : $"{value:0}%";
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
