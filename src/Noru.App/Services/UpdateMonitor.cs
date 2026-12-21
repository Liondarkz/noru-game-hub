using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Updates;

namespace Noru.App.Services;

/// <summary>Notice of a new version and, only after the user's click, its download and installation.</summary>
public sealed partial class UpdateMonitor : ObservableObject, IDisposable
{
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan RecheckInterval = TimeSpan.FromHours(3); // the service itself asks at most once a day

    private readonly UpdateService _updates;
    private readonly PlayService _play;
    private readonly IAppPaths _paths;
    private readonly ILogger<UpdateMonitor> _logger;
    private readonly CancellationTokenSource _cts = new();
    private bool _dismissed;

    public UpdateMonitor(UpdateService updates, PlayService play, IAppPaths paths, ILogger<UpdateMonitor> logger)
    {
        _updates = updates;
        _play = play;
        _paths = paths;
        _logger = logger;
        _play.PropertyChanged += OnPlayChanged;
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNotice), nameof(NoticeText), nameof(NewsText), nameof(CanInstall), nameof(HowText))]
    public partial AvailableUpdate? Update { get; set; }

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(InstallCommand))] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }

    /// <summary>Sidebar notice: never while a game is open or starting.</summary>
    public bool ShowNotice => Update is not null && !_dismissed && _play.NowPlaying is null;

    public string NoticeText => $"Versão {Update?.VersionText} disponível";
    public string NewsText => string.IsNullOrWhiteSpace(Update?.Notes) ? "Veja as novidades na página de download." : Update.Notes;

    /// <summary>NORU updates itself only where its own installer put it; portable copies and development builds go to the page.</summary>
    public bool CanInstall => Update?.InstallerUrl is not null && IsInstalled;

    private bool IsInstalled => !_paths.IsPortable && File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public string HowText => CanInstall
        ? "O NORU baixa a versão nova, confere o arquivo, fecha, instala e abre de novo. Sua biblioteca e seu tempo de jogo são mantidos."
        : _paths.IsPortable
            ? "Você usa a versão portátil: baixe o novo arquivo portatil.zip, extraia e copie a sua pasta Data para dentro da pasta nova."
            : "Baixe a versão nova na página de download.";

    public async Task RunAsync()
    {
        try
        {
            _updates.CleanUp();
            await Task.Delay(FirstCheckDelay, _cts.Token);
            while (true)
            {
                if (!IsBusy) await CheckAsync(force: false);
                await Task.Delay(RecheckInterval, _cts.Token);
            }
        }
        catch (OperationCanceledException) { /* NORU is closing */ }
        catch (Exception ex) { _logger.LogError(ex, "Update checks stopped"); }
    }

    /// <summary>Returns the text to show when the user asked for the check.</summary>
    public async Task<string> CheckAsync(bool force)
    {
        var result = await _updates.CheckAsync(force, _cts.Token);
        if (result.Update is { } found)
        {
            if (force || found.Version != Update?.Version) _dismissed = false;
            Update = found;
            OnPropertyChanged(nameof(ShowNotice));
        }
        return result.Outcome switch
        {
            UpdateCheckOutcome.Available => $"A versão {result.Update!.VersionText} está disponível.",
            UpdateCheckOutcome.UpToDate => "Você já tem a versão mais nova.",
            _ => "Não foi possível consultar o GitHub agora. Confira a internet e tente de novo.",
        };
    }

    [RelayCommand]
    private void Dismiss()
    {
        _dismissed = true;
        OnPropertyChanged(nameof(ShowNotice));
    }

    [RelayCommand]
    private void OpenPage()
    {
        if (Update is { } u) Process.Start(new ProcessStartInfo(u.PageUrl) { UseShellExecute = true })?.Dispose();
    }

    private bool CanStartInstall() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanStartInstall))]
    private async Task InstallAsync()
    {
        if (Update is not { } update || !CanInstall) return;
        if (GameOpen()) return;
        IsBusy = true;
        Progress = 0;
        Message = "Baixando…";
        try
        {
            var installer = await _updates.DownloadInstallerAsync(update, new Progress<double>(p => Progress = p * 100), _cts.Token);
            if (GameOpen()) return; // a game was opened during the download
            Message = "Instalando. O NORU vai fechar e abrir de novo…";
            // The installer waits for this process to end, replaces the program and opens it again (/noruupdate=1).
            Process.Start(new ProcessStartInfo(installer)
            {
                UseShellExecute = false,
                ArgumentList = { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", "/noruupdate=1" },
            })?.Dispose();
            _logger.LogInformation("Installing update {Version}; closing", update.VersionText);
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { /* NORU is closing */ }
        catch (UpdateVerificationException ex)
        {
            Message = ex.Message + " Nada foi instalado.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _logger.LogWarning(ex, "Update {Version} failed", update.VersionText);
            Message = "Não foi possível baixar ou abrir a atualização. Nada foi instalado; tente de novo ou use a página de download.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool GameOpen()
    {
        if (_play.Tracker.Active.Count == 0) return false;
        Message = "Há um jogo aberto. Feche o jogo e clique em Atualizar de novo.";
        return true;
    }

    private void OnPlayChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayService.NowPlaying)) OnPropertyChanged(nameof(ShowNotice));
    }

    public void Dispose()
    {
        _play.PropertyChanged -= OnPlayChanged;
        _cts.Cancel();
        _cts.Dispose();
    }
}
