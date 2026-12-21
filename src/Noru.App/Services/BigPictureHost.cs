using Microsoft.EntityFrameworkCore;
using Noru.BigPicture;
using Noru.Core.Domain;
using Noru.Database;
using Noru.GameScanner.Library;
using Noru.Launcher.Sessions;

namespace Noru.App.Services;

/// <summary>Gives Big Picture the library and the launcher without the BigPicture module referencing them.</summary>
public sealed class BigPictureHost : IBigPictureHost, IDisposable
{
    private readonly IDbContextFactory<NoruDbContext> _factory;
    private readonly LibraryManager _library;
    private readonly GameSessionTracker _tracker;

    public BigPictureHost(IDbContextFactory<NoruDbContext> factory, LibraryManager library, GameSessionTracker tracker)
    {
        _factory = factory;
        _library = library;
        _tracker = tracker;
        _tracker.SessionChanged += OnSessionChanged;
    }

    public event EventHandler? SessionsChanged;

    private void OnSessionChanged(object? sender, ActiveSession e) => Notify(e);

    private void Notify(ActiveSession e)
    {
        LaunchNotice = PlayService.Describe(e);
        SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public string? LaunchNotice { get; private set; }

    public async Task<IReadOnlyList<BigPictureGame>> GetGamesAsync(CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var rows = await Noru.Database.Queries.LibraryQueries.GetTvGamesAsync(db, ct);
        return rows.Select(r => new BigPictureGame(r.Id, r.Title, r.Platforms, r.CoverPath, r.BackgroundPath, r.IsFavorite, true,
            r.LastPlayedAt, r.AddedAt, r.PlaytimeSeconds, r.Description, r.Developer, r.Genres)).ToList();
    }

    public async Task<bool> SetFavoriteAsync(Guid gameId, bool favorite, CancellationToken ct) =>
        (await _library.SetFavoriteAsync(gameId, favorite, ct)).Success;

    public async Task<PlayOutcome> PlayAsync(Guid gameId, CancellationToken ct)
    {
        var result = await _tracker.LaunchAsync(gameId, PlayMode.Local, ct);
        if (result.Outcome == LaunchOutcome.AlreadyRunning) _tracker.BringToFront(gameId);
        return new PlayOutcome(result.Outcome != LaunchOutcome.Failed, result.Message);
    }

    public bool IsRunning(Guid gameId) => _tracker.Active.Any(a => a.GameId == gameId && a.Phase == SessionPhase.Running);

    public bool BringToFront(Guid gameId) => _tracker.BringToFront(gameId);

    public void Dispose() => _tracker.SessionChanged -= OnSessionChanged;
}
