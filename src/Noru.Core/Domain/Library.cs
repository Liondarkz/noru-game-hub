namespace Noru.Core.Domain;

public class LibraryFolder
{
    public int Id { get; set; }
    public required string Path { get; set; }
    public LibraryFolderKind Kind { get; set; }
    public bool Recursive { get; set; } = true;
    public bool Enabled { get; set; } = true;
}

public class ScanRun
{
    public long Id { get; set; }
    public ScanTrigger Trigger { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public ScanStatus Status { get; set; }
    public int Found { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Moved { get; set; }
    public int Missing { get; set; }
    public int Errors { get; set; }
    /// <summary>Per-provider notes (launcher not found, provider failed...), one per line.</summary>
    public string? Notes { get; set; }
    public List<ScanRunItem> Items { get; set; } = [];
}

public class ScanRunItem
{
    public long Id { get; set; }
    public long ScanRunId { get; set; }
    public ScanRun? ScanRun { get; set; }
    public Guid? InstallationId { get; set; }
    public Guid? GameId { get; set; }
    public string? PlatformKey { get; set; }
    public string? Title { get; set; }
    public ScanItemAction Action { get; set; }
    public string? Detail { get; set; }
}

/// <summary>
/// An installation the user removed from the library ("excluir somente o registro").
/// Scans skip it so it does not come back; nothing on disk is touched.
/// </summary>
public class IgnoredInstallation
{
    public int Id { get; set; }
    public int PlatformId { get; set; }
    public required string ExternalId { get; set; }
    public string? Title { get; set; }
    public DateTimeOffset IgnoredAt { get; set; }
}
