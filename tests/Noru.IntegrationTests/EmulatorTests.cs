using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Core.Domain;
using Noru.Emulators;
using Noru.Emulators.Detection;
using Noru.Launcher;
using Noru.Launcher.Sessions;
using Noru.Settings;
using Shouldly;
using Xunit;

namespace Noru.IntegrationTests;

public sealed class EmulatorServiceTests : IAsyncDisposable
{
    private TestDatabase _db = null!;
    private EmulatorService _service = null!;
    private SettingsService _settings = null!;
    private string _files = null!;

    private sealed class NoLocations : IEmulatorSearchLocations
    {
        public IEnumerable<string> KnownDirectories() => [];
    }

    private async Task InitAsync()
    {
        (_db, _) = await TestDatabase.CreateAsync();
        _files = Path.Combine(_db.Root, "files");
        _settings = new SettingsService(_db.Factory, _db.Clock, NullLogger<SettingsService>.Instance);
        _service = new EmulatorService(_db.Factory, new EmulatorDetector(new NoLocations()), _settings, _db.Clock, NullLogger<EmulatorService>.Instance);
    }

    public async ValueTask DisposeAsync()
    {
        if (_db is not null) await _db.DisposeAsync();
    }

    private string Exe(string relative)
    {
        var p = Path.Combine(_files, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, [(byte)'M', (byte)'Z', 0, 0]);
        return p;
    }

    private string Rom(string relative)
    {
        var p = Path.Combine(_files, "roms", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "not a real game");
        return p;
    }

    private async Task<EmulatorRow> SingleAsync(string profile) => (await _service.GetEmulatorsAsync()).Single(e => e.ProfileKey == profile);

