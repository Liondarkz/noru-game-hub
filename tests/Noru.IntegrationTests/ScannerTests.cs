using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Database.Queries;
using Noru.GameScanner.Engine;
using Noru.GameScanner.Library;
using Shouldly;

namespace Noru.IntegrationTests;

/// <summary>Provider whose output each test controls.</summary>
internal sealed class FakeProvider(string key) : IGameLibraryProvider
{
    public string PlatformKey { get; } = key;
    public List<DiscoveredGame> Games { get; } = [];
    public bool Complete { get; set; } = true;
    public bool Throw { get; set; }

    public Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct) =>
        Throw ? throw new InvalidOperationException("boom")
              : Task.FromResult(new ProviderScanResult(PlatformKey, true, Complete, Games.ToList(), []));

    public DiscoveredGame Add(string id, string title, string? path, double confidence = 1.0)
    {
        var g = new DiscoveredGame { PlatformKey = PlatformKey, ExternalId = id, Title = title, InstallPath = path, Confidence = confidence };
        Games.Add(g);
        return g;
    }
}

public class ScanEngineTests
{
    private static ScanEngine Engine(TestDatabase db, params IGameLibraryProvider[] providers) =>
        new(providers, db.Factory, db.Clock, NullLogger<ScanEngine>.Instance);

    [Fact]
    public async Task First_scan_adds_games_and_second_scan_changes_nothing()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var steam = new FakeProvider("steam");
        steam.Add("413150", "Stardew Valley", @"C:\Steam\common\Stardew Valley");
        steam.Add("1245620", "ELDEN RING", @"D:\SteamLibrary\common\ELDEN RING");
        using var engine = Engine(db, steam);

        var first = (await engine.RunAsync(ScanTrigger.Manual))!;
        (first.Found, first.Added, first.Missing, first.Status).ShouldBe((2, 2, 0, ScanStatus.Completed));

