namespace Noru.BigPicture;

public sealed record BigPictureGame(Guid Id, string Title, string Platforms, string? CoverPath, string? BackgroundPath, bool IsFavorite,
    bool IsInstalled, DateTimeOffset? LastPlayedAt, DateTimeOffset AddedAt, long PlaytimeSeconds, string? Description, string? Developer, string? Genres);

public sealed record PlayOutcome(bool Started, string Message);

/// <summary>What Big Picture needs from the rest of NORU (library, launcher). Implemented by the app, so this module
/// does not reference other modules.</summary>
public interface IBigPictureHost
{
    Task<IReadOnlyList<BigPictureGame>> GetGamesAsync(CancellationToken ct);
    Task<bool> SetFavoriteAsync(Guid gameId, bool favorite, CancellationToken ct);
    /// <summary>Starts the game (or follows it if already open). Never closes anything.</summary>
    Task<PlayOutcome> PlayAsync(Guid gameId, CancellationToken ct);
    /// <summary>The game was seen open. False while it is only starting.</summary>
    bool IsRunning(Guid gameId);
    /// <summary>What to tell the player about the latest launch (starting, waiting for Steam, did not open); null when there is nothing.</summary>
    string? LaunchNotice { get; }
    bool BringToFront(Guid gameId);
    /// <summary>Raised (on any thread) when a game starts or stops.</summary>
    event EventHandler? SessionsChanged;
}
