using Noru.Launcher;
using Noru.Launcher.Platform;
using Noru.Launcher.Sessions;
using Shouldly;
using Xunit;

namespace Noru.UnitTests.Launcher;

public sealed class SteamLaunchLogTests
{
    private const string Log = """
        [2026-12-20 22:14:45] GameAction [AppID 10, ActionID 5] : LaunchApp changed task to Failed with ""
        [2026-12-20 23:19:31] ExecuteSteamURL: "steam://rungameid/10"
        [2026-12-20 23:19:31] GameAction [AppID 10, ActionID 6] : LaunchApp changed task to ShowEula with ""
        [2026-12-20 23:19:31] GameAction [AppID 10, ActionID 6] : LaunchApp waiting for user response to ShowEula ""
        [2026-12-20 23:19:32] GameAction [AppID 20, ActionID 7] : LaunchApp waiting for user response to ShowLaunchOption ""
        [2026-12-20 23:19:33] GameAction [AppID 30, ActionID 8] : LaunchApp waiting for user response to ShowLaunchOption ""
        [2026-12-20 23:19:35] GameAction [AppID 30, ActionID 8] : LaunchApp continues with user response "0"
        [2026-12-20 23:19:36] GameAction [AppID 40, ActionID 9] : LaunchApp failed with AppError_5 with ""
        [2026-12-20 23:19:36] GameAction [AppID 40, ActionID 9] : LaunchApp changed task to Failed with ""
        """;

    [Theory]
    [InlineData(10, SteamLaunchState.WaitingEula)]
    [InlineData(20, SteamLaunchState.WaitingOption)]
    [InlineData(30, SteamLaunchState.None)] // answered
    [InlineData(40, SteamLaunchState.Failed)]
    [InlineData(1, SteamLaunchState.None)]
    public void Last_step_since_the_request_wins(int appId, SteamLaunchState expected) =>
        SteamLaunchLog.Parse(Log, appId, new DateTime(2026, 12, 20, 23, 19, 31, 500)).ShouldBe(expected);

    [Fact]
    public void Older_launches_are_ignored() =>
        SteamLaunchLog.Parse(Log, 10, new DateTime(2026, 12, 20, 23, 20, 0)).ShouldBe(SteamLaunchState.None);
}

public sealed class LaunchPlannerTests
{
    [Fact]
    public void Steam_uses_official_uri()
    {
        var plan = LaunchPlanner.Create("steam://rungameid/413150", null, null, null, false, out var error).ShouldNotBeNull();
        error.ShouldBeNull();
        plan.Kind.ShouldBe(LaunchKind.Uri);
        plan.Target.ShouldBe("steam://rungameid/413150");
    }

    [Fact]
    public void Store_app_is_activated_by_aumid()
    {
        var plan = LaunchPlanner.Create(@"shell:AppsFolder\Microsoft.Lovika_8wekyb3d8bbwe!Game", null, null, null, false, out _).ShouldNotBeNull();
        plan.Kind.ShouldBe(LaunchKind.PackagedApp);
        plan.Target.ShouldBe("Microsoft.Lovika_8wekyb3d8bbwe!Game");
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("http://example.com/x")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    public void Unknown_schemes_are_refused(string uri)
    {
        LaunchPlanner.Create(uri, null, null, null, false, out var error).ShouldBeNull();
        error.ShouldNotBeNull();
    }

    [Fact]
    public void Unknown_scheme_falls_back_to_executable()
    {
        var plan = LaunchPlanner.Create("http://x", @"C:\Games\G\game.exe", null, null, false, out _).ShouldNotBeNull();
        plan.Kind.ShouldBe(LaunchKind.Executable);
    }

    [Fact]
    public void Executable_with_arguments_directory_and_admin()
    {
        var plan = LaunchPlanner.Create(null, @"C:\Riot Games\Riot Client\RiotClientServices.exe", " --launch-product=league_of_legends ", null, true, out _).ShouldNotBeNull();
        plan.Kind.ShouldBe(LaunchKind.Executable);
        plan.Arguments.ShouldBe("--launch-product=league_of_legends");
        plan.WorkingDirectory.ShouldBe(@"C:\Riot Games\Riot Client");
        plan.RunAsAdmin.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\Games\G\readme.txt")]
    public void Missing_or_non_exe_target_fails(string? exe)
    {
        LaunchPlanner.Create(null, exe, null, null, false, out var error).ShouldBeNull();
        error.ShouldNotBeNullOrWhiteSpace();
    }
}

public sealed class LaunchCommandTests
{
    [Fact]
    public void Parses_launch_and_tv()
    {
        var id = Guid.NewGuid();
        LaunchCommand.TryParse(["--launch", id.ToString(), "--tv"], out var parsed, out var tv).ShouldBeTrue();
        parsed.ShouldBe(id);
        tv.ShouldBeTrue();
    }

    [Theory]
    [InlineData("--launch")]
    [InlineData("--launch", "not-a-guid")]
    [InlineData("--tv")]
    public void Rejects_incomplete_commands(params string[] args) => LaunchCommand.TryParse(args, out _, out _).ShouldBeFalse();
}

public sealed class GameProcessMatcherTests
{
    private static readonly RunningProcess[] Processes =
    [
        new(1, "Stardew Valley", @"D:\SteamLibrary\steamapps\common\Stardew Valley\Stardew Valley.exe"),
        new(2, "UnityCrashHandler64", @"D:\SteamLibrary\steamapps\common\Stardew Valley\UnityCrashHandler64.exe"),
        new(3, "Stardew Valley Mod", @"D:\SteamLibrary\steamapps\common\Stardew Valley Expanded\x.exe"),
        new(4, "RiotClientServices", @"C:\Riot Games\Riot Client\RiotClientServices.exe"),
        new(5, "system", null),
    ];

    [Fact]
    public void Matches_only_processes_inside_the_install_folder_without_helpers()
    {
        var m = GameProcessMatcher.Match(Processes, @"D:\SteamLibrary\steamapps\common\Stardew Valley", null, false);
        m.Select(p => p.Pid).ShouldBe([1]); // not the crash handler, not the sibling folder with a longer name
    }

    [Fact]
    public void Launched_pid_counts_only_when_trusted()
    {
        GameProcessMatcher.Match(Processes, @"C:\Riot Games\League of Legends", 4, trustLaunchedPid: false).ShouldBeEmpty();
        GameProcessMatcher.Match(Processes, @"C:\XboxGames\X\Content", 4, trustLaunchedPid: true).Select(p => p.Pid).ShouldBe([4]);
    }

    [Fact]
    public void No_install_path_matches_nothing() => GameProcessMatcher.Match(Processes, null, null, false).ShouldBeEmpty();
}
