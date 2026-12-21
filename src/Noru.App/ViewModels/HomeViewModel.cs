using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Noru.App.Services;
using Noru.Core.Domain;
using Noru.Database;
using Noru.Launcher.Sessions;

namespace Noru.App.ViewModels;

public sealed record StatTile(string Label, string Value);

public sealed partial class HomeViewModel(IDbContextFactory<NoruDbContext> factory, LibraryScanService scanService, DownloadsMonitor downloads, PlayService play,
    INavigationService navigation) : PageViewModel, IDisposable
{
    private bool _subscribed;

    public override string Title => "Início";

    public ObservableCollection<StatTile> Stats { get; } = [];
    public ObservableCollection<GameTileViewModel> ContinuePlaying { get; } = [];
    public ObservableCollection<GameTileViewModel> RecentlyAdded { get; } = [];

    [ObservableProperty]
    public partial bool LibraryIsEmpty { get; set; }

    public override async Task LoadAsync(CancellationToken ct)
    {
        if (!_subscribed)
        {
            _subscribed = true;
            scanService.ScanCompleted += OnScanCompleted; // refresh after the startup scan
            downloads.GameUpdated += OnGameUpdated;
            play.SessionChanged += OnSessionChanged;
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var visible = db.Games.AsNoTracking().Where(g => !g.IsHidden && !g.NeedsConfirmation);

        var total = await visible.CountAsync(ct);
        var installed = await visible.CountAsync(g => g.InstallState == InstallState.Installed, ct);
        var favorites = await visible.CountAsync(g => g.IsFavorite, ct);
        var platforms = await db.GameInstallations.AsNoTracking().Select(i => i.PlatformId).Distinct().CountAsync(ct);
        var totalSeconds = await visible.SumAsync(g => g.PlaytimeSeconds, ct);

        Stats.Clear();
        Stats.Add(new StatTile("Jogos na biblioteca", total.ToString(System.Globalization.CultureInfo.CurrentCulture)));
        Stats.Add(new StatTile("Instalados", installed.ToString(System.Globalization.CultureInfo.CurrentCulture)));
        Stats.Add(new StatTile("Favoritos", favorites.ToString(System.Globalization.CultureInfo.CurrentCulture)));
        Stats.Add(new StatTile("Plataformas", platforms.ToString(System.Globalization.CultureInfo.CurrentCulture)));
        Stats.Add(new StatTile("Tempo de jogo", Noru.App.Services.PlaytimeFormat.Format(totalSeconds)));

        var recent = await visible.Where(g => g.LastPlayedAt != null).OrderByDescending(g => g.LastPlayedAt).Take(12)
            .Select(g => new { g.Id, g.Title, g.IsFavorite, g.LastPlayedAt, g.InstallState }).ToListAsync(ct);
        var added = await visible.OrderByDescending(g => g.AddedAt).Take(12)
            .Select(g => new { g.Id, g.Title, g.IsFavorite, g.LastPlayedAt, g.InstallState }).ToListAsync(ct);
        var covers = await Noru.Database.Queries.LibraryQueries.GetSelectedCoversAsync(db, recent.Select(g => g.Id).Concat(added.Select(g => g.Id)).ToList(), ct);
        ContinuePlaying.Clear();
        foreach (var g in recent) ContinuePlaying.Add(new GameTileViewModel(g.Id, g.Title, string.Empty, g.IsFavorite, g.LastPlayedAt, g.InstallState, coverPath: covers.GetValueOrDefault(g.Id)));

        RecentlyAdded.Clear();
        foreach (var g in added) RecentlyAdded.Add(new GameTileViewModel(g.Id, g.Title, string.Empty, g.IsFavorite, g.LastPlayedAt, g.InstallState, coverPath: covers.GetValueOrDefault(g.Id)));

        LibraryIsEmpty = total == 0;
        RefreshRunning();
    }

    /// <summary>Outcome of the last click on a cover (starting, or why it could not start).</summary>
    [ObservableProperty] public partial string? PlayMessage { get; set; }

    /// <summary>Click on a cover: plays the game, or returns to it when it is already open.</summary>
    [RelayCommand]
    private async Task PlayAsync(GameTileViewModel? tile)
    {
        if (tile is null) return;
        if (tile.IsMissing) { navigation.ShowGame(tile.Id); return; }
        PlayMessage = await play.PlayOrReturnAsync(tile.Id, tile.Title);
    }

    [RelayCommand]
    private void OpenDetails(GameTileViewModel? tile)
    {
        if (tile is not null) navigation.ShowGame(tile.Id);
    }

    private void RefreshRunning() => GameTileViewModel.RefreshRunning(ContinuePlaying.Concat(RecentlyAdded), play.Tracker.Active);

    private async void OnScanCompleted(object? sender, Noru.GameScanner.Engine.ScanSummary e)
    {
        try { await LoadAsync(CancellationToken.None); }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            ErrorMessage = "Não foi possível atualizar o início.";
        }
    }

    private async void OnGameUpdated(object? sender, Guid gameId)
    {
        var tiles = ContinuePlaying.Concat(RecentlyAdded).Where(t => t.Id == gameId).ToList();
        if (tiles.Count == 0) return;
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var cover = (await Noru.Database.Queries.LibraryQueries.GetSelectedCoversAsync(db, [gameId])).GetValueOrDefault(gameId);
            foreach (var t in tiles) t.CoverPath = cover;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            ErrorMessage = "Não foi possível atualizar a capa.";
        }
    }

    private async void OnSessionChanged(object? sender, ActiveSession e)
    {
        PlayMessage = PlayService.Describe(e);
        if (e.Phase == SessionPhase.Starting) { RefreshRunning(); return; }
        try { await LoadAsync(CancellationToken.None); } // "Continuar jogando" and play time
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            ErrorMessage = "Não foi possível atualizar o início.";
        }
    }

    public void Dispose()
    {
        scanService.ScanCompleted -= OnScanCompleted;
        downloads.GameUpdated -= OnGameUpdated;
        play.SessionChanged -= OnSessionChanged;
    }
}
