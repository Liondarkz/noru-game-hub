using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Noru.App.Services;
using Noru.Core.Domain;
using Noru.Database;
using Noru.Database.Queries;
using Noru.Launcher.Sessions;
using Noru.GameScanner.Library;

namespace Noru.App.ViewModels;

public enum LibraryMode { All, Favorites, Recent }

public sealed record FilterOption(string Label, LibraryFilter Filter);
public sealed record PlatformOption(string Label, string? Key);

/// <summary>Library, Favorites and Recently played: real queries against the database, scan and manual add.</summary>
public sealed partial class LibraryViewModel(
    IDbContextFactory<NoruDbContext> factory,
    LibraryScanService scanService,
    LibraryManager manager,
    IDialogService dialogs,
    INavigationService navigation,
    DownloadsMonitor downloads,
    PlayService play) : PageViewModel, IDisposable
{
    private List<GameTileViewModel> _all = [];
    private bool _loaded;

    public LibraryMode Mode { get; private set; }
    public LibraryScanService Scan => scanService;
    public bool ShowLibraryTools => Mode == LibraryMode.All;

    public override string Title => Mode switch
    {
        LibraryMode.Favorites => "Favoritos",
        LibraryMode.Recent => "Recentemente jogados",
        _ => "Minha Biblioteca",
    };

    public string EmptyText => Mode switch
    {
        LibraryMode.Favorites => "Nenhum favorito ainda. Abra um jogo e marque-o como favorito.",
        LibraryMode.Recent => "Nenhum jogo iniciado pelo NORU ainda.",
        _ when SelectedFilter?.Filter is not (null or LibraryFilter.All) || SelectedPlatform?.Key is not null => "Nenhum jogo corresponde a este filtro.",
        _ => "Nenhum jogo na biblioteca. Clique em \"Procurar jogos\" para detectar Steam, Epic, GOG, Ubisoft, EA, Battle.net, Xbox, Riot e Rockstar, ou adicione um executável manualmente.",
    };

    public IReadOnlyList<FilterOption> Filters { get; } =
    [
        new("Todos", LibraryFilter.All),
        new("Instalados", LibraryFilter.Installed),
        new("Não encontrados", LibraryFilter.Missing),
        new("Aguardando confirmação", LibraryFilter.NeedsConfirmation),
        new("Ocultos", LibraryFilter.Hidden),
    ];

    public ObservableCollection<PlatformOption> Platforms { get; } = [new("Todas as plataformas", null)];
    public ObservableCollection<GameTileViewModel> Games { get; } = [];

    [ObservableProperty] public partial string SearchText { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial string CountText { get; set; } = string.Empty;
    [ObservableProperty] public partial FilterOption? SelectedFilter { get; set; }
    [ObservableProperty] public partial PlatformOption? SelectedPlatform { get; set; }
    [ObservableProperty] public partial GameTileViewModel? SelectedGame { get; set; }
    [ObservableProperty] public partial int PendingConfirmation { get; set; }
    [ObservableProperty] public partial string? ActionMessage { get; set; }

    public bool HasPendingConfirmation => PendingConfirmation > 0 && SelectedFilter?.Filter != LibraryFilter.NeedsConfirmation;
    public string PendingConfirmationText => PendingConfirmation == 1
        ? "1 jogo foi detectado com identificação incerta e aguarda sua confirmação."
        : $"{PendingConfirmation} jogos foram detectados com identificação incerta e aguardam sua confirmação.";

    public LibraryViewModel WithMode(LibraryMode mode)
    {
        Mode = mode;
        return this;
    }

    public override async Task LoadAsync(CancellationToken ct)
    {
        if (!_loaded)
        {
            _loaded = true;
            SelectedFilter = Filters[0];
            SelectedPlatform = Platforms[0];
            scanService.ScanCompleted += OnScanCompleted;
            downloads.GameUpdated += OnGameUpdated;
            play.SessionChanged += OnSessionChanged;
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var filter = Mode switch
        {
            LibraryMode.Favorites => LibraryFilter.Favorites,
            LibraryMode.Recent => LibraryFilter.Recent,
            _ => SelectedFilter?.Filter ?? LibraryFilter.All,
        };
        var rows = await LibraryQueries.GetGamesAsync(db, filter, Mode == LibraryMode.All ? SelectedPlatform?.Key : null, ct);
        _all = rows.Select(r => new GameTileViewModel(r.Id, r.Title, string.Join(" · ", r.Platforms), r.IsFavorite, r.LastPlayedAt,
            r.InstallState, r.NeedsConfirmation, r.CoverPath)).ToList();
        GameTileViewModel.RefreshRunning(_all, play.Tracker.Active);
        PendingConfirmation = await LibraryQueries.CountNeedsConfirmationAsync(db, ct);

        var usedPlatforms = await db.GameInstallations.AsNoTracking().Select(i => i.Platform!.Key).Distinct().ToListAsync(ct);
        var names = await db.Platforms.AsNoTracking().Where(p => usedPlatforms.Contains(p.Key)).OrderBy(p => p.Name).Select(p => new { p.Key, p.Name }).ToListAsync(ct);
        var selectedKey = SelectedPlatform?.Key;
        if (Platforms.Count - 1 != names.Count || names.Any(n => Platforms.All(p => p.Key != n.Key)))
        {
            while (Platforms.Count > 1) Platforms.RemoveAt(1);
            foreach (var n in names) Platforms.Add(new PlatformOption(n.Name, n.Key));
            SelectedPlatform = Platforms.FirstOrDefault(p => p.Key == selectedKey) ?? Platforms[0];
        }
        ApplyFilter();
    }

    private void OnScanCompleted(object? sender, Noru.GameScanner.Engine.ScanSummary e) => _ = ReloadAsync();

    private async void OnGameUpdated(object? sender, Guid gameId)
    {
        var tile = _all.FirstOrDefault(t => t.Id == gameId);
        if (tile is null) return;
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            tile.CoverPath = (await LibraryQueries.GetSelectedCoversAsync(db, [gameId])).GetValueOrDefault(gameId);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            ErrorMessage = "Não foi possível atualizar a capa.";
        }
    }

    /// <summary>Round button in the middle of a cover: plays without opening the game's page.</summary>
    [RelayCommand]
    private async Task PlayAsync(GameTileViewModel? tile)
    {
        if (tile is { CanPlay: true }) ActionMessage = await play.PlayOrReturnAsync(tile.Id, tile.Title);
    }

    private void OnSessionChanged(object? sender, ActiveSession e)
    {
        GameTileViewModel.RefreshRunning(_all, play.Tracker.Active);
        ActionMessage = PlayService.Describe(e);
    }

    private async Task ReloadAsync()
    {
        try { await LoadAsync(CancellationToken.None); }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            ErrorMessage = "Não foi possível atualizar a lista.";
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(PendingConfirmation) or nameof(SelectedFilter))
        {
            OnPropertyChanged(nameof(HasPendingConfirmation));
            OnPropertyChanged(nameof(PendingConfirmationText));
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedFilterChanged(FilterOption? oldValue, FilterOption? newValue)
    {
        if (oldValue is not null && newValue is not null) _ = ReloadAsync();
    }

    partial void OnSelectedPlatformChanged(PlatformOption? oldValue, PlatformOption? newValue)
    {
        if (oldValue is not null && newValue is not null && oldValue.Key != newValue.Key) _ = ReloadAsync();
    }

    partial void OnSelectedGameChanged(GameTileViewModel? value)
    {
        if (value is not null) navigation.ShowGame(value.Id);
    }

    [RelayCommand]
    private async Task ScanAsync() => await scanService.RunAsync(ScanTrigger.Manual);

    [RelayCommand]
    private void ShowReports() => navigation.ShowScanHistory();

    [RelayCommand]
    private void ShowPendingConfirmation() => SelectedFilter = Filters.First(f => f.Filter == LibraryFilter.NeedsConfirmation);

    [RelayCommand]
    private async Task AddGameAsync()
    {
        var exe = dialogs.PickExecutable();
        if (exe is null) return;
        var result = await manager.AddManualExecutableAsync(exe, null, null);
        if (result.Success)
        {
            ActionMessage = "Jogo adicionado.";
            await ReloadAsync();
        }
        else
        {
            ActionMessage = result.Error;
            if (result.GameId is { } id && dialogs.Confirm("Jogo já existe", $"{result.Error}\n\nAbrir a página desse jogo?")) navigation.ShowGame(id);
        }
    }

    private void ApplyFilter()
    {
        var term = SearchText.Trim();
        var filtered = term.Length == 0
            ? _all
            : _all.Where(g => g.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase)).ToList();
        Games.Clear();
        foreach (var g in filtered) Games.Add(g);
        IsEmpty = _all.Count == 0;
        OnPropertyChanged(nameof(EmptyText));
        CountText = _all.Count == 1 ? "1 jogo" : $"{_all.Count} jogos";
    }

    public void Dispose()
    {
        scanService.ScanCompleted -= OnScanCompleted;
        downloads.GameUpdated -= OnGameUpdated;
        play.SessionChanged -= OnSessionChanged;
    }
}