    [Fact]
    public async Task Registers_known_emulator_once_and_rejects_others()
    {
        await InitAsync();
        var exe = Exe(@"PCSX2\pcsx2-qt.exe");
        (await _service.AddEmulatorAsync(exe)).Success.ShouldBeTrue();
        (await _service.AddEmulatorAsync(exe)).Message.ShouldContain("já está cadastrado");

        var row = await SingleAsync("pcsx2");
        row.Verified.ShouldBeTrue(); // real launch on 2026-12-20
        var cfg = row.Configs.Single();
        cfg.ConsoleKey.ShouldBe("ps2");
        cfg.IsDefault.ShouldBeTrue();
        cfg.Extensions.ShouldContain(".iso");
        cfg.Extensions.ShouldContain(".zso");

        var notPe = Path.Combine(_files, "fake", "cemu.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(notPe)!);
        File.WriteAllText(notPe, "hello");
        (await _service.AddEmulatorAsync(notPe)).Success.ShouldBeFalse();
        (await _service.AddEmulatorAsync(Exe(@"Other\game.exe"))).Message.ShouldContain("PCSX2");
    }

    [Fact]
    public async Task Rom_scan_creates_playable_games_with_quoted_arguments()
    {
        await InitAsync();
        var exe = Exe(@"PCSX2\pcsx2-qt.exe");
        await _service.AddEmulatorAsync(exe);
        var cfg = (await SingleAsync("pcsx2")).Configs.Single();
        var sotc = Rom(@"ps2\Shadow of the Colossus (USA).iso");
        Rom(@"ps2\notes.txt");
        (await _service.AddRomFolderAsync(cfg.Id, Path.GetDirectoryName(sotc)!)).Success.ShouldBeTrue();

        var r = await _service.ScanRomsAsync();
        r.Added.ShouldBe(1);
        r.Found.ShouldBe(1);
        r.Message.ShouldStartWith("1 jogo(s) encontrado(s): 1 novo(s)");
        // A second search must say the game was found (it is already in the library), not "0" — user report.
        var again = await _service.ScanRomsAsync();
        again.Added.ShouldBe(0);
        again.Found.ShouldBe(1);
        again.Message.ShouldBe("1 jogo(s) encontrado(s), todos já estão na biblioteca.");

        await using var ctx = await _db.Factory.CreateDbContextAsync();
        var game = await ctx.Games.Include(g => g.Installations).ThenInclude(i => i.Platform).Include(g => g.Console).SingleAsync();
        game.Title.ShouldBe("Shadow of the Colossus");
        game.Console!.Key.ShouldBe("ps2");
        game.InstallState.ShouldBe(InstallState.Installed);
        var inst = game.Installations.Single();
        inst.Platform!.Key.ShouldBe("emulated");
        inst.ExternalId.ShouldStartWith("rom:");
        inst.Status.ShouldBe(InstallationStatus.Present);
        inst.ExecutablePath.ShouldBe(exe);
        inst.InstallPath.ShouldBe(Path.GetDirectoryName(exe));
        inst.Arguments.ShouldBe("-batch -fullscreen -- \"" + sotc + "\"");
        (await ctx.Roms.SingleAsync()).FilePath.ShouldBe(sotc);
    }

    [Fact]
    public async Task Rom_folder_cannot_be_a_drive_root()
    {
        await InitAsync();
        await _service.AddEmulatorAsync(Exe(@"PCSX2\pcsx2-qt.exe"));
        var cfg = (await SingleAsync("pcsx2")).Configs.Single();
        (await _service.AddRomFolderAsync(cfg.Id, @"C:\")).Success.ShouldBeFalse();
    }

    [Fact]
    public async Task Removed_roms_stay_ignored_and_files_are_kept()
    {
        await InitAsync();
        await _service.AddEmulatorAsync(Exe(@"PCSX2\pcsx2-qt.exe"));
        var cfg = (await SingleAsync("pcsx2")).Configs.Single();
        var rom = Rom(@"ps2\Game.iso");
        await _service.AddRomFolderAsync(cfg.Id, Path.GetDirectoryName(rom)!);
        await _service.ScanRomsAsync();

        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            var inst = await ctx.GameInstallations.SingleAsync();
            ctx.IgnoredInstallations.Add(new IgnoredInstallation { PlatformId = inst.PlatformId, ExternalId = inst.ExternalId, IgnoredAt = _db.Clock.UtcNow });
            ctx.Games.Remove(await ctx.Games.SingleAsync());
            await ctx.SaveChangesAsync();
            (await ctx.Roms.CountAsync()).ShouldBe(0); // cascade
        }

        var r = await _service.ScanRomsAsync();
        r.Added.ShouldBe(0);
        r.Skipped.ShouldBe(1);
        File.Exists(rom).ShouldBeTrue();
    }

    [Fact]
    public async Task Missing_rom_or_emulator_marks_the_game_missing_without_deleting()
    {
        await InitAsync();
        var exe = Exe(@"PCSX2\pcsx2-qt.exe");
        await _service.AddEmulatorAsync(exe);
        var cfg = (await SingleAsync("pcsx2")).Configs.Single();
        var rom = Rom(@"ps2\Game.iso");
        await _service.AddRomFolderAsync(cfg.Id, Path.GetDirectoryName(rom)!);
        await _service.ScanRomsAsync();

        File.Move(rom, rom + ".moved");
        (await _service.ScanRomsAsync()).Missing.ShouldBe(1);
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            (await ctx.GameInstallations.SingleAsync()).Status.ShouldBe(InstallationStatus.Missing);
            (await ctx.Games.SingleAsync()).InstallState.ShouldBe(InstallState.Missing);
        }

        File.Move(rom + ".moved", rom);
        await _service.ScanRomsAsync();
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
            (await ctx.GameInstallations.SingleAsync()).Status.ShouldBe(InstallationStatus.Present);

        File.Delete(exe);
        (await SingleAsync("pcsx2")).Exists.ShouldBeFalse();
        await _service.ScanRomsAsync();
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
            (await ctx.GameInstallations.SingleAsync()).Status.ShouldBe(InstallationStatus.Missing);
    }

    [Fact]
    public async Task Per_game_override_default_switch_and_removal_resync_the_launch_command()
    {
        await InitAsync();
        var snes9x = Exe(@"Snes9x\snes9x-x64.exe");
        var bsnes = Exe(@"bsnes\bsnes.exe");
        await _service.AddEmulatorAsync(snes9x);
        await _service.AddEmulatorAsync(bsnes);
        var s9 = (await SingleAsync("snes9x")).Configs.Single();
        var bs = (await SingleAsync("bsnes")).Configs.Single();
        s9.IsDefault.ShouldBeTrue();
        bs.IsDefault.ShouldBeFalse();
        var rom = Rom(@"snes\Super Metroid (Japan, USA) (En,Ja).sfc");
        await _service.AddRomFolderAsync(s9.Id, Path.GetDirectoryName(rom)!);
        await _service.ScanRomsAsync();

        Guid gameId;
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            var inst = await ctx.GameInstallations.SingleAsync();
            gameId = inst.GameId;
            inst.ExecutablePath.ShouldBe(snes9x);
            inst.Arguments.ShouldBe("\"" + rom + "\"");
        }

        (await _service.SetGameEmulatorAsync(gameId, bs.Id)).Success.ShouldBeTrue();
        var emu = (await _service.GetGameEmulationAsync(gameId))!;
        emu.IsOverride.ShouldBeTrue();
        emu.SelectedConfigId.ShouldBe(bs.Id);
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
        {
            var inst = await ctx.GameInstallations.SingleAsync();
            inst.ExecutablePath.ShouldBe(bsnes);
            inst.Arguments.ShouldBe("--fullscreen \"" + rom + "\"");
        }

        await _service.SetGameEmulatorAsync(gameId, null);
        await _service.SetDefaultAsync(bs.Id);
        (await SingleAsync("bsnes")).Configs.Single().IsDefault.ShouldBeTrue();
        (await SingleAsync("snes9x")).Configs.Single().IsDefault.ShouldBeFalse();
        await _service.SetDefaultAsync(s9.Id);

        (await _service.RemoveEmulatorAsync((await SingleAsync("snes9x")).Id)).Success.ShouldBeTrue();
        File.Exists(snes9x).ShouldBeTrue();
        (await SingleAsync("bsnes")).Configs.Single().IsDefault.ShouldBeTrue();
        await using (var ctx = await _db.Factory.CreateDbContextAsync())
            (await ctx.GameInstallations.SingleAsync()).ExecutablePath.ShouldBe(bsnes);
    }