        var second = (await engine.RunAsync(ScanTrigger.Manual))!;
        (second.Found, second.Added, second.Updated, second.Moved, second.Missing).ShouldBe((2, 0, 0, 0, 0));

        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await ctx.Games.CountAsync()).ShouldBe(2);
        (await ctx.ScanRuns.CountAsync()).ShouldBe(2);
        (await LibraryQueries.GetScanItemsAsync(ctx, second.ScanRunId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Moved_missing_and_reinstalled_keep_the_same_game_id()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var steam = new FakeProvider("steam");
        var original = steam.Add("1", "Dead Cells", @"C:\Games\Dead Cells");
        using var engine = Engine(db, steam);
        await engine.RunAsync(ScanTrigger.Manual);
        Guid id;
        await using (var ctx = await db.Factory.CreateDbContextAsync()) id = (await ctx.Games.SingleAsync()).Id;

        steam.Games[0] = original with { InstallPath = @"D:\Games\Dead Cells" };
        (await engine.RunAsync(ScanTrigger.Manual))!.Moved.ShouldBe(1);

        steam.Games.Clear();
        (await engine.RunAsync(ScanTrigger.Manual))!.Missing.ShouldBe(1);
        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            var game = await ctx.Games.Include(g => g.Installations).SingleAsync();
            (game.Id, game.InstallState, game.Installations.Single().Status).ShouldBe((id, InstallState.Missing, InstallationStatus.Missing));
            game.Installations.Single().InstallPath.ShouldBe(@"D:\Games\Dead Cells"); // record kept
        }

        steam.Games.Add(original with { InstallPath = @"D:\Games\Dead Cells" });
        var back = (await engine.RunAsync(ScanTrigger.Manual))!;
        back.Updated.ShouldBe(1);
        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            var game = await ctx.Games.SingleAsync();
            (game.Id, game.InstallState).ShouldBe((id, InstallState.Installed));
            var items = await LibraryQueries.GetScanItemsAsync(ctx, back.ScanRunId);
            items.ShouldContain(i => i.Action == ScanItemAction.Reinstalled);
        }
    }

    [Fact]
    public async Task Incomplete_or_failing_provider_never_marks_games_missing()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var steam = new FakeProvider("steam");
        steam.Add("1", "A", @"D:\A");
        var epic = new FakeProvider("epic");
        epic.Add("x", "B", @"C:\B");
        using var engine = Engine(db, steam, epic);
        await engine.RunAsync(ScanTrigger.Manual);

        steam.Games.Clear();
        steam.Complete = false; // e.g. D: disconnected
        epic.Throw = true;
        var summary = (await engine.RunAsync(ScanTrigger.Manual))!;
        summary.Missing.ShouldBe(0);
        summary.Status.ShouldBe(ScanStatus.CompletedWithErrors);

        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await ctx.Games.CountAsync(g => g.InstallState == InstallState.Installed)).ShouldBe(2);
        (await ctx.ScanRuns.OrderBy(r => r.Id).LastAsync()).Notes!.ShouldContain("[epic]");
    }

    [Fact]
    public async Task Low_confidence_needs_confirmation_and_stays_out_of_the_library_until_confirmed()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var manual = new FakeProvider("manual");
        manual.Add("folder:X", "Weird Tool", @"E:\Games\Weird Tool", confidence: 0.4);
        using var engine = Engine(db, manual);
        var s = (await engine.RunAsync(ScanTrigger.Manual))!;
        (s.Added, s.NeedsConfirmation).ShouldBe((0, 1));

        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.All)).ShouldBeEmpty();
        var pending = (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.NeedsConfirmation)).ShouldHaveSingleItem();

        var manager = new LibraryManager(db.Factory, db.Clock, NullLogger<LibraryManager>.Instance);
        (await manager.ConfirmAsync(pending.Id)).Success.ShouldBeTrue();
        (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.All)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Game_first_seen_half_installed_joins_the_library_when_finished()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var steam = new FakeProvider("steam");
        steam.Add("99", "Baixando", @"D:\SteamLibrary\common\Baixando", 0.5);
        using var engine = Engine(db, steam);
        (await engine.RunAsync(ScanTrigger.Manual))!.NeedsConfirmation.ShouldBe(1);

        steam.Games.Clear();
        steam.Add("99", "Baixando", @"D:\SteamLibrary\common\Baixando");
        var done = (await engine.RunAsync(ScanTrigger.Scheduled))!;
        (done.Added, done.NeedsConfirmation).ShouldBe((1, 0));
        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await ctx.Games.SingleAsync()).NeedsConfirmation.ShouldBeFalse();
        (await engine.RunAsync(ScanTrigger.Manual))!.Added.ShouldBe(0);
    }

    [Fact]
    public async Task Same_folder_from_two_platforms_is_one_game_and_same_title_is_flagged()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var steam = new FakeProvider("steam");
        steam.Add("1174180", "Red Dead Redemption 2", @"D:\SteamLibrary\common\Red Dead Redemption 2");
        var rockstar = new FakeProvider("rockstar");
        rockstar.Add("Red Dead Redemption 2", "Red Dead Redemption 2", @"d:\steamlibrary\common\red dead redemption 2\");
        var epic = new FakeProvider("epic");
        epic.Add("rdr2", "Red Dead Redemption 2™", @"C:\Epic\RDR2");
        using var engine = Engine(db, steam, rockstar, epic);
        var s = (await engine.RunAsync(ScanTrigger.Manual))!;

        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await ctx.Games.CountAsync()).ShouldBe(2); // steam+rockstar merged, epic separate
        (await ctx.GameInstallations.CountAsync()).ShouldBe(3);
        (await LibraryQueries.GetScanItemsAsync(ctx, s.ScanRunId)).Count(i => i.Action == ScanItemAction.PossibleDuplicate).ShouldBe(1);
    }

    [Fact]
    public async Task Removed_record_is_not_re_added_until_restored()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var steam = new FakeProvider("steam");
        steam.Add("228", "Some Game", @"C:\G");
        using var engine = Engine(db, steam);
        await engine.RunAsync(ScanTrigger.Manual);
        var manager = new LibraryManager(db.Factory, db.Clock, NullLogger<LibraryManager>.Instance);
        Guid id;
        await using (var ctx = await db.Factory.CreateDbContextAsync()) id = (await ctx.Games.SingleAsync()).Id;

        (await manager.RemoveRecordAsync(id)).Success.ShouldBeTrue();
        await engine.RunAsync(ScanTrigger.Manual);
        await using (var ctx = await db.Factory.CreateDbContextAsync()) (await ctx.Games.CountAsync()).ShouldBe(0);

        (await manager.ClearIgnoredAsync()).ShouldBe(1);
        await engine.RunAsync(ScanTrigger.Manual);
        await using (var ctx = await db.Factory.CreateDbContextAsync()) (await ctx.Games.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_scans_do_not_overlap()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var slow = new SlowProvider();
        using var engine = Engine(db, slow);
        var first = engine.RunAsync(ScanTrigger.Manual);
        await slow.Started.Task;
        (await engine.RunAsync(ScanTrigger.Manual)).ShouldBeNull();
        slow.Release.SetResult();
        (await first).ShouldNotBeNull();
    }

    private sealed class SlowProvider : IGameLibraryProvider
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string PlatformKey => "steam";

        public async Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
        {
            Started.SetResult();
            await Release.Task;
            return new ProviderScanResult("steam", true, true, [], []);
        }
    }
}

