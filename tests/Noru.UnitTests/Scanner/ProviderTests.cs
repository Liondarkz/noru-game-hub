using Microsoft.Extensions.Logging.Abstractions;
using Noru.Core.Scanning;
using Noru.GameScanner.Common;
using Noru.GameScanner.Providers;
using Shouldly;

namespace Noru.UnitTests.Scanner;

public class SteamProviderTests
{
    private static string Manifest(string appId, string name, string dir, int flags = 4) => $$"""
        "AppState"
        {
            "appid"		"{{appId}}"
            "name"		"{{name}}"
            "StateFlags"		"{{flags}}"
            "installdir"		"{{dir}}"
        }
        """;

    private static (TempDir Dir, ScanEnvironment Env) Setup()
    {
        var dir = new TempDir();
        var steam = dir.Combine("Steam");
        var lib2 = dir.Combine("SteamLibrary");
        dir.Write(@"Steam\steamapps\libraryfolders.vdf", $$"""
            "libraryfolders"
            {
                "0" { "path" "{{steam.Replace("\\", "\\\\", StringComparison.Ordinal)}}" }
                "1" { "path" "{{lib2.Replace("\\", "\\\\", StringComparison.Ordinal)}}" }
            }
            """);
        dir.Write(@"Steam\steamapps\appmanifest_413150.acf", Manifest("413150", "Stardew Valley", "Stardew Valley"));
        dir.Write(@"Steam\steamapps\appmanifest_228980.acf", Manifest("228980", "Steamworks Common Redistributables", "Steamworks Shared"));
        dir.Write(@"Steam\steamapps\common\Stardew Valley\x.txt", "");
        dir.Write(@"SteamLibrary\steamapps\appmanifest_1245620.acf", Manifest("1245620", "ELDEN RING", "ELDEN RING"));
        dir.Write(@"SteamLibrary\steamapps\common\ELDEN RING\x.txt", "");
        dir.Write(@"SteamLibrary\steamapps\appmanifest_99.acf", Manifest("99", "Updating Game", "Updating", flags: 1026));
        dir.Write(@"SteamLibrary\steamapps\appmanifest_bad.acf", "\"AppState\" {");
        var registry = new FakeRegistry().Set(RegistryRoot.CurrentUser, @"Software\Valve\Steam", "SteamPath", steam.Replace('\\', '/'));
        return (dir, new ScanEnvironment { Registry = registry, ProgramData = dir.Combine("ProgramData") });
    }

    [Fact]
    public async Task Reads_every_library_excludes_redistributables_and_flags_partial_installs()
    {
        var (dir, env) = Setup();
        using var _ = dir;
        var result = await new SteamProvider(env, NullLogger<SteamProvider>.Instance).ScanAsync(new ScanRequest([]), default);

        result.LauncherDetected.ShouldBeTrue();
        result.Complete.ShouldBeTrue();
        result.Games.Select(g => g.ExternalId).Order().ShouldBe(["1245620", "413150", "99"]);
        var elden = result.Games.Single(g => g.ExternalId == "1245620");
        elden.InstallPath.ShouldBe(dir.Combine(@"SteamLibrary\steamapps\common\ELDEN RING"));
        elden.LaunchUri.ShouldBe("steam://rungameid/1245620");
        elden.Confidence.ShouldBe(1.0);
        result.Games.Single(g => g.ExternalId == "99").Confidence.ShouldBeLessThan(ScanThresholds.MinimumConfidence);
        result.Notes.ShouldContain(n => n.Contains("appmanifest_bad.acf", StringComparison.Ordinal));
    }

    [Fact]
    public void Watcher_reports_finished_installs_and_removals_once()
    {
        var (dir, env) = Setup();
        using var _ = dir;
        var w = new SteamInstallWatcher(env);
        w.Poll().ShouldBeFalse(); // not started
        w.Start(["413150", "1245620"]);
        w.Poll().ShouldBeFalse();
        w.Poll().ShouldBeFalse(); // 99 is still downloading, bad.acf is unreadable

        dir.Write(@"SteamLibrary\steamapps\common\Updating\x.txt", "");
        dir.Write(@"SteamLibrary\steamapps\appmanifest_99.acf", Manifest("99", "Updating Game", "Updating"));
        w.Poll().ShouldBeFalse(); // must be seen twice
        w.Poll().ShouldBeTrue();
        w.Accept(w.Read());
        w.Poll().ShouldBeFalse();
        w.Poll().ShouldBeFalse();

        dir.Write(@"SteamLibrary\steamapps\appmanifest_1245620.acf", Manifest("1245620", "ELDEN RING", "ELDEN RING", flags: 1026));
        w.Poll().ShouldBeFalse();
        w.Poll().ShouldBeFalse(); // an update is not a removal

        File.Delete(dir.Combine(@"SteamLibrary\steamapps\appmanifest_99.acf"));
        w.Poll().ShouldBeFalse();
        w.Poll().ShouldBeTrue();
        w.Accept(w.Read());

        Directory.Delete(dir.Combine("SteamLibrary"), true); // disk unplugged, not uninstalled
        w.Poll().ShouldBeFalse();
        w.Poll().ShouldBeFalse();
    }

