using Noru.Emulators.Detection;
using Noru.Emulators.Profiles;
using Noru.Emulators.Roms;
using Noru.Metadata.Sources;
using Shouldly;
using Xunit;

namespace Noru.UnitTests.Emulators;

public sealed class ArgumentTemplateTests
{
    [Theory]
    [InlineData("{rom}", null)]
    [InlineData("-batch -fullscreen -- {rom}", null)]
    [InlineData("", "vazios")]
    [InlineData("-f -g", "{rom}")]
    [InlineData("-f \"{rom}", "aspas")]
    [InlineData("{rom} {bios}", "{bios}")]
    public void Validate_reports_problems_in_portuguese(string template, string? expected)
    {
        var msg = ArgumentTemplate.Validate(template);
        if (expected is null) msg.ShouldBeNull();
        else msg.ShouldNotBeNull().ShouldContain(expected);
    }

    [Fact]
    public void Tokenize_groups_quoted_text_and_keeps_empty_quotes()
    {
        ArgumentTemplate.Tokenize("-L \"C:\\My Cores\\x.dll\"  {rom} \"\"").ShouldBe(["-L", @"C:\My Cores\x.dll", "{rom}", ""]);
    }

    [Fact]
    public void Expand_keeps_a_rom_path_with_spaces_as_one_argument()
    {
        var rom = @"D:\ROMs\PS2\Shadow of the Colossus (USA).iso";
        var args = ArgumentTemplate.Expand("-batch -fullscreen -- {rom}", rom, @"C:\Emus\PCSX2\pcsx2-qt.exe");
        args.ShouldBe(["-batch", "-fullscreen", "--", rom]);
        ArgumentTemplate.ToCommandLine(args).ShouldBe("-batch -fullscreen -- \"D:\\ROMs\\PS2\\Shadow of the Colossus (USA).iso\"");
    }

    [Fact]
    public void Expand_fills_every_token()
    {
        var args = ArgumentTemplate.Expand("{emuDir}\\cores\\{core}.dll {romDir} {romName} {romNoExt}", @"D:\R\Game.sfc", @"C:\RA\retroarch.exe", "snes9x_libretro");
        args.ShouldBe([@"C:\RA\cores\snes9x_libretro.dll", @"D:\R", "Game.sfc", "Game"]);
    }

    [Theory]
    [InlineData("simple", "simple")]
    [InlineData("", "\"\"")]
    [InlineData("with space", "\"with space\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData(@"C:\dir with space\", "\"C:\\dir with space\\\\\"")]
    public void Quote_follows_CommandLineToArgvW(string arg, string expected) => ArgumentTemplate.Quote(arg).ShouldBe(expected);

    [Fact]
    public void All_profile_templates_are_valid()
    {
        foreach (var p in EmulatorProfiles.All) ArgumentTemplate.Validate(p.ArgumentsTemplate).ShouldBeNull(p.Key);
    }
}

public sealed class ProfileTests
{
    [Theory]
    [InlineData(@"C:\PCSX2\pcsx2-qt.exe", "pcsx2")]
    [InlineData(@"C:\Cemu\Cemu.exe", "cemu")]
    [InlineData(@"C:\Snes9x\snes9x-x64.exe", "snes9x")]
    [InlineData(@"C:\RetroArch-Win64\retroarch.exe", "retroarch")]
    [InlineData(@"C:\bsnes\bsnes.exe", "bsnes")]
    public void Recognizes_known_executables(string path, string key) => EmulatorProfiles.FindByExe(path)!.Key.ShouldBe(key);

    [Fact]
    public void Unknown_executable_has_no_profile() => EmulatorProfiles.FindByExe(@"C:\Games\game.exe").ShouldBeNull();

    [Fact]
    public void Only_profiles_with_a_real_launch_claim_to_be_verified() =>
        EmulatorProfiles.All.Where(p => p.Verified).Select(p => p.Key).ShouldBe(["pcsx2"]);
}

