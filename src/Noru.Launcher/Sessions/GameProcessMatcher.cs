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

    /// <summary>
    /// The game behind a launcher: its executable, plus anything in the game's own folder (some games start a second process),
    /// unless the launcher lives in that folder too.
    /// </summary>
    public static IReadOnlyList<RunningProcess> MatchGame(IEnumerable<RunningProcess> processes, string gameExe, string? launcherExe)
    {
        var folder = PathNormalizer.IsSameOrInside(launcherExe, Path.GetDirectoryName(gameExe)) ? null : Path.GetDirectoryName(gameExe);
        return processes.Where(p => p.ImagePath is not null && !IsHelper(p.Name) &&
            (PathNormalizer.Key(p.ImagePath) == PathNormalizer.Key(gameExe) || (folder is not null && PathNormalizer.IsSameOrInside(p.ImagePath, folder)))).ToList();
    }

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
