namespace Noru.Launcher;

/// <summary>Command line "--launch {gameId} [--tv]" (shortcuts, Sunshine apps in Phase 6).</summary>
public static class LaunchCommand
{
    public static bool TryParse(IReadOnlyList<string> args, out Guid gameId, out bool tv)
    {
        ArgumentNullException.ThrowIfNull(args);
        gameId = Guid.Empty;
        tv = args.Any(a => string.Equals(a, "--tv", StringComparison.OrdinalIgnoreCase));
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], "--launch", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(args[i + 1], out gameId))
                return true;
        }
        return false;
    }
}
