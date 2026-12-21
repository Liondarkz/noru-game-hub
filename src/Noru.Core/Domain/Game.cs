namespace Noru.Core.Domain;

/// <summary>The logical game: metadata, art, playtime. Independent of where it is installed (ADR-008).</summary>
public class Game
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Title { get; set; }
    public string SortTitle { get; set; } = string.Empty;
    /// <summary>Lowercase, punctuation-free title used for duplicate detection.</summary>
    public string NormalizedTitle { get; set; } = string.Empty;
    /// <summary>Identification was not reliable: the user must confirm before the game appears in the library.</summary>
    public bool NeedsConfirmation { get; set; }
    public string? OriginalTitle { get; set; }
    public string? Description { get; set; }
    public string? Developer { get; set; }
    public string? Publisher { get; set; }
    public DateOnly? ReleaseDate { get; set; }
    public bool IsFavorite { get; set; }
    public bool IsHidden { get; set; }
    public InstallState InstallState { get; set; }
    public long PlaytimeSeconds { get; set; }
    public int PlayCount { get; set; }
    public DateTimeOffset? LastPlayedAt { get; set; }
    public DateTimeOffset AddedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public int? ConsoleId { get; set; }
    public GameConsole? Console { get; set; }
    /// <summary>When true, automatic metadata refresh must not overwrite user edits.</summary>
    public bool MetadataLocked { get; set; }
    public int? SteamGridDbId { get; set; }
    /// <summary>Steam AppId used as metadata identity (own Steam games, or a non-Steam game matched to the Steam catalog).</summary>
    public int? SteamAppId { get; set; }
    /// <summary>Last successful metadata/art fetch; null = never fetched (eligible for automatic download).</summary>
    public DateTimeOffset? MetadataFetchedAt { get; set; }
    /// <summary>Human-readable outcome of the last fetch (e.g. "Steam", "sem fontes"), shown on the game page.</summary>
    public string? MetadataStatus { get; set; }

    public List<GameInstallation> Installations { get; set; } = [];
    public List<GameImage> Images { get; set; } = [];
    public List<GameGenre> Genres { get; set; } = [];
    public List<PlaySession> Sessions { get; set; } = [];
}

/// <summary>One installation of a game on one platform. Identity = (PlatformId, ExternalId).</summary>
public class GameInstallation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GameId { get; set; }
    public Game? Game { get; set; }
    public int PlatformId { get; set; }
    public Platform? Platform { get; set; }
    /// <summary>Steam AppId, Epic AppName, Xbox AUMID, Ubisoft id, manual fingerprint...</summary>
    public required string ExternalId { get; set; }
    public string? InstallPath { get; set; }
    public string? ExecutablePath { get; set; }
    /// <summary>When <see cref="ExecutablePath"/> is a launcher: the game it opens. Only this one counts as playing.</summary>
    public string? GameExecutablePath { get; set; }
    public string? WorkingDirectory { get; set; }
    public string? Arguments { get; set; }
    public bool RunAsAdmin { get; set; }
    public string? LaunchUri { get; set; }
    public InstallationStatus Status { get; set; }
    /// <summary>0..1 identification confidence; below threshold requires user confirmation.</summary>
    public double Confidence { get; set; } = 1.0;
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public long? LastScanRunId { get; set; }
    /// <summary>Manifest/registry location the installation was read from (diagnostics only).</summary>
    public string? SourcePath { get; set; }
    /// <summary>True when the user corrected paths by hand: scans must not overwrite them.</summary>
    public bool UserEdited { get; set; }
}

public class GameImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GameId { get; set; }
    public Game? Game { get; set; }
    public ImageKind Kind { get; set; }
    public ImageSource Source { get; set; }
    public string? SourceUrl { get; set; }
    public required string LocalPath { get; set; }
    public string? Sha256 { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsSelected { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}

public class PlaySession
{
    public long Id { get; set; }
    public Guid GameId { get; set; }
    public Game? Game { get; set; }
    public Guid? InstallationId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public long DurationSeconds { get; set; }
    public PlayMode Mode { get; set; }
    public SessionEndReason EndReason { get; set; }
}
