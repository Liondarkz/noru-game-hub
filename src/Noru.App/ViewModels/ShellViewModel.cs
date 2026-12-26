using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Noru.App.ViewModels;

public sealed class NavItem(string key, string label, string icon, Func<IServiceProvider, PageViewModel> factory)
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public string Icon { get; } = icon;
    public Func<IServiceProvider, PageViewModel> Factory { get; } = factory;
}

/// <summary>Navigation used by pages (game details, scan reports...).</summary>
public interface INavigationService
{
    void NavigateTo(string key);
    void ShowGame(Guid gameId);
    void ShowScanHistory();
    void ShowUpdate();
    void ShowAddGame();
    void GoBack();
}

public sealed partial class ShellViewModel : ObservableObject, IDisposable, INavigationService
{
    private NavItem? _backTarget;

    private readonly IServiceProvider _services;
    private readonly ILogger<ShellViewModel> _logger;
    private CancellationTokenSource? _loadCts;

    public ShellViewModel(IServiceProvider services, ILogger<ShellViewModel> logger, Noru.App.Services.PlayService play,
        Noru.App.Services.UpdateMonitor updates)
    {
        Updates = updates;
        Play = play;
        _services = services;
        _logger = logger;
        NavItems =
        [
            new("home", "Início", "\uE80F", sp => sp.GetRequiredService<HomeViewModel>()),
            new("library", "Minha Biblioteca", "\uE8F1", sp => sp.GetRequiredService<LibraryViewModel>().WithMode(LibraryMode.All)),
            new("emulators", "Emuladores", "\uE7FC", sp => sp.GetRequiredService<EmulatorsViewModel>()),
            new("favorites", "Favoritos", "\uE734", sp => sp.GetRequiredService<LibraryViewModel>().WithMode(LibraryMode.Favorites)),
            new("recent", "Recentemente jogados", "\uE81C", sp => sp.GetRequiredService<LibraryViewModel>().WithMode(LibraryMode.Recent)),
            new("tv", "Jogar na TV", "\uE7F4", sp => sp.GetRequiredService<TvViewModel>()),
            new("downloads", "Downloads", "\uE896", sp => sp.GetRequiredService<DownloadsViewModel>()),
            new("settings", "Configurações", "\uE713", sp => sp.GetRequiredService<SettingsViewModel>()),
        ];
    }

    public ObservableCollection<NavItem> NavItems { get; }

    /// <summary>Footer "Jogando: X" indicator.</summary>
    public Noru.App.Services.PlayService Play { get; }

    /// <summary>Sidebar notice of a new version.</summary>
    public Noru.App.Services.UpdateMonitor Updates { get; }

    [ObservableProperty]
    public partial NavItem? SelectedItem { get; set; }

    [ObservableProperty]
    public partial PageViewModel? CurrentPage { get; set; }

    /// <summary>A page opened from another one (a game, add game, reports, update): "back" leaves it.</summary>
    public bool InSubPage => CurrentPage is GameDetailViewModel or ScanHistoryViewModel or UpdateViewModel or AddGameViewModel;

    public string VersionText { get; } = $"v{typeof(ShellViewModel).Assembly.GetName().Version?.ToString(3)}";

    /// <summary>Opens the full-screen TV/controller interface (Phase 7).</summary>
    [RelayCommand]
    private Task OpenBigPicture() => _services.GetRequiredService<Noru.App.Services.BigPictureLauncher>().OpenAsync();

    partial void OnSelectedItemChanged(NavItem? value)
    {
        if (value is not null) _ = NavigateAsync(value);
    }

    public void Dispose()
    {
        // Registered as ShellViewModel and INavigationService: the container disposes it twice.
        var cts = Interlocked.Exchange(ref _loadCts, null);
        if (cts is null) return;
        cts.Cancel();
        cts.Dispose();
    }

    public void NavigateTo(string key)
    {
        var item = NavItems.First(n => n.Key == key);
        if (ReferenceEquals(item, SelectedItem)) _ = NavigateAsync(item); // re-selecting reloads (e.g. back to library)
        else SelectedItem = item;
    }

    public void ShowGame(Guid gameId)
    {
        _backTarget = SelectedItem;
        _ = ShowPageAsync(_services.GetRequiredService<GameDetailViewModel>().For(gameId), "game");
    }

    public void ShowScanHistory()
    {
        _backTarget = SelectedItem;
        _ = ShowPageAsync(_services.GetRequiredService<ScanHistoryViewModel>(), "scan-history");
    }

    [RelayCommand]
    public void ShowUpdate()
    {
        _backTarget = SelectedItem;
        _ = ShowPageAsync(_services.GetRequiredService<UpdateViewModel>(), "update");
    }

    public void ShowAddGame()
    {
        _backTarget = SelectedItem;
        _ = ShowPageAsync(_services.GetRequiredService<AddGameViewModel>(), "add-game");
    }

    public void GoBack() => NavigateTo(_backTarget?.Key ?? "library");

    private Task NavigateAsync(NavItem item) => ShowPageAsync(item.Factory(_services), item.Key);

    private async Task ShowPageAsync(PageViewModel page, string key)
    {
        if (_loadCts is not null) await _loadCts.CancelAsync();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        if (CurrentPage is IDisposable previous && !ReferenceEquals(previous, page)) previous.Dispose();
        CurrentPage = page;
        page.IsLoading = true;
        try
        {
            await page.LoadAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Navigated away.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load page {PageKey}", key);
            page.ErrorMessage = "Não foi possível carregar esta seção. O erro foi registrado no log.";
        }
        finally
        {
            page.IsLoading = false;
        }
    }
}
