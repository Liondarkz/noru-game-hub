namespace Noru.Core.Scanning;

/// <summary>A game installation found by a provider. Providers only read; they never modify anything on disk.</summary>
public sealed record DiscoveredGame
{
    public required string PlatformKey { get; init; }
    /// <summary>Stable id inside the platform (Steam AppId, Epic AppName, AUMID...).</summary>
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public string? InstallPath { get; init; }
    public string? ExecutablePath { get; init; }
    public string? WorkingDirectory { get; init; }
    public string? Arguments { get; init; }
    public string? LaunchUri { get; init; }
    /// <summary>0..1. Below <see cref="ScanThresholds.MinimumConfidence"/> the user must confirm.</summary>
    public double Confidence { get; init; } = 1.0;
    public string? SourcePath { get; init; }
}

public static class ScanThresholds
{
    public const double MinimumConfidence = 0.6;
}

/// <summary>
/// Result of one provider. <see cref="Complete"/> = false means the provider failed or could not read its sources:
/// the engine must then NOT mark that platform's games as missing.
/// </summary>
public sealed record ProviderScanResult(
    string PlatformKey,
    bool LauncherDetected,
    bool Complete,
    IReadOnlyList<DiscoveredGame> Games,
    IReadOnlyList<string> Notes)
{
    public static ProviderScanResult NotInstalled(string key) => new(key, false, true, [], []);
    public static ProviderScanResult Failed(string key, string note) => new(key, true, false, [], [note]);
}

public sealed record ScanFolder(string Path, bool Recursive);

/// <summary>Inputs shared by all providers.</summary>
public sealed record ScanRequest(IReadOnlyList<ScanFolder> UserFolders);

public interface IGameLibraryProvider
{
    string PlatformKey { get; }
    Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct);
}