    [Fact]
    public async Task Edited_template_is_validated_and_applied()
    {
        await InitAsync();
        var exe = Exe(@"Cemu\Cemu.exe");
        await _service.AddEmulatorAsync(exe);
        var cfg = (await SingleAsync("cemu")).Configs.Single();
        cfg.ConsoleKey.ShouldBe("wiiu");
        var rom = Rom(@"wiiu\Mario Kart 8 [AMKP01]\code\Turbo.rpx");
        await _service.AddRomFolderAsync(cfg.Id, Path.Combine(_files, "roms", "wiiu"));

        (await _service.UpdateConfigAsync(cfg.Id, "-g", cfg.Extensions)).Success.ShouldBeFalse();
        (await _service.UpdateConfigAsync(cfg.Id, "-g {rom}", cfg.Extensions)).Success.ShouldBeTrue();
        await _service.ScanRomsAsync();

        await using var ctx = await _db.Factory.CreateDbContextAsync();
        (await ctx.Games.SingleAsync()).Title.ShouldBe("Mario Kart 8");
        (await ctx.GameInstallations.SingleAsync()).Arguments.ShouldBe("-g \"" + rom + "\"");
    }

    [Fact]
    public async Task RetroArch_uses_an_installed_core_and_skips_consoles_without_one()
    {
        await InitAsync();
        var exe = Exe(@"RetroArch\retroarch.exe");
        File.WriteAllText(Path.Combine(_files, "RetroArch", "cores", "placeholder.txt").Also(d => Directory.CreateDirectory(Path.GetDirectoryName(d)!)), "");
        File.WriteAllBytes(Path.Combine(_files, "RetroArch", "cores", "bsnes_libretro.dll"), [0]);
        await _service.AddEmulatorAsync(exe);
        var row = await SingleAsync("retroarch");
        var cfg = row.Configs.Single();
        cfg.ConsoleKey.ShouldBe("snes");
        cfg.ArgumentsTemplate.ShouldContain("bsnes_libretro.dll");
        row.Notes.ShouldContain("PlayStation 2");
    }

    [Fact]
    public async Task Search_folders_are_saved_and_detected()
    {
        await InitAsync();
        var dir = Path.Combine(_files, "MyEmus");
        Exe(@"MyEmus\PCSX2 v2\pcsx2-qt.exe");
        (await _service.AddSearchFolderAsync(dir)).Success.ShouldBeTrue();
        (await _service.GetSearchFoldersAsync()).ShouldContain(dir);
        var d = await _service.DetectAsync();
        d.Added.ShouldBe(1);
        (await _service.DetectAsync()).Added.ShouldBe(0);
        await _service.RemoveSearchFolderAsync(dir);
        (await _service.GetSearchFoldersAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Tracker_launches_a_rom_through_the_emulator()
    {
        await InitAsync();
        var exe = Exe(@"PCSX2\pcsx2-qt.exe");
        await _service.AddEmulatorAsync(exe);
        var cfg = (await SingleAsync("pcsx2")).Configs.Single();
        var rom = Rom(@"ps2\Okami (USA).iso");
        await _service.AddRomFolderAsync(cfg.Id, Path.GetDirectoryName(rom)!);
        await _service.ScanRomsAsync();
        Guid gameId;
        await using (var ctx = await _db.Factory.CreateDbContextAsync()) gameId = (await ctx.Games.SingleAsync()).Id;

        var launcher = new FakeLauncher { Pid = 4242 };
        var inspector = new FakeInspector();
        var tracker = new GameSessionTracker(_db.Factory, launcher, inspector, new FakeSteamSignal(), _settings, new ManualClock(),
            NullLogger<GameSessionTracker>.Instance, new TrackerOptions(TimeSpan.FromMilliseconds(15), TimeSpan.FromSeconds(30)));
        var result = await tracker.LaunchAsync(gameId);
        result.Outcome.ShouldBe(LaunchOutcome.Started, result.Message);
        var plan = launcher.Started.Single();
        plan.Kind.ShouldBe(LaunchKind.Executable);
        plan.Target.ShouldBe(exe);
        plan.Arguments.ShouldBe("-batch -fullscreen -- \"" + rom + "\"");
        plan.WorkingDirectory.ShouldBe(Path.GetDirectoryName(exe));
        await tracker.StopAllAsync();
    }
}

internal static class TestExtensions
{
    public static string Also(this string value, Action<string> action)
    {
        action(value);
        return value;
    }
}
