namespace Noru.Core.Domain;

/// <summary>A game source (store/launcher, manual or emulated). Seeded by migration.</summary>
public class Platform
{
    public int Id { get; set; }
    public required string Key { get; set; }
    public required string Name { get; set; }
    public PlatformKind Kind { get; set; }
}

/// <summary>Console category for emulation. Seeded by migration; categories do not imply compatibility.</summary>
public class GameConsole
{
    public int Id { get; set; }
    public required string Key { get; set; }
    public required string Manufacturer { get; set; }
    public required string Name { get; set; }
    /// <summary>Semicolon separated list, e.g. ".nes;.zip".</summary>
    public string DefaultExtensions { get; set; } = string.Empty;
    public bool IsUserDefined { get; set; }
}

public class Genre
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public List<GameGenre> Games { get; set; } = [];
}

public class GameGenre
{
    public Guid GameId { get; set; }
    public Game? Game { get; set; }
    public int GenreId { get; set; }
    public Genre? Genre { get; set; }
}
