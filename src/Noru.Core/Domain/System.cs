namespace Noru.Core.Domain;

public class SettingEntry
{
    public required string Key { get; set; }
    public required string ValueJson { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Secret value protected with DPAPI (current user scope). Never logged (ADR-006).</summary>
public class SecretEntry
{
    public required string Key { get; set; }
    public required byte[] ProtectedValue { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class DiagnosticEvent
{
    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public DiagnosticLevel Level { get; set; }
    public required string Category { get; set; }
    public required string Message { get; set; }
    public Guid? GameId { get; set; }
    public string? DataJson { get; set; }
}