    [Fact]
    public async Task Disconnected_library_makes_result_incomplete()
    {
        var (dir, env) = Setup();
        using var _ = dir;
        Directory.Delete(dir.Combine("SteamLibrary"), true);
        var result = await new SteamProvider(env, NullLogger<SteamProvider>.Instance).ScanAsync(new ScanRequest([]), default);
        result.Complete.ShouldBeFalse(); // engine must not mark ELDEN RING missing
        result.Games.Select(g => g.ExternalId).ShouldBe(["413150"]);
    }

    [Fact]
    public async Task Not_installed_when_registry_has_no_steam()
    {
        var env = new ScanEnvironment { Registry = new FakeRegistry() };
        var result = await new SteamProvider(env, NullLogger<SteamProvider>.Instance).ScanAsync(new ScanRequest([]), default);
        result.LauncherDetected.ShouldBeFalse();
        result.Games.ShouldBeEmpty();
    }
}

public class EpicProviderTests
{
    [Fact]
    public void Parses_game_manifest_and_builds_launch_uri()
    {
        const string json = """
            { "AppName": "Fortnite", "DisplayName": "Fortnite", "InstallLocation": "C:/Epic/Fortnite",
              "LaunchExecutable": "FortniteGame/Binaries/Win64/FortniteLauncher.exe",
              "CatalogNamespace": "fn", "CatalogItemId": "4fe7", "AppCategories": ["public", "games", "applications"] }
            """;
        var g = EpicProvider.ParseItem(json, "x.item")!;
        g.ExternalId.ShouldBe("Fortnite");
        g.InstallPath.ShouldBe(@"C:\Epic\Fortnite");
        g.ExecutablePath.ShouldBe(@"C:\Epic\Fortnite\FortniteGame/Binaries/Win64/FortniteLauncher.exe");
        g.LaunchUri.ShouldBe("com.epicgames.launcher://apps/fn%3A4fe7%3AFortnite?action=launch&silent=true");
    }

    [Fact]
    public void Skips_non_game_items_like_engine_builds() =>
        EpicProvider.ParseItem("""{ "AppName": "UE_5.4", "DisplayName": "Unreal Engine", "AppCategories": ["engines"] }""", "x").ShouldBeNull();

    [Fact]
    public async Task Launcher_without_manifests_reports_zero_games()
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(dir.Combine(@"Epic\EpicGamesLauncher\Data"));
        var env = new ScanEnvironment { Registry = new FakeRegistry(), ProgramData = dir.Path };
        var result = await new EpicProvider(env, NullLogger<EpicProvider>.Instance).ScanAsync(new ScanRequest([]), default);
        result.LauncherDetected.ShouldBeTrue();
        result.Complete.ShouldBeTrue();
        result.Games.ShouldBeEmpty();
    }
}

public class RiotProviderTests
{
    [Fact]
    public async Task Reads_products_with_install_path_and_skips_region_only_settings()
    {
        using var dir = new TempDir();
        var client = dir.CopyExe(@"Riot Games\Riot Client\RiotClientServices.exe");
        Directory.CreateDirectory(dir.Combine(@"Riot Games\League of Legends"));
        dir.Write(@"ProgramData\Riot Games\RiotClientInstalls.json", $$"""{ "rc_default": "{{client.Replace('\\', '/')}}" }""");
        dir.Write(@"ProgramData\Riot Games\Metadata\league_of_legends.live\league_of_legends.live.product_settings.yaml",
            $"auto_patching_enabled_by_player: false\nproduct_install_full_path: \"{dir.Combine("Riot Games", "League of Legends").Replace('\\', '/')}\"\n");
        dir.Write(@"ProgramData\Riot Games\Metadata\league_of_legends.br1\league_of_legends.br1.product_settings.yaml", "settings:\n    locale: \"pt_BR\"\n");
        dir.Write(@"ProgramData\Riot Games\Metadata\Riot Client\Riot Client.settings.yaml", "user_data_paths: []\n");

        var env = new ScanEnvironment { Registry = new FakeRegistry(), ProgramData = dir.Combine("ProgramData") };
        var result = await new RiotProvider(env, NullLogger<RiotProvider>.Instance).ScanAsync(new ScanRequest([]), default);

        var lol = result.Games.ShouldHaveSingleItem();
        lol.Title.ShouldBe("League of Legends");
        lol.ExternalId.ShouldBe("league_of_legends.live");
        lol.ExecutablePath.ShouldBe(client);
        lol.Arguments.ShouldBe("--launch-product=league_of_legends --launch-patchline=live");
        lol.Confidence.ShouldBe(1.0);
    }
}

