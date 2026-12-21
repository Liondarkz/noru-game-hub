using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.App.Services;
using Noru.Core.Domain;
using Noru.Database;
using Noru.Database.Queries;
using Noru.GameScanner.Library;
using Noru.Launcher.Sessions;
using Noru.Metadata.Engine;
using Noru.Metadata.Sources;

namespace Noru.App.ViewModels;

public sealed class InstallationItem(InstallationRow row)
{
    public InstallationRow Row { get; } = row;
    public Guid Id => Row.Id;
    public string Platform => Row.PlatformName;
    public string StatusText => Row.Status switch
    {
        InstallationStatus.Present => "Instalado",
        InstallationStatus.Missing => "Não encontrado",
        InstallationStatus.Moved => "Movido",
        InstallationStatus.Unconfirmed => "Aguardando confirmação",
        _ => Row.Status.ToString(),
    };
    public bool IsMissing => Row.Status == InstallationStatus.Missing;
    public string InstallPath => Row.InstallPath ?? "—";
    public string Executable => Row.ExecutablePath ?? (Row.LaunchUri is null ? "—" : $"Via launcher: {Row.LaunchUri}");
    public string Details => string.Create(CultureInfo.CurrentCulture,
        $"ID: {Row.ExternalId} · confiança {Row.Confidence:P0} · visto pela primeira vez {Row.FirstSeenAt.ToLocalTime():dd/MM/yyyy}, última vez {Row.LastSeenAt.ToLocalTime():dd/MM/yyyy HH:mm}")
        + (Row.UserEdited ? " · caminho definido por você" : string.Empty);
    public string? Source => Row.SourcePath;
    public bool HasFolder => Row.InstallPath is not null && Directory.Exists(Row.InstallPath);
    /// <summary>ROM games: the path comes from the Emulators page, not from "Corrigir caminho…".</summary>
    public bool IsEmulated => Row.ExternalId.StartsWith(Noru.Emulators.EmulatorService.RomPrefix, StringComparison.Ordinal);
    public bool CanFixPath => !IsEmulated;
    /// <summary>Arguments/working directory/admin only apply when NORU starts the executable itself.</summary>
    public bool CanEditLaunchOptions => Row.LaunchUri is null && Row.ExecutablePath is not null;
    public string LaunchOptionsText => !CanEditLaunchOptions ? "Iniciado pelo launcher da loja"
        : $"Argumentos: {Row.Arguments ?? "nenhum"} · pasta de trabalho: {Row.WorkingDirectory ?? "pasta do executável"}" + (Row.RunAsAdmin ? " · como administrador" : string.Empty)
        + (Row.GameExecutablePath is null ? string.Empty : $" · abre por launcher; o tempo conta com {Path.GetFileName(Row.GameExecutablePath)}");
}

public sealed class SessionItem(SessionRow row)
{
    public string When => row.StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    public string Duration => row.EndReason switch
    {
        SessionEndReason.Running => "em andamento",
        SessionEndReason.NotDetected => "—",
        _ => PlaytimeFormat.Format(row.DurationSeconds),
    };
    public string Result => row.EndReason switch
    {
        SessionEndReason.Running => "Em execução",
        SessionEndReason.Exited => "Jogo fechado",
        SessionEndReason.NotDetected => "Jogo não detectado (nenhum tempo contado)",
        SessionEndReason.AppClosed => "NORU fechado durante o jogo (tempo contado até ali)",
        _ => row.EndReason.ToString(),
    } + (row.Mode == PlayMode.Tv ? " · TV" : string.Empty);
}

public sealed class CatalogMatchItem(CatalogMatch match)
{
    public CatalogMatch Match { get; } = match;
    public string Text => $"{Match.Name}  ·  {Match.Source} #{Match.Id}";
}

public sealed class AlternativeImage(SgdbAsset asset)
{
    public SgdbAsset Asset { get; } = asset;
    public string? Thumb => Asset.Thumb ?? Asset.Url;
    public string Size => Asset.Width > 0 ? $"{Asset.Width}×{Asset.Height}" : string.Empty;
}

