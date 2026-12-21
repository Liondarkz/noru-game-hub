using Noru.Core.Scanning;
using Noru.Launcher.Platform;

namespace Noru.Launcher.Sessions;

/// <summary>Decides which running processes belong to a game (never assumes the launched process is the game).</summary>
public static class GameProcessMatcher
{
    private static readonly string[] HelperFragments =
    [
        "crashhandler", "crashreport", "crashpad", "crash_reporter", "bugreport", "errorreport",
        "uninstall", "unins0", "vc_redist", "vcredist", "dxsetup", "dotnetfx", "prereq", "easyanticheat_setup", "eac_setup",
        // Xbox/GDK activation helper: lives in the game's Content folder but can wait idle without the game opening.
        "gamelaunchhelper",
    ];

    public static bool IsHelper(string name) =>
        HelperFragments.Any(f => name.Contains(f, StringComparison.OrdinalIgnoreCase));

    /// <summary>Processes whose image is inside the installation folder (helpers excluded), plus the launched pid when it qualifies.</summary>
    public static IReadOnlyList<RunningProcess> Match(IEnumerable<RunningProcess> processes, string? installPath, int? launchedPid, bool trustLaunchedPid)
    {
        var root = PathNormalizer.Clean(installPath);
        return processes.Where(p =>
                !IsHelper(p.Name) &&
                ((root is not null && p.ImagePath is not null && PathNormalizer.IsSameOrInside(p.ImagePath, root)) ||
                 (trustLaunchedPid && launchedPid == p.Pid)))
            .ToList();
    }
}