public class RegistryProviderTests
{
    [Fact]
    public async Task Rockstar_skips_entries_owned_by_other_stores()
    {
        var registry = new FakeRegistry()
            .Set(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Rockstar Games\Launcher", "InstallFolder", @"C:\Program Files\Rockstar Games\Launcher")
            .Set(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Rockstar Games\Red Dead Redemption 2", "InstallFolderSteam", @"D:\SteamLibrary\steamapps\common\Red Dead Redemption 2")
            .AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Rockstar Games\Rockstar Games Social Club");
        var result = await new RockstarProvider(new ScanEnvironment { Registry = registry }).ScanAsync(new ScanRequest([]), default);
        result.LauncherDetected.ShouldBeTrue();
        result.Games.ShouldBeEmpty();
        result.Notes.ShouldContain(n => n.StartsWith("Red Dead Redemption 2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ubisoft_reads_installs_and_uninstall_names()
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(dir.Combine("AC"));
        var registry = new FakeRegistry()
            .Set(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft\Launcher", "InstallDir", @"C:\Ubisoft\")
            .Set(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\720", "InstallDir", dir.Combine("AC") + "/")
            .Set(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install 720", "DisplayName", "Assassin's Creed Origins");
        var result = await new UbisoftProvider(new ScanEnvironment { Registry = registry }).ScanAsync(new ScanRequest([]), default);
        var g = result.Games.ShouldHaveSingleItem();
        g.Title.ShouldBe("Assassin's Creed Origins");
        g.LaunchUri.ShouldBe("uplay://launch/720/0");
        g.InstallPath.ShouldBe(dir.Combine("AC"));
    }

    [Fact]
    public async Task Ubisoft_installed_without_games_returns_empty_complete_result()
    {
        var registry = new FakeRegistry().Set(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft\Launcher", "InstallDir", @"C:\Ubisoft\");
        var result = await new UbisoftProvider(new ScanEnvironment { Registry = registry }).ScanAsync(new ScanRequest([]), default);
        (result.LauncherDetected, result.Complete, result.Games.Count).ShouldBe((true, true, 0));
    }

    [Fact]
    public async Task Gog_reads_games_and_skips_dlc()
    {
        using var dir = new TempDir();
        var exe = dir.CopyExe(@"Witcher\witcher3.exe");
        const string key = @"SOFTWARE\WOW6432Node\GOG.com\Games";
        var registry = new FakeRegistry()
            .Set(RegistryRoot.LocalMachine, $@"{key}\1207664643", "gameName", "The Witcher 3")
            .Set(RegistryRoot.LocalMachine, $@"{key}\1207664643", "path", dir.Combine("Witcher"))
            .Set(RegistryRoot.LocalMachine, $@"{key}\1207664643", "exe", exe)
            .Set(RegistryRoot.LocalMachine, $@"{key}\1640424747", "gameName", "Hearts of Stone")
            .Set(RegistryRoot.LocalMachine, $@"{key}\1640424747", "path", dir.Combine("Witcher"))
            .Set(RegistryRoot.LocalMachine, $@"{key}\1640424747", "dependsOn", "1207664643");
        var result = await new GogProvider(new ScanEnvironment { Registry = registry }).ScanAsync(new ScanRequest([]), default);
        var g = result.Games.ShouldHaveSingleItem();
        (g.Title, g.ExecutablePath, g.Confidence).ShouldBe(("The Witcher 3", exe, 1.0));
    }
}

public class ManualFolderProviderTests
{
    [Fact]
    public async Task Each_subfolder_with_an_executable_is_a_candidate()
    {
        using var dir = new TempDir();
        var exe = dir.CopyExe(@"Games\Cave Story\CaveStory.exe");
        dir.Write(@"Games\Docs\readme.txt", "no exe here");
        dir.CopyExe(@"Games\Tools\unins000.exe");
        var result = await new ManualFolderProvider().ScanAsync(new ScanRequest([new ScanFolder(dir.Combine("Games"), false)]), default);
        var g = result.Games.ShouldHaveSingleItem();
        g.Title.ShouldBe("Cave Story");
        g.ExecutablePath.ShouldBe(exe);
        g.ExternalId.ShouldStartWith(ManualFolderProvider.FolderPrefix);
        g.Confidence.ShouldBeLessThanOrEqualTo(0.85);
    }

    [Fact]
    public async Task Missing_folder_makes_result_incomplete()
    {
        var result = await new ManualFolderProvider().ScanAsync(new ScanRequest([new ScanFolder(@"Z:\does-not-exist-noru", false)]), default);
        result.Complete.ShouldBeFalse();
    }
}
