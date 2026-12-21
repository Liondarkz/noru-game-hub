using Noru.Infrastructure.Logging;
using Serilog.Events;

namespace Noru.App.Services;

public static class LogLevelApplier
{
    public static readonly string[] Levels = ["Verbose", "Debug", "Information", "Warning", "Error"];

    public static void Apply(string levelName)
    {
        LoggingSetup.LevelSwitch.MinimumLevel =
            Enum.TryParse<LogEventLevel>(levelName, ignoreCase: true, out var level) ? level : LogEventLevel.Information;
    }
}
