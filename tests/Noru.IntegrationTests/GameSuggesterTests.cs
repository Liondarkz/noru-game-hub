using Noru.GameScanner.Library;
using Shouldly;

namespace Noru.IntegrationTests;

/// <summary>The decision "does this look like a game?" on real folders.</summary>
public sealed class GameSuggesterTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "noru-it", Guid.NewGuid().ToString("N"))).FullName;

    private string Touch(string relative)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    private static ShortcutItem Link(string title, string target, string? args = null) => new(title, target, args, null, ShortcutOrigin.Desktop);

    private static List<GameSuggestion> Pick(ShortcutItem[] links, string[]? recorded = null, KnownGame[]? known = null, string[]? titles = null, string[]? dismissed = null) =>
        GameSuggester.Pick(links, recorded ?? [], known ?? [], titles ?? [], dismissed ?? []);

    [Fact]
    public void Launchers_and_engine_files_are_suggested_and_common_programs_are_not()
    {
        var silver = Touch(@"Silver Palace\SilverLauncher.exe");
        var unity = Touch(@"Unity Game\Jogo.exe");
        Touch(@"Unity Game\UnityPlayer.dll");
        var unreal = Touch(@"Unreal Game\Jogo2.exe");
        Touch(@"Unreal Game\Jogo2\Binaries\Win64\Jogo2-Win64-Shipping.exe");
        var editor = Touch(@"Editor\editor.exe");
        Touch(@"Editor\resources\app.asar");
        var overlay = Touch(@"Overlay\Overlay.exe");
        Touch(@"Overlay\resources\app.asar");
        Touch(@"Overlay\resources\binaries\steam_api64.dll");
        var tool = Touch(@"Versions\JogoStudioInstaller.exe");
        Touch(@"Versions\v1\UnityPlayer.dll");
        var store = Touch(@"Epic\EpicGamesLauncher.exe");

        Pick([Link("Silver Palace", silver), Link("Um", unity), Link("Dois", unreal), Link("Editor", editor), Link("Overlay", overlay), Link("Studio", tool), Link("Epic", store)])
            .Select(s => s.Item.Title).ShouldBe(["Dois", "Silver Palace", "Um"]);
    }

    [Fact]
    public void A_game_seen_by_Windows_behind_a_launcher_is_one_suggestion_that_counts_the_game()
    {
        var launcher = Touch(@"Silver\launcher.exe");
        var game = Touch(@"Silver\Game\Silver.exe");
        var s = Pick([Link("Silver Palace", launcher)], [game]).ShouldHaveSingleItem();
        s.Item.Title.ShouldBe("Silver Palace");
        s.GameExecutable.ShouldBe(game);
    }

    [Fact]
    public void A_game_seen_by_Windows_without_a_shortcut_is_suggested_unless_a_store_handles_it()
    {
        var lone = Touch(@"Solto\Meu_Jogo.exe");
        var steam = Touch(@"steamapps\common\X\X.exe");
        var s = Pick([], [lone, steam]).ShouldHaveSingleItem();
        s.Item.Title.ShouldBe("Meu Jogo");
        s.Item.Origin.ShouldBe("Visto pelo Windows");
    }

    [Fact]
    public void Known_removed_and_dismissed_games_do_not_come_back()
    {
        var a = Touch(@"A\ALauncher.exe");
        var b = Touch(@"B\BLauncher.exe");
        var c = Touch(@"C\CLauncher.exe");
        var d = Touch(@"D\bin\DLauncher.exe");
        ShortcutItem[] links = [Link("Jogo A", a), Link("Jogo B", b), Link("Jogo C", c), Link("Jogo D", d)];
        Pick(links).Count.ShouldBe(4);
        Pick(links, known: [new(Path.GetDirectoryName(a), a, null, true), new(Path.Combine(_root, "D"), null, null, false)],
            titles: ["JOGO B"], dismissed: [new GameSuggestion(links[2], null).Key]).ShouldBeEmpty();
    }

    [Fact]
    public void One_launcher_can_still_offer_its_other_game()
    {
        var hub = Touch(@"Hub\launcher.exe");
        Pick([Link("Jogo 1", hub, "--game=1"), Link("Jogo 2", hub, "--game=2")], known: [new(Path.GetDirectoryName(hub), hub, "--game=1", true)])
            .ShouldHaveSingleItem().Item.Title.ShouldBe("Jogo 2");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
