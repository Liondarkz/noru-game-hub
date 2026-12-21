namespace Noru.Core.Domain;

public class StreamingDevice
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? OperatingSystem { get; set; }
    public string? OperatingSystemVersion { get; set; }
    public string? IpAddress { get; set; }
    public int? MaxWidth { get; set; }
    public int? MaxHeight { get; set; }
    /// <summary>Semicolon separated, e.g. "30;60".</summary>
    public string? SupportedFps { get; set; }
    public bool? SupportsH264 { get; set; }
    public bool? SupportsHevc { get; set; }
    public bool? SupportsAv1 { get; set; }
    public string? MoonlightClient { get; set; }
    public string? ControllerType { get; set; }
    public int? EthernetMbps { get; set; }
    public CompatibilityStatus CompatibilityStatus { get; set; }
    public DateTimeOffset? LastCheckedAt { get; set; }
}

public class StreamingProfile
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int Fps { get; set; }
    public int BitrateKbps { get; set; }
    public int MinBitrateKbps { get; set; }
    public int MaxBitrateKbps { get; set; }
    public CodecPreference CodecPreference { get; set; }
    public CodecPreference FallbackCodec { get; set; }
    public string Encoder { get; set; } = "amdvce";
    public int AudioChannels { get; set; } = 2;
    public bool IsDefault { get; set; }
}

public class SunshineAppLink
{
    public Guid GameId { get; set; }
    public Game? Game { get; set; }
    public required string SunshineAppName { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
    public string? LastSyncHash { get; set; }
}