/// <summary>Game page: play and sessions (Phase 4), art and information (Phase 3), installations and library management (Phase 2).</summary>
public sealed partial class GameDetailViewModel(
    IDbContextFactory<NoruDbContext> factory,
    LibraryManager manager,
    MetadataService metadata,
    DownloadsMonitor downloads,
    PlayService play,
    LaunchOptionsService launchOptions,
    Noru.Emulators.EmulatorService emulators,
    Noru.Streaming.StreamingService streaming,
    IDialogService dialogs,
    INavigationService navigation,
    ILogger<GameDetailViewModel> logger) : PageViewModel, IDisposable
{
    private Guid _gameId;
    private bool _subscribed;

    // Phase 5: emulation (ROM games only)
    [ObservableProperty] public partial bool IsEmulated { get; set; }
    [ObservableProperty] public partial string? EmulationConsole { get; set; }
    [ObservableProperty] public partial string? EmulationRom { get; set; }
    [ObservableProperty] public partial bool EmulationRomMissing { get; set; }
    [ObservableProperty] public partial bool EmulationIsOverride { get; set; }
    [ObservableProperty] public partial Noru.Emulators.EmulatorChoice? SelectedEmulator { get; set; }
    public ObservableCollection<Noru.Emulators.EmulatorChoice> EmulatorChoices { get; } = [];
    public bool HasNoEmulator => IsEmulated && EmulatorChoices.Count == 0;

    [RelayCommand]
    private async Task SaveEmulatorAsync()
    {
        if (SelectedEmulator is null) return;
        ActionMessage = (await emulators.SetGameEmulatorAsync(_gameId, SelectedEmulator.ConfigId)).Message;
        await LoadAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task UseDefaultEmulatorAsync()
    {
        ActionMessage = (await emulators.SetGameEmulatorAsync(_gameId, null)).Message;
        await LoadAsync(CancellationToken.None);
    }

    [RelayCommand] private void OpenEmulators() => navigation.NavigateTo("emulators");

    // ---------------- Phase 6: Jogar na TV ----------------

    public ObservableCollection<FindingItem> TvChecks { get; } = [];
    [ObservableProperty] public partial string? TvSummary { get; set; }
    [ObservableProperty] public partial bool IsPreparingTv { get; set; }

    [RelayCommand]
    private async Task PlayOnTvAsync()
    {
        IsPreparingTv = true;
        TvChecks.Clear();
        TvSummary = "Conferindo o PC, o Sunshine e a rede…";
        try
        {
            var check = await streaming.PrepareTvPlayAsync(_gameId);
            foreach (var c in check.Checks) TvChecks.Add(FindingItem.From(c));
            TvSummary = check.Ready
                ? $"Pronto. Na TV: abra o Moonlight → escolha este PC → \"{check.AppName}\". O NORU abre o jogo aqui e conta o tempo como TV."
                : "Ainda falta algo (veja abaixo). A página Jogar na TV ajuda a resolver.";
        }
        catch (OperationCanceledException) { TvSummary = null; }
        finally { IsPreparingTv = false; }
    }

    [RelayCommand] private void OpenTv() => navigation.NavigateTo("tv");

    // Phase 4: play
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowRunningBadge))] public partial bool IsRunning { get; set; }
    /// <summary>Open but not followed by NORU (started outside it or before it opened).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowRunningBadge))] public partial bool IsRunningOutside { get; set; }
    public bool ShowRunningBadge => IsRunning || IsRunningOutside;
    [ObservableProperty] public partial bool IsStarting { get; set; }
    [ObservableProperty] public partial bool CanPlay { get; set; }
    [ObservableProperty] public partial string? PlayStatus { get; set; }
    [ObservableProperty] public partial string PlaytimeText { get; set; } = "0 min";
    [ObservableProperty] public partial string PlayStatsText { get; set; } = string.Empty;
    public ObservableCollection<SessionItem> Sessions { get; } = [];
    public bool HasSessions => Sessions.Count > 0;

    [ObservableProperty] public partial InstallationItem? EditingOptions { get; set; }
    [ObservableProperty] public partial string? OptArguments { get; set; }
    [ObservableProperty] public partial string? OptWorkingDirectory { get; set; }
    [ObservableProperty] public partial bool OptRunAsAdmin { get; set; }
    [ObservableProperty] public partial string? OptGameExecutable { get; set; }

    [ObservableProperty] public partial string? CoverPath { get; set; }
    [ObservableProperty] public partial string? BackgroundPath { get; set; }
    [ObservableProperty] public partial string? LogoPath { get; set; }
    [ObservableProperty] public partial string? Description { get; set; }
    [ObservableProperty] public partial string? InfoLine { get; set; }
    [ObservableProperty] public partial string? GenresText { get; set; }
    [ObservableProperty] public partial string? MetadataStatus { get; set; }
    [ObservableProperty] public partial bool MetadataLocked { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }

    // Edit form
    [ObservableProperty] public partial bool IsEditing { get; set; }
    [ObservableProperty] public partial string EditTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial string? EditDescription { get; set; }
    [ObservableProperty] public partial string? EditDeveloper { get; set; }
    [ObservableProperty] public partial string? EditPublisher { get; set; }
    [ObservableProperty] public partial string? EditReleaseDate { get; set; }
    private (string? Dev, string? Pub, DateOnly? Date) _loaded;

    // Identification
    [ObservableProperty] public partial bool IsIdentifying { get; set; }
    [ObservableProperty] public partial string SearchTerm { get; set; } = string.Empty;
    public ObservableCollection<CatalogMatchItem> SearchResults { get; } = [];

    // Alternatives (SteamGridDB)
    [ObservableProperty] public partial bool IsChoosingCover { get; set; }
    public ObservableCollection<AlternativeImage> Alternatives { get; } = [];

    public override string Title => GameTitle;

    [ObservableProperty] public partial string GameTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsFavorite { get; set; }
    [ObservableProperty] public partial bool IsHidden { get; set; }
    [ObservableProperty] public partial bool NeedsConfirmation { get; set; }
    [ObservableProperty] public partial string StateText { get; set; } = string.Empty;
    [ObservableProperty] public partial string? ActionMessage { get; set; }

    public ObservableCollection<InstallationItem> Installations { get; } = [];
    public string Monogram => string.Concat(GameTitle.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(w => char.IsLetterOrDigit(w[0])).Take(2).Select(w => char.ToUpperInvariant(w[0])));

    public GameDetailViewModel For(Guid gameId)
    {
        _gameId = gameId;
        return this;
    }

    public override async Task LoadAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await LibraryQueries.GetGameAsync(db, _gameId, ct);
        if (game is null)
        {
            ErrorMessage = "Este jogo não está mais na biblioteca.";
            return;
        }
        GameTitle = game.Title;
        OnPropertyChanged(nameof(Monogram));
        IsFavorite = game.IsFavorite;
        IsHidden = game.IsHidden;
        NeedsConfirmation = game.NeedsConfirmation;
        StateText = game.InstallState switch
        {
            InstallState.Installed => "Instalado",
            InstallState.Missing => "Instalação não encontrada — o registro, o tempo de jogo e as capas foram mantidos",
            _ => "Estado desconhecido",
        } + $" · adicionado em {game.AddedAt.ToLocalTime():dd/MM/yyyy}";
        Installations.Clear();
        foreach (var i in game.Installations) Installations.Add(new InstallationItem(i));

        CoverPath = game.Images.GetValueOrDefault(ImageKind.Cover);
        BackgroundPath = game.Images.GetValueOrDefault(ImageKind.Background);
        LogoPath = game.Images.GetValueOrDefault(ImageKind.Logo);
        Description = game.Description;
        var info = new List<string>();
        if (game.Developer is not null) info.Add("Desenvolvedora: " + game.Developer);
        if (game.Publisher is not null && game.Publisher != game.Developer) info.Add("Distribuidora: " + game.Publisher);
        if (game.ReleaseDate is { } d) info.Add("Lançamento: " + d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        InfoLine = info.Count > 0 ? string.Join("  ·  ", info) : null;
        GenresText = game.Genres.Count > 0 ? string.Join(" · ", game.Genres) : null;
        MetadataLocked = game.MetadataLocked;
        MetadataStatus = game.MetadataFetchedAt is null && game.MetadataStatus is null
            ? "Capas e informações ainda não buscadas."
            : game.MetadataStatus + (game.MetadataFetchedAt is { } f ? $" (atualizado em {f.ToLocalTime():dd/MM/yyyy HH:mm})" : string.Empty);
        _loaded = (game.Developer, game.Publisher, game.ReleaseDate);

        PlaytimeText = PlaytimeFormat.Format(game.PlaytimeSeconds);
        PlayStatsText = game.PlayCount == 0 ? "Ainda não jogado pelo NORU"
            : $"{game.PlayCount} sessão(ões) · última vez em {game.LastPlayedAt?.ToLocalTime():dd/MM/yyyy HH:mm}";
        Sessions.Clear();
        foreach (var r in await LibraryQueries.GetSessionsAsync(db, _gameId, 15, ct)) Sessions.Add(new SessionItem(r));
        OnPropertyChanged(nameof(HasSessions));
        RefreshPlayState(game);
        IsRunningOutside = !IsRunning && !IsStarting && await play.Tracker.IsRunningUntrackedAsync(_gameId, ct);
        if (IsRunningOutside)
            PlayStatus = "Rodando — aberto fora do NORU. Clique em \"Contar tempo\" para o NORU acompanhar a partir de agora.";
        var emu = await emulators.GetGameEmulationAsync(_gameId, ct);
        IsEmulated = emu is not null;
        EmulatorChoices.Clear();
        if (emu is not null)
        {
            EmulationConsole = emu.ConsoleName;
            EmulationRom = emu.RomPath;
            EmulationRomMissing = !emu.RomExists;
            EmulationIsOverride = emu.IsOverride;
            foreach (var c in emu.Choices) EmulatorChoices.Add(c);
            SelectedEmulator = EmulatorChoices.FirstOrDefault(c => c.ConfigId == emu.SelectedConfigId);
        }
        OnPropertyChanged(nameof(HasNoEmulator));
        if (string.IsNullOrEmpty(SearchTerm)) SearchTerm = game.Title;

        if (!_subscribed)
        {
            downloads.GameUpdated += OnGameUpdated;
            play.SessionChanged += OnSessionChanged;
            _subscribed = true;
        }
    }

    private void RefreshPlayState(GameDetail? game = null)
    {
        var active = play.Tracker.Active.FirstOrDefault(a => a.GameId == _gameId);
        IsStarting = active?.Phase == SessionPhase.Starting;
        IsRunning = active?.Phase == SessionPhase.Running;
        if (game is not null)
            CanPlay = !game.NeedsConfirmation && game.Installations.Any(i => i.Status != InstallationStatus.Missing);
        if (active is not null)
            PlayStatus = IsRunning ? $"Rodando desde {active.DetectedAt?.ToLocalTime():HH:mm}. Fechar o NORU não fecha o jogo."
                                   : active.StartingText;
    }

    private async void OnSessionChanged(object? sender, ActiveSession e)
    {
        if (e.GameId != _gameId) return;
        if (e.Phase == SessionPhase.Ended)
        {
            PlayStatus = e.EndReason switch
            {
                SessionEndReason.Exited => $"Sessão encerrada: {PlaytimeFormat.Format(e.DurationSeconds)} jogados.",
                SessionEndReason.NotDetected => e.NotDetectedText,
                _ => "Sessão encerrada.",
            };
            try { await LoadAsync(CancellationToken.None); }
            catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
            {
                logger.LogWarning(ex, "Reload after session end failed");
            }
        }
        else
        {
            RefreshPlayState();
        }
    }

    [RelayCommand]
    private async Task PlayAsync()
    {
        IsBusy = true;
        try
        {
            var result = await play.Tracker.LaunchAsync(_gameId);
            PlayStatus = result.Outcome == LaunchOutcome.AlreadyRunning
                ? result.Message + " Use \"Voltar ao jogo\" para trazê-lo para a frente."
                : result.Message;
            if (result.Outcome == LaunchOutcome.AlreadyRunning) IsRunning = true;
            IsRunningOutside = false;
            RefreshPlayState();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            logger.LogError(ex, "Play failed for {GameId}", _gameId);
            PlayStatus = "Não foi possível iniciar. O erro foi registrado no log.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BringToFront()
    {
        if (!play.Tracker.BringToFront(_gameId))
            PlayStatus = "Não encontrei a janela do jogo (ele pode estar minimizado na bandeja ou em tela cheia em outro monitor).";
    }

    [RelayCommand]
    private void EditLaunchOptions(InstallationItem? item)
    {
        if (item is not { CanEditLaunchOptions: true }) return;
        OptArguments = item.Row.Arguments;
        OptWorkingDirectory = item.Row.WorkingDirectory;
        OptRunAsAdmin = item.Row.RunAsAdmin;
        OptGameExecutable = item.Row.GameExecutablePath;
        EditingOptions = item;
    }

    [RelayCommand] private void CancelLaunchOptions() => EditingOptions = null;

    [RelayCommand]
    private void PickWorkingDirectory()
    {
        var dir = dialogs.PickFolder();
        if (dir is not null) OptWorkingDirectory = dir;
    }

    [RelayCommand]
    private void PickGameExecutable()
    {
        var exe = dialogs.PickExecutable(Path.GetDirectoryName(OptGameExecutable ?? EditingOptions?.Row.ExecutablePath));
        if (exe is not null) OptGameExecutable = exe;
    }

    [RelayCommand]
    private async Task SaveLaunchOptionsAsync()
    {
        if (EditingOptions is null) return;
        var error = await launchOptions.UpdateAsync(EditingOptions.Id, OptArguments, OptWorkingDirectory, OptRunAsAdmin, OptGameExecutable);
        if (error is not null)
        {
            ActionMessage = error;
            return;
        }
        EditingOptions = null;
        ActionMessage = OptRunAsAdmin
            ? "Opções salvas. O Windows vai pedir permissão de administrador ao iniciar."
            : "Opções de inicialização salvas.";
        await LoadAsync(CancellationToken.None);
    }

    private async void OnGameUpdated(object? sender, Guid id)
    {
        if (id != _gameId) return;
        try { await LoadAsync(CancellationToken.None); }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            logger.LogWarning(ex, "Reload after metadata update failed");
        }
    }

    public void Dispose()
    {
        if (_subscribed)
        {
            downloads.GameUpdated -= OnGameUpdated;
            play.SessionChanged -= OnSessionChanged;
        }
        _subscribed = false;
    }

    // ---------- Art and information (Phase 3) ----------

    [RelayCommand]
    private void RefreshMetadata()
    {
        var queued = downloads.Manager.Enqueue(_gameId, GameTitle, new RefreshOptions(ReplaceAutomaticImages: false));
        ActionMessage = queued ? "Busca de capas e informações adicionada à fila (veja em Downloads)." : "Este jogo já está na fila de downloads.";
    }

    [RelayCommand]
    private async Task ChooseImageFileAsync(string? kindName)
    {
        if (!Enum.TryParse<ImageKind>(kindName, out var kind)) return;
        var file = dialogs.PickImage();
        if (file is null) return;
        await GuardAsync(async () =>
        {
            await metadata.SetUserImageAsync(_gameId, kind, file);
            ActionMessage = "Imagem definida. Atualizações automáticas não vão substituí-la.";
        });
    }

    [RelayCommand]
    private async Task ShowAlternativesAsync()
    {
        if (!await metadata.HasSteamGridDbKeyAsync())
        {
            ActionMessage = "Para ver capas alternativas, informe a sua chave de API do SteamGridDB em Configurações → Capas e metadados.";
            return;
        }
        await GuardAsync(async () =>
        {
            var list = await metadata.GetAlternativesAsync(_gameId, ImageKind.Cover);
            Alternatives.Clear();
            foreach (var a in list.Take(24)) Alternatives.Add(new AlternativeImage(a));
            IsChoosingCover = true;
            ActionMessage = list.Count == 0 ? "O SteamGridDB não tem capas para este jogo (ou ele não foi identificado)." : null;
        });
    }

    [RelayCommand]
    private async Task PickAlternativeAsync(AlternativeImage? alt)
    {
        if (alt is null) return;
        await GuardAsync(async () =>
        {
            var ok = await metadata.ApplyRemoteImageAsync(_gameId, ImageKind.Cover, alt.Asset.Url, Noru.Core.Domain.ImageSource.SteamGridDb);
            IsChoosingCover = false;
            ActionMessage = ok ? "Capa escolhida." : "A imagem não está mais disponível.";
        });
    }

    [RelayCommand] private void CloseAlternatives() => IsChoosingCover = false;

    [RelayCommand]
    private void StartEdit()
    {
        EditTitle = GameTitle;
        EditDescription = Description;
        EditDeveloper = _loaded.Dev;
        EditPublisher = _loaded.Pub;
        EditReleaseDate = _loaded.Date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        IsEditing = true;
    }

    [RelayCommand] private void CancelEdit() => IsEditing = false;

    [RelayCommand]
    private async Task SaveEditAsync()
    {
        DateOnly? date = null;
        if (!string.IsNullOrWhiteSpace(EditReleaseDate))
        {
            if (!DateOnly.TryParseExact(EditReleaseDate.Trim(), ["dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                ActionMessage = "Data inválida. Use o formato dd/mm/aaaa.";
                return;
            }
            date = parsed;
        }
        if (string.IsNullOrWhiteSpace(EditTitle))
        {
            ActionMessage = "O título não pode ficar vazio.";
            return;
        }
        await GuardAsync(async () =>
        {
            await metadata.UpdateDetailsAsync(_gameId, EditTitle, EditDescription, EditDeveloper, EditPublisher, date);
            IsEditing = false;
            ActionMessage = "Informações salvas. Atualizações automáticas não vão sobrescrevê-las.";
        });
    }

    [RelayCommand]
    private Task UnlockAsync() => GuardAsync(async () =>
    {
        await metadata.UnlockDetailsAsync(_gameId);
        ActionMessage = "As informações voltarão a ser atualizadas automaticamente na próxima busca.";
    });

    [RelayCommand] private void StartIdentify() { IsIdentifying = true; SearchResults.Clear(); }
    [RelayCommand] private void CancelIdentify() => IsIdentifying = false;

    [RelayCommand]
    private Task SearchCatalogAsync() => GuardAsync(async () =>
    {
        SearchResults.Clear();
        foreach (var m in (await metadata.SearchCatalogAsync(SearchTerm)).Take(20)) SearchResults.Add(new CatalogMatchItem(m));
        ActionMessage = SearchResults.Count == 0 ? "Nada encontrado. Tente outro nome (em inglês costuma funcionar melhor)." : null;
    });

    [RelayCommand]
    private Task ApplyIdentityAsync(CatalogMatchItem? item) => item is null ? Task.CompletedTask : GuardAsync(async () =>
    {
        var result = await metadata.SetIdentityAsync(_gameId, item.Match);
        IsIdentifying = false;
        ActionMessage = result.Success ? $"Identificado como \"{item.Match.Name}\". {result.Status}" : result.Status;
    });

    private async Task GuardAsync(Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
            await LoadAsync(CancellationToken.None);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Network action failed for game {GameId}", _gameId);
            ActionMessage = "Falha de rede. Verifique a conexão e tente de novo.";
        }
        catch (RateLimitedException ex)
        {
            ActionMessage = ex.Message;
        }
        catch (InvalidDataException ex)
        {
            ActionMessage = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            logger.LogError(ex, "Metadata action failed for game {GameId}", _gameId);
            ActionMessage = "A operação falhou. O erro foi registrado no log.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand] private void Back() => navigation.GoBack();

    [RelayCommand]
    private Task ToggleFavoriteAsync() => RunAsync(() => manager.SetFavoriteAsync(_gameId, !IsFavorite), IsFavorite ? "Removido dos favoritos." : "Adicionado aos favoritos.");

    [RelayCommand]
    private Task ToggleHiddenAsync() => RunAsync(() => manager.SetHiddenAsync(_gameId, !IsHidden), IsHidden ? "O jogo voltou a aparecer na biblioteca." : "Jogo ocultado. Veja-o no filtro \"Ocultos\".");

    [RelayCommand]
    private Task ConfirmAsync() => RunAsync(() => manager.ConfirmAsync(_gameId), "Confirmado: o jogo agora aparece na biblioteca.");

    [RelayCommand]
    private async Task FixPathAsync(InstallationItem? item)
    {
        if (item is null) return;
        var exe = dialogs.PickExecutable(item.Row.InstallPath);
        if (exe is null) return;
        await RunAsync(() => manager.FixPathAsync(item.Id, exe), "Caminho corrigido. As próximas varreduras vão preservá-lo.");
    }

    [RelayCommand]
    private void OpenFolder(InstallationItem? item)
    {
        if (item is not { HasFolder: true }) return;
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { item.Row.InstallPath! }, UseShellExecute = false });
    }

    [RelayCommand]
    private async Task RemoveRecordAsync()
    {
        var message = $"Remover \"{GameTitle}\" da biblioteca do NORU?\n\n" +
                      "Somente o registro no NORU será excluído. Nenhum arquivo, pasta, save ou instalação será apagado, " +
                      "e o jogo continua disponível no launcher original.\n\n" +
                      "As próximas varreduras não vão adicioná-lo de novo (é possível desfazer em Configurações → Biblioteca).";
        if (!dialogs.Confirm("Remover da biblioteca", message)) return;
        var result = await manager.RemoveRecordAsync(_gameId);
        if (result.Success) navigation.GoBack();
        else ActionMessage = result.Error;
    }

    private async Task RunAsync(Func<Task<OperationResult>> action, string successMessage)
    {
        try
        {
            var result = await action();
            ActionMessage = result.Success ? successMessage : result.Error;
            await LoadAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Library action failed for game {GameId}", _gameId);
            ActionMessage = "A operação falhou. O erro foi registrado no log.";
        }
    }
}
