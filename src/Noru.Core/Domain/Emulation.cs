namespace Noru.Core.Domain;

/// <summary>An emulator installed by the user. NORU never ships emulators, ROMs or BIOS.</summary>
public class Emulator
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string ExecutablePath { get; set; }
    public string? ProfileKey { get; set; }
    public string? Version { get; set; }
    public string? Notes { get; set; }
    public List<EmulatorConsoleConfig> ConsoleConfigs { get; set; } = [];
}

public class EmulatorConsoleConfig
{
    public int Id { get; set; }
    public int EmulatorId { get; set; }
    public Emulator? Emulator { get; set; }
    public int ConsoleId { get; set; }
    public GameConsole? Console { get; set; }
    public string ArgumentsTemplate { get; set; } = "\"{rom}\"";
    public string Extensions { get; set; } = string.Empty;
    /// <summary>Semicolon separated directories.</summary>
    public string RomDirectories { get; set; } = string.Empty;
    public string? BiosPath { get; set; }
    public bool IsDefault { get; set; }
}

/// <summary>Reference to a ROM file. Removing it from the library never deletes the file.</summary>
public class Rom
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GameId { get; set; }
    public Game? Game { get; set; }
    public int ConsoleId { get; set; }
    public GameConsole? Console { get; set; }
    public required string FilePath { get; set; }
    public long FileSize { get; set; }
    public string? Crc32 { get; set; }
    public int? EmulatorConfigOverrideId { get; set; }
}

public class ControllerMapping
{
    public int Id { get; set; }
    public required string DeviceId { get; set; }
    public ControllerMappingScope Scope { get; set; }
    public string MappingJson { get; set; } = "{}";
}
