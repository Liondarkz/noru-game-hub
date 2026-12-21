using Noru.Core.Scanning;
using Noru.GameScanner.Common;
using Shouldly;

namespace Noru.UnitTests.Scanner;

public class VdfParserTests
{
    [Fact]
    public void Parses_libraryfolders_with_escaped_paths_nested_blocks_and_comments()
    {
        const string text = """
            // comment
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Program Files (x86)\\Steam"
                    "apps" { "228980" "123" "413150" "456" }
                }
                "1" { "path" "D:\\SteamLibrary" "label" "" }
            }
            """;
        var root = VdfParser.Parse(text);
        var folders = root.Child("libraryfolders")!;
        folders.Child("0")!.Get("path").ShouldBe(@"C:\Program Files (x86)\Steam");
        folders.Child("0")!.Child("apps")!.Values.Keys.ShouldBe(["228980", "413150"]);
        folders.Child("1")!.Get("path").ShouldBe(@"D:\SteamLibrary");
        folders.Child("1")!.Get("label").ShouldBe(string.Empty);
    }

    [Fact]
    public void Keys_are_case_insensitive() =>
        VdfParser.Parse("\"AppState\" { \"appid\" \"10\" }").Child("appstate")!.Get("APPID").ShouldBe("10");

    [Theory]
    [InlineData("\"a\" {")]
    [InlineData("\"a\" \"unterminated")]
    [InlineData("}")]
    [InlineData("\"lonely\"")]
    public void Malformed_input_throws_FormatException(string text) =>
        Should.Throw<FormatException>(() => VdfParser.Parse(text));
}

public class NormalizerTests
{
    [Theory]
    [InlineData("ELDEN RING™", "elden ring")]
    [InlineData("Hunt: Showdown 1896", "hunt showdown 1896")]
    [InlineData("Pokémon  Édition", "pokemon edition")]
    [InlineData("CONSCRIPT: Director's Cut", "conscript directors cut")]
    [InlineData("", "")]
    public void Normalize_title(string input, string expected) => TitleNormalizer.Normalize(input).ShouldBe(expected);

    [Fact]
    public void Sort_key_drops_leading_article() => TitleNormalizer.SortKey("The Witcher 3").ShouldBe("witcher 3");

    [Fact]
    public void Path_keys_ignore_case_slashes_and_trailing_separator()
    {
        PathNormalizer.Key("c:/Games/Foo/").ShouldBe(PathNormalizer.Key(@"C:\GAMES\foo"));
        PathNormalizer.IsSameOrInside(@"C:\Games\Foo\bin", @"c:\games\foo").ShouldBeTrue();
        PathNormalizer.IsSameOrInside(@"C:\Games\Foobar", @"C:\Games\Foo").ShouldBeFalse();
    }
}

public class ExecutableValidatorTests
{
    [Theory]
    [InlineData("unins000.exe")]
    [InlineData("UnityCrashHandler64.exe")]
    [InlineData("vc_redist.x64.exe")]
    [InlineData("EasyAntiCheat_Setup.exe")]
    [InlineData("CrashReportClient.exe")]
    public void Rejects_non_game_executables(string name) => ExecutableValidator.IsExcludedName(name).ShouldBeTrue();

    [Theory]
    [InlineData("eldenring.exe")]
    [InlineData("Stardew Valley.exe")]
    [InlineData("RDR2.exe")]
    public void Accepts_game_like_names(string name) => ExecutableValidator.IsExcludedName(name).ShouldBeFalse();

    [Fact]
    public void Detects_PE_executables_and_rejects_dlls_and_text()
    {
        using var dir = new TempDir();
        ExecutableValidator.IsPeExecutable(Environment.ProcessPath!).ShouldBeTrue();
        ExecutableValidator.IsPeExecutable(typeof(object).Assembly.Location).ShouldBeFalse(); // DLL
        ExecutableValidator.IsPeExecutable(dir.Write("fake.exe", "not a binary")).ShouldBeFalse();
        ExecutableValidator.IsPeExecutable(dir.Combine("missing.exe")).ShouldBeFalse();
    }

    [Fact]
    public void Ranks_main_executable_and_skips_redistributables()
    {
        using var dir = new TempDir();
        var game = dir.CopyExe(@"Hollow Game\HollowGame.exe");
        dir.CopyExe(@"Hollow Game\_CommonRedist\vcredist\setup.exe");
        dir.CopyExe(@"Hollow Game\unins000.exe");
        dir.CopyExe(@"Hollow Game\tools\Helper.exe");

        var ranked = ExecutableValidator.RankExecutables(dir.Combine("Hollow Game"), "Hollow Game");
        ranked.Count.ShouldBe(1);
        ranked[0].Path.ShouldBe(game);
    }
}
