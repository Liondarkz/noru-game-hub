using System.IO;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.App.Services;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Database;
using Noru.GameScanner.Library;
using System.Collections.ObjectModel;
using Noru.Settings;

namespace Noru.App.ViewModels;

public sealed partial class SettingsViewModel(
    ISettingsService settings,
    IAppPaths paths,
    StartupInfo startupInfo,
    IDbContextFactory<NoruDbContext> factory,
    LibraryManager libraryManager,
    IDialogService dialogs,
    ISecretStore secrets,
    Noru.Metadata.Sources.SteamGridDbClient gridDb,
    UpdateMonitor updates,
    INavigationService navigation,
    TrayService tray,
    QuickMenuService quickMenu,
    ILogger<SettingsViewModel> logger) : PageViewModel
{
    private MetadataSettings _metadata = new();

    [ObservableProperty] public partial bool AutoDownloadArt { get; set; } = true;
    [ObservableProperty] public partial bool MatchNonSteamGames { get; set; } = true;
    [ObservableProperty] public partial bool HasGridDbKey { get; set; }
    [ObservableProperty] public partial string? GridDbMessage { get; set; }

    /// <summary>Validates the key with SteamGridDB and stores it with DPAPI. The key is never shown again, logged or saved in plain text.</summary>
    [RelayCommand]
    private async Task SaveGridDbKeyAsync(System.Windows.Controls.PasswordBox? box)
    {
        var key = box?.Password?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            GridDbMessage = "Cole a chave no campo acima.";
            return;
        }
        GridDbMessage = "Verificando a chave com o SteamGridDB…";
        try
        {
            if (!await gridDb.ValidateKeyAsync(key, CancellationToken.None))
            {
                GridDbMessage = "O SteamGridDB recusou esta chave. Confira em steamgriddb.com → Preferências → API.";
                return;
            }
            await secrets.SetAsync(SettingKeys.SteamGridDbApiKeySecret, key);
            box!.Clear();
            HasGridDbKey = true;
            GridDbMessage = "Chave válida, salva de forma protegida (DPAPI) neste usuário do Windows.";
            logger.LogInformation("SteamGridDB key saved");
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or Noru.Metadata.Sources.RateLimitedException)
        {
            logger.LogWarning(ex, "SteamGridDB key validation failed (network)");
            GridDbMessage = "Não foi possível falar com o SteamGridDB agora (rede). A chave não foi salva.";
        }
    }

    [RelayCommand]
    private async Task RemoveGridDbKeyAsync()
    {
        await secrets.RemoveAsync(SettingKeys.SteamGridDbApiKeySecret);
        HasGridDbKey = false;
        GridDbMessage = "Chave removida.";
    }

    [ObservableProperty] public partial bool TrayOnClose { get; set; }
    [ObservableProperty] public partial bool TrayOnMinimize { get; set; }
    [ObservableProperty] public partial bool QuickMenu { get; set; } = true;
    [ObservableProperty] public partial bool NotifyUpdates { get; set; } = true;
    [ObservableProperty] public partial string? UpdateMessage { get; set; }

    [RelayCommand]
    private async Task CheckUpdatesAsync()
    {
        UpdateMessage = "Consultando…";
        UpdateMessage = await updates.CheckAsync(force: true);
        if (updates.ShowNotice) navigation.ShowUpdate();
    }

    private AppearanceSettings _appearance = new();
    private LibrarySettings _library = new();
    private DiagnosticsSettings _diagnostics = new();

    public override string Title => "Configurações";

    public IReadOnlyList<AccentOption> Accents => ThemeService.Accents;
    public IReadOnlyList<string> LogLevels => LogLevelApplier.Levels;

    [ObservableProperty] public partial AccentOption? SelectedAccent { get; set; }
    [ObservableProperty] public partial bool ReduceAnimations { get; set; }
    [ObservableProperty] public partial bool AnimatedBackground { get; set; }
    [ObservableProperty] public partial bool ShowIntro { get; set; }
    [ObservableProperty] public partial bool ScanOnStartup { get; set; }
    [ObservableProperty] public partial bool PeriodicScan { get; set; }
    [ObservableProperty] public partial bool WatchSteam { get; set; }
    [ObservableProperty] public partial int ScanIntervalHours { get; set; } = 6;
    [ObservableProperty] public partial LibraryFolder? SelectedFolder { get; set; }
    [ObservableProperty] public partial string? FolderMessage { get; set; }
    [ObservableProperty] public partial string IgnoredInfo { get; set; } = string.Empty;
    public ObservableCollection<LibraryFolder> GameFolders { get; } = [];
    public IReadOnlyList<int> IntervalOptions { get; } = [1, 3, 6, 12, 24, 48];
    [ObservableProperty] public partial string SelectedLogLevel { get; set; } = "Information";
    [ObservableProperty] public partial string? StatusMessage { get; set; }

    public string DataRoot => paths.DataRoot;
    public string DatabasePath => paths.DatabasePath;
    public string LogsDirectory => paths.LogsDirectory;
    public string ModeText => paths.IsPortable ? "Portátil (dados ao lado do executável)" : "Instalado (dados em %LOCALAPPDATA%\\NORU)";
    public string VersionText => typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "?";
    public string RuntimeText => $"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} · {Environment.OSVersion.VersionString}";

    [ObservableProperty] public partial string DatabaseInfo { get; set; } = string.Empty;
    [ObservableProperty] public partial string MigrationsInfo { get; set; } = string.Empty;

    public override async Task LoadAsync(CancellationToken ct)
    {
        _appearance = await settings.GetAsync<AppearanceSettings>(SettingKeys.Appearance, ct);
        _library = await settings.GetAsync<LibrarySettings>(SettingKeys.Library, ct);
        _diagnostics = await settings.GetAsync<DiagnosticsSettings>(SettingKeys.Diagnostics, ct);
        _metadata = await settings.GetAsync<MetadataSettings>(SettingKeys.Metadata, ct);
        AutoDownloadArt = _metadata.AutoDownload;
        MatchNonSteamGames = _metadata.MatchNonSteamGames;
        HasGridDbKey = await secrets.HasAsync(SettingKeys.SteamGridDbApiKeySecret, ct);
        var traySettings = await settings.GetAsync<TraySettings>(SettingKeys.Tray, ct);
        TrayOnClose = traySettings.KeepOnClose;
        TrayOnMinimize = traySettings.MinimizeToTray;
        QuickMenu = (await settings.GetAsync<BigPictureSettings>(SettingKeys.BigPicture, ct)).QuickMenu;
        NotifyUpdates = (await settings.GetAsync<UpdateSettings>(SettingKeys.Updates, ct)).Notify;

        SelectedAccent = Accents.FirstOrDefault(a => a.Key == _appearance.Accent) ?? Accents[0];
        ReduceAnimations = _appearance.ReduceAnimations;
        AnimatedBackground = _appearance.AnimatedBackground;
        ShowIntro = _appearance.ShowIntro;
        ScanOnStartup = _library.ScanOnStartup;
        PeriodicScan = _library.PeriodicScan;
        WatchSteam = _library.WatchSteam;
        ScanIntervalHours = IntervalOptions.Contains(_library.MinimumHoursBetweenAutomaticScans) ? _library.MinimumHoursBetweenAutomaticScans : 6;
        await LoadFoldersAsync(ct);
        SelectedLogLevel = LogLevels.Contains(_diagnostics.MinimumLogLevel) ? _diagnostics.MinimumLogLevel : "Information";

        await using var db = await factory.CreateDbContextAsync(ct);
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        var size = File.Exists(paths.DatabasePath) ? new FileInfo(paths.DatabasePath).Length / 1024.0 : 0;
        var platformCount = await db.Platforms.CountAsync(ct);
        var consoleCount = await db.Consoles.CountAsync(ct);
        DatabaseInfo = string.Create(CultureInfo.CurrentCulture, $"{size:N0} KB · {platformCount} plataformas e {consoleCount} consoles cadastrados");
        var backup = startupInfo.Database?.PreMigrationBackupPath;
        MigrationsInfo = $"{applied.Count} migração(ões) aplicada(s): {string.Join(", ", applied)}"
                         + (backup is null ? string.Empty : $"\nBackup pré-migração desta execução: {backup}");
        StatusMessage = null;
    }

    partial void OnSelectedAccentChanged(AccentOption? value)
    {
        if (value is not null) ThemeService.ApplyAccent(value.Key); // live preview
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        try
        {
            _appearance.Accent = SelectedAccent?.Key ?? "violet";
            _appearance.ReduceAnimations = ReduceAnimations;
            _appearance.AnimatedBackground = AnimatedBackground;
            _appearance.ShowIntro = ShowIntro;
            _library.ScanOnStartup = ScanOnStartup;
            _library.PeriodicScan = PeriodicScan;
            _library.WatchSteam = WatchSteam;
            _library.MinimumHoursBetweenAutomaticScans = ScanIntervalHours;
            _diagnostics.MinimumLogLevel = SelectedLogLevel;
            _metadata.AutoDownload = AutoDownloadArt;
            _metadata.MatchNonSteamGames = MatchNonSteamGames;
            await settings.SetAsync(SettingKeys.Metadata, _metadata);
            var updateSettings = await settings.GetAsync<UpdateSettings>(SettingKeys.Updates); // the check date may have changed
            updateSettings.Notify = NotifyUpdates;
            await settings.SetAsync(SettingKeys.Updates, updateSettings);
            await settings.SetAsync(SettingKeys.Tray, new TraySettings { KeepOnClose = TrayOnClose, MinimizeToTray = TrayOnMinimize });
            await tray.ApplyAsync();
            var bigPicture = await settings.GetAsync<BigPictureSettings>(SettingKeys.BigPicture); // buttons are changed in Big Picture
            bigPicture.QuickMenu = QuickMenu;
            await settings.SetAsync(SettingKeys.BigPicture, bigPicture);
            await quickMenu.ApplyAsync();

            await settings.SetAsync(SettingKeys.Appearance, _appearance);
            await settings.SetAsync(SettingKeys.Library, _library);
            await settings.SetAsync(SettingKeys.Diagnostics, _diagnostics);
            ThemeService.ApplyMotion(_appearance);
            LogLevelApplier.Apply(SelectedLogLevel);
            logger.LogInformation("Settings saved");
            StatusMessage = $"Configurações salvas às {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to save settings");
            StatusMessage = "Falha ao salvar. O erro foi registrado no log.";
        }
    }

    private async Task LoadFoldersAsync(CancellationToken ct)
    {
        GameFolders.Clear();
        foreach (var f in await libraryManager.GetFoldersAsync(ct)) GameFolders.Add(f);
        await using var db = await factory.CreateDbContextAsync(ct);
        var ignored = await db.IgnoredInstallations.CountAsync(ct);
        IgnoredInfo = ignored == 0
            ? "Nenhum jogo removido da biblioteca."
            : $"{ignored} instalação(ões) removida(s) da biblioteca por você não são readicionadas pelas varreduras.";
    }

    [RelayCommand]
    private async Task AddFolderAsync()
    {
        var folder = dialogs.PickFolder();
        if (folder is null) return;
        var result = await libraryManager.AddFolderAsync(folder);
        FolderMessage = result.Success ? "Pasta adicionada. Ela será incluída na próxima varredura." : result.Error;
        await LoadFoldersAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task RemoveFolderAsync()
    {
        if (SelectedFolder is null) return;
        await libraryManager.RemoveFolderAsync(SelectedFolder.Id);
        FolderMessage = "Pasta removida da lista (nenhum arquivo foi alterado).";
        await LoadFoldersAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task RestoreRemovedGamesAsync()
    {
        if (!dialogs.Confirm("Restaurar jogos removidos", "Permitir que os jogos que você removeu da biblioteca sejam encontrados novamente na próxima varredura?")) return;
        var n = await libraryManager.ClearIgnoredAsync();
        FolderMessage = $"{n} item(ns) liberado(s). Faça uma varredura para trazê-los de volta.";
        await LoadFoldersAsync(CancellationToken.None);
    }

    [RelayCommand]
    private void OpenDataFolder() => OpenFolder(paths.DataRoot);

    [RelayCommand]
    private void OpenLogsFolder() => OpenFolder(paths.LogsDirectory);

    private void OpenFolder(string path)
    {
        if (!Directory.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });
        logger.LogDebug("Opened folder {Path}", path);
    }
}
