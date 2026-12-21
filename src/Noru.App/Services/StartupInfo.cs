using Noru.Database;

namespace Noru.App.Services;

/// <summary>Facts gathered during startup, shown in Settings &gt; Diagnóstico.</summary>
public sealed class StartupInfo
{
    public DatabaseInitResult? Database { get; set; }
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;
}