public sealed class RomScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "noru-ut-roms", Guid.NewGuid().ToString("N"));

    public RomScannerTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string Touch(string relative, string content = "x")
    {
        var p = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, content);
        return p;
    }

    [Theory]
    [InlineData("Super Metroid (Japan, USA) (En,Ja) [!]", "Super Metroid")]
    [InlineData("Final_Fantasy_X_(USA)", "Final Fantasy X")]
    [InlineData("Gran Turismo 4 (USA) (Disc 1)", "Gran Turismo 4 (Disc 1)")]
    [InlineData("(USA)", "(USA)")]
    public void CleanTitle_removes_region_and_dump_tags(string raw, string expected) => RomScanner.CleanTitle(raw).ShouldBe(expected);

    [Fact]
    public void Wii_U_rpx_takes_the_game_folder_name()
    {
        RomScanner.TitleFor(@"D:\WiiU\Mario Kart 8 [AMKP01]\code\Turbo.rpx").ShouldBe("Mario Kart 8");
    }

    [Fact]
    public void Finds_files_by_extension_and_ignores_others()
    {
        Touch("snes\\Game A (USA).sfc");
        Touch("snes\\sub\\Game B.smc");
        Touch("snes\\readme.txt");
        var found = RomScanner.Scan([_root], [".sfc", "smc"]);
        found.Select(f => f.Title).Order().ShouldBe(["Game A", "Game B"]);
    }

    [Fact]
    public void Cue_sheet_hides_its_bin_tracks()
    {
        Touch("ps2\\Game (USA).bin");
        Touch("ps2\\Game (USA).cue", "FILE \"Game (USA).bin\" BINARY\n  TRACK 01 MODE2/2352\n");
        var found = RomScanner.Scan([_root], [".iso", ".bin"]);
        found.Single().Path.ShouldEndWith("Game (USA).cue");
    }

    [Fact]
    public void M3u_playlist_hides_its_discs()
    {
        Touch("ps2\\G (Disc 1).iso");
        Touch("ps2\\G (Disc 2).iso");
        Touch("ps2\\G.m3u", "G (Disc 1).iso\nG (Disc 2).iso\n");
        RomScanner.Scan([_root], [".iso"]).Single().Path.ShouldEndWith("G.m3u");
    }

    [Fact]
    public void Missing_folder_and_empty_extensions_return_nothing()
    {
        RomScanner.Scan([Path.Combine(_root, "nope")], [".iso"]).ShouldBeEmpty();
        Touch("a.iso");
        RomScanner.Scan([_root], []).ShouldBeEmpty();
    }

    [Fact]
    public void Scanning_never_changes_files()
    {
        var p = Touch("a.iso", "content");
        var before = File.GetLastWriteTimeUtc(p);
        RomScanner.Scan([_root], [".iso"]);
        File.ReadAllText(p).ShouldBe("content");
        File.GetLastWriteTimeUtc(p).ShouldBe(before);
    }
}

public sealed class EmulatorDetectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "noru-ut-emus", Guid.NewGuid().ToString("N"));

    public EmulatorDetectorTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private sealed class Locations(params string[] dirs) : IEmulatorSearchLocations
    {
        public IEnumerable<string> KnownDirectories() => dirs;
    }

    private string Exe(string relative)
    {
        var p = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, [(byte)'M', (byte)'Z', 0, 0]);
        return p;
    }

    [Fact]
    public void Finds_emulators_in_known_and_user_folders()
    {
        var pcsx2 = Exe("PCSX2\\pcsx2-qt.exe");
        var cemu = Exe("Mine\\Emus\\Cemu 2.0\\Cemu.exe");
        Exe("Mine\\Other\\notepad.exe");
        var detector = new EmulatorDetector(new Locations(Path.Combine(_root, "PCSX2"), Path.Combine(_root, "Missing")));
        var found = detector.Detect([Path.Combine(_root, "Mine")]);
        found.Select(f => f.ExecutablePath).Order().ShouldBe(new[] { pcsx2, cemu }.Order());
        found.Single(f => f.ExecutablePath == cemu).Profile.Key.ShouldBe("cemu");
    }

    [Fact]
    public void Same_executable_is_reported_once()
    {
        Exe("PCSX2\\pcsx2-qt.exe");
        var dir = Path.Combine(_root, "PCSX2");
        new EmulatorDetector(new Locations(dir, dir)).Detect([dir]).Count.ShouldBe(1);
    }
}

public sealed class LibretroThumbnailsTests
{
    [Fact]
    public void Builds_box_art_url_from_the_rom_file_name()
    {
        LibretroThumbnails.CoverUrl("snes", @"D:\ROMs\Super Metroid (Japan, USA) (En,Ja).sfc")
            .ShouldBe("https://raw.githubusercontent.com/libretro-thumbnails/Nintendo_-_Super_Nintendo_Entertainment_System/master/Named_Boxarts/Super%20Metroid%20%28Japan%2C%20USA%29%20%28En%2CJa%29.png");
    }

    [Fact]
    public void Replaces_forbidden_characters_like_libretro() => LibretroThumbnails.SafeName("Tom & Jerry: A/B?").ShouldBe("Tom _ Jerry_ A_B_");

    [Fact]
    public void Wii_U_has_no_public_thumbnail_set()
    {
        LibretroThumbnails.Supports("wiiu").ShouldBeFalse();
        LibretroThumbnails.CoverUrl("wiiu", @"D:\x.wua").ShouldBeNull();
        LibretroThumbnails.Supports("ps2").ShouldBeTrue();
    }
}
