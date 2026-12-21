using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Noru.Launcher.Platform;

/// <summary>What Steam is doing with a launch request that has not become a running game yet.</summary>
public enum SteamLaunchState { None, WaitingEula, WaitingOption, WaitingUser, Failed }

/// <summary>Steam's progress for a launch NORU requested. Best effort: None whenever it cannot be known.</summary>
public interface ISteamLaunchProgress
{
    SteamLaunchState Read(int appId, DateTimeOffset since);
}

/// <summary>
/// Reads (never writes) the end of Steam's logs/console_log.txt, where Steam records each launch step. The format is not
/// documented by Valve, so it only improves messages and ends a launch Steam itself reported as failed; detecting the
/// game never depends on it.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class SteamLaunchLog : ISteamLaunchProgress
{
    private const int TailBytes = 256 * 1024;

    public SteamLaunchState Read(int appId, DateTimeOffset since)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam", writable: false);
            if (key?.GetValue("SteamPath") is not string steam) return SteamLaunchState.None;
            var path = Path.Combine(steam, "logs", "console_log.txt");
            if (!File.Exists(path)) return SteamLaunchState.None;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > TailBytes) file.Seek(-TailBytes, SeekOrigin.End);
            using var reader = new StreamReader(file, Encoding.UTF8);
            return Parse(reader.ReadToEnd(), appId, since.ToLocalTime().DateTime);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return SteamLaunchState.None;
        }
    }

    /// <summary>The last launch step logged for the game since the request (log times are local, whole seconds).</summary>
    public static SteamLaunchState Parse(string log, int appId, DateTime sinceLocal)
    {
        ArgumentNullException.ThrowIfNull(log);
        var from = sinceLocal.AddTicks(-(sinceLocal.Ticks % TimeSpan.TicksPerSecond));
        var state = SteamLaunchState.None;
        foreach (Match m in Step().Matches(log))
        {
            if (!int.TryParse(m.Groups["app"].Value, CultureInfo.InvariantCulture, out var app) || app != appId) continue;
            if (!DateTime.TryParseExact(m.Groups["time"].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) || time < from) continue;
            var step = m.Groups["step"].Value;
            state = step.StartsWith("failed", StringComparison.Ordinal) || step.StartsWith("changed task to Failed", StringComparison.Ordinal) ? SteamLaunchState.Failed
                : !step.StartsWith("waiting for user response to ", StringComparison.Ordinal) ? SteamLaunchState.None
                : step.Contains("ShowEula", StringComparison.Ordinal) ? SteamLaunchState.WaitingEula
                : step.Contains("ShowLaunchOption", StringComparison.Ordinal) ? SteamLaunchState.WaitingOption
                : step.Contains("CreatingProcess", StringComparison.Ordinal) ? SteamLaunchState.None // answered by Steam itself
                : SteamLaunchState.WaitingUser;
        }
        return state;
    }

    [GeneratedRegex(@"^\[(?<time>[\d\- :]{19})\] GameAction \[AppID (?<app>\d+), ActionID \d+\] : LaunchApp (?<step>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex Step();
}