public class LibraryManagerTests
{
    private static string CopyExe(string dir, string name)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.Copy(Environment.ProcessPath!, path);
        return path;
    }

    [Fact]
    public async Task Manual_exe_add_duplicate_fix_path_hide_and_remove_never_touch_files()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var manager = new LibraryManager(db.Factory, db.Clock, NullLogger<LibraryManager>.Instance);
        var exe = CopyExe(Path.Combine(db.Root, "games", "MyGame"), "MyGame.exe");

        var added = await manager.AddManualExecutableAsync(exe, "Meu Jogo", "-windowed");
        added.Success.ShouldBeTrue();
        (await manager.AddManualExecutableAsync(exe, null, null)).Success.ShouldBeFalse();
        (await manager.AddManualExecutableAsync(Path.Combine(db.Root, "nope.exe"), null, null)).Success.ShouldBeFalse();
        var txt = Path.Combine(db.Root, "fake.exe");
        await File.WriteAllTextAsync(txt, "x");
        (await manager.AddManualExecutableAsync(txt, null, null)).Error.ShouldBe("O arquivo não é um executável Windows válido.");

        var id = added.GameId!.Value;
        Guid installId;
        await using (var ctx = await db.Factory.CreateDbContextAsync()) installId = (await ctx.GameInstallations.SingleAsync()).Id;

        var moved = CopyExe(Path.Combine(db.Root, "games2", "MyGame"), "MyGame.exe");
        (await manager.FixPathAsync(installId, moved)).Success.ShouldBeTrue();
        (await manager.SetHiddenAsync(id, true)).Success.ShouldBeTrue();

        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            var inst = await ctx.GameInstallations.SingleAsync();
            (inst.ExecutablePath, inst.UserEdited, inst.Arguments).ShouldBe((moved, true, "-windowed"));
            (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.All)).ShouldBeEmpty();
            (await LibraryQueries.GetGamesAsync(ctx, LibraryFilter.Hidden)).ShouldHaveSingleItem().Title.ShouldBe("Meu Jogo");
        }

        // Scan with no providers: the manual exe still exists → stays present.
        using var engine = new ScanEngine([], db.Factory, db.Clock, NullLogger<ScanEngine>.Instance);
        (await engine.RunAsync(ScanTrigger.Manual))!.Missing.ShouldBe(0);

        (await manager.RemoveRecordAsync(id)).Success.ShouldBeTrue();
        File.Exists(exe).ShouldBeTrue();
        File.Exists(moved).ShouldBeTrue();
        await using (var ctx = await db.Factory.CreateDbContextAsync()) (await ctx.Games.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Manual_exe_that_disappears_is_marked_missing_not_deleted()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var manager = new LibraryManager(db.Factory, db.Clock, NullLogger<LibraryManager>.Instance);
        var exe = CopyExe(Path.Combine(db.Root, "g", "Solo"), "Solo.exe");
        await manager.AddManualExecutableAsync(exe, null, null);
        File.Delete(exe); // simulate the user deleting the game outside NORU

        using var engine = new ScanEngine([], db.Factory, db.Clock, NullLogger<ScanEngine>.Instance);
        (await engine.RunAsync(ScanTrigger.Manual))!.Missing.ShouldBe(1);
        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await ctx.Games.SingleAsync()).InstallState.ShouldBe(InstallState.Missing);
    }

    [Fact]
    public async Task Folder_rules_refuse_drive_roots_and_duplicates()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var manager = new LibraryManager(db.Factory, db.Clock, NullLogger<LibraryManager>.Instance);
        (await manager.AddFolderAsync(@"C:\")).Success.ShouldBeFalse();
        (await manager.AddFolderAsync(Environment.GetFolderPath(Environment.SpecialFolder.Windows))).Success.ShouldBeFalse();
        (await manager.AddFolderAsync(db.Root)).Success.ShouldBeTrue();
        (await manager.AddFolderAsync(db.Root + "\\")).Success.ShouldBeFalse();
        (await manager.GetFoldersAsync()).ShouldHaveSingleItem();
    }
}
