using Noru.BigPicture;
using Noru.BigPicture.Input;
using Noru.BigPicture.ViewModels;
using Shouldly;
using Xunit;

namespace Noru.UnitTests.BigPicture;

public class GamepadInterpreterTests
{
    private static readonly TimeSpan T0 = TimeSpan.FromSeconds(10);
    private static GamepadState Pad(GamepadButton b = GamepadButton.None, short x = 0, short y = 0) => new(true, b, x, y);
    private static TimeSpan Ms(int ms) => T0 + TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void Buttons_fire_once_on_press_not_while_held()
    {
        var p = new GamepadInterpreter(new ControllerLayout());
        p.Update(Pad(GamepadButton.A), Ms(0)).ShouldBe([PadAction.Confirm]);
        p.Update(Pad(GamepadButton.A), Ms(16)).ShouldBeEmpty();
        p.Update(Pad(GamepadButton.A), Ms(900)).ShouldBeEmpty();
        p.Update(Pad(), Ms(916)).ShouldBeEmpty();
        p.Update(Pad(GamepadButton.A), Ms(932)).ShouldBe([PadAction.Confirm]);
    }

    [Fact]
    public void Default_layout_maps_face_buttons_and_shoulders()
    {
        var p = new GamepadInterpreter(new ControllerLayout());
        p.Update(Pad(GamepadButton.B), Ms(0)).ShouldBe([PadAction.Back]);
        p.Update(Pad(GamepadButton.X), Ms(20)).ShouldBe([PadAction.Favorite]);
        p.Update(Pad(GamepadButton.Y), Ms(40)).ShouldBe([PadAction.Details]);
        p.Update(Pad(GamepadButton.LeftShoulder), Ms(60)).ShouldBe([PadAction.PrevSection]);
        p.Update(Pad(GamepadButton.RightShoulder), Ms(80)).ShouldBe([PadAction.NextSection]);
    }

    [Fact]
    public void Dpad_repeats_after_delay_then_at_interval()
    {
        var p = new GamepadInterpreter(new ControllerLayout(), repeatDelayMs: 400, repeatIntervalMs: 100);
        p.Update(Pad(GamepadButton.DPadRight), Ms(0)).ShouldBe([PadAction.Right]);
        p.Update(Pad(GamepadButton.DPadRight), Ms(300)).ShouldBeEmpty();
        p.Update(Pad(GamepadButton.DPadRight), Ms(400)).ShouldBe([PadAction.Right]);
        p.Update(Pad(GamepadButton.DPadRight), Ms(450)).ShouldBeEmpty();
        p.Update(Pad(GamepadButton.DPadRight), Ms(500)).ShouldBe([PadAction.Right]);
        p.Update(Pad(), Ms(520)).ShouldBeEmpty();
    }

    [Fact]
    public void Stick_respects_dead_zone_and_dominant_axis()
    {
        var p = new GamepadInterpreter(new ControllerLayout(), deadzone: 0.35);
        p.Update(Pad(x: 8000, y: 3000), Ms(0)).ShouldBeEmpty(); // ~24 %: inside the dead zone (drift)
        p.Update(Pad(x: 30000, y: 9000), Ms(20)).ShouldBe([PadAction.Right]);
        p.Update(Pad(), Ms(40)).ShouldBeEmpty();
        p.Update(Pad(x: 5000, y: -28000), Ms(60)).ShouldBe([PadAction.Down]);
        p.Update(Pad(), Ms(80));
        p.Update(Pad(x: -20000, y: 25000), Ms(100)).ShouldBe([PadAction.Up]);
    }

    [Fact]
    public void Menu_and_view_fire_on_release_but_the_chord_only_opens_the_quick_menu()
    {
        var p = new GamepadInterpreter(new ControllerLayout());
        p.Update(Pad(GamepadButton.Start), Ms(0)).ShouldBeEmpty();
        p.Update(Pad(), Ms(50)).ShouldBe([PadAction.Menu]);

        p.Update(Pad(GamepadButton.Start | GamepadButton.Back), Ms(100)).ShouldBeEmpty();
        p.Update(Pad(GamepadButton.Start | GamepadButton.Back), Ms(700)).ShouldBeEmpty();
        p.Update(Pad(GamepadButton.Start | GamepadButton.Back), Ms(1150)).ShouldBe([PadAction.QuickMenu]);
        p.Update(Pad(GamepadButton.Start | GamepadButton.Back), Ms(2500)).ShouldBeEmpty(); // once per hold
        p.Update(Pad(GamepadButton.Start), Ms(2600)).ShouldBeEmpty();
        p.Update(Pad(), Ms(2650)).ShouldBeEmpty(); // releasing after a chord does not open the menu
        p.Update(Pad(GamepadButton.Back), Ms(2700)).ShouldBeEmpty();
        p.Update(Pad(), Ms(2750)).ShouldBe([PadAction.View]);
    }

    [Fact]
    public void The_chord_ignores_the_layout_and_leaves_Moonlights_own_shortcut_alone()
    {
        var layout = new ControllerLayout();
        layout.Assign(PadAction.Menu, GamepadButton.X);
        var p = new GamepadInterpreter(layout);
        const GamepadButton chord = GamepadButton.Start | GamepadButton.Back;
        p.Update(Pad(chord), Ms(0));
        p.Update(Pad(chord), Ms(1050)).ShouldBe([PadAction.QuickMenu]);
        p.Update(Pad(), Ms(1100)).ShouldBeEmpty();

        // LB + RB + View + Menu opens Moonlight's menu: whatever part of it reaches the PC does nothing here.
        p.Update(Pad(chord | GamepadButton.LeftShoulder), Ms(2000));
        p.Update(Pad(chord | GamepadButton.LeftShoulder), Ms(4000)).ShouldNotContain(PadAction.QuickMenu);
        p.Update(Pad(), Ms(4100)).ShouldBeEmpty();
    }

    [Fact]
    public void Disconnect_releases_everything_without_actions()
    {
        var p = new GamepadInterpreter(new ControllerLayout());
        p.Update(Pad(GamepadButton.A | GamepadButton.DPadDown), Ms(0)).ShouldBe([PadAction.Down, PadAction.Confirm], ignoreOrder: true);
        p.Update(GamepadState.Disconnected, Ms(20)).ShouldBeEmpty();
        p.Update(Pad(GamepadButton.A), Ms(40)).ShouldBe([PadAction.Confirm]);
    }

    [Fact]
    public void Remapped_layout_is_used()
    {
        var layout = new ControllerLayout();
        layout.Assign(PadAction.Confirm, GamepadButton.B); // Nintendo-style
        var p = new GamepadInterpreter(layout);
        p.Update(Pad(GamepadButton.B), Ms(0)).ShouldBe([PadAction.Confirm]);
        p.Update(Pad(GamepadButton.A), Ms(20)).ShouldBe([PadAction.Back]);
    }
}

public class ControllerLayoutTests
{
    [Fact]
    public void Assign_swaps_so_every_action_keeps_a_button()
    {
        var layout = new ControllerLayout();
        layout.Assign(PadAction.Confirm, GamepadButton.B);
        layout[PadAction.Confirm].ShouldBe(GamepadButton.B);
        layout[PadAction.Back].ShouldBe(GamepadButton.A);
        ControllerLayout.Remappable.Select(a => layout[a]).Distinct().Count().ShouldBe(ControllerLayout.Remappable.Count);
    }

    [Fact]
    public void Round_trips_through_settings()
    {
        var layout = new ControllerLayout();
        layout.Assign(PadAction.Favorite, GamepadButton.RightThumb);
        var again = new ControllerLayout(layout.ToSettings());
        again[PadAction.Favorite].ShouldBe(GamepadButton.RightThumb);
        again[PadAction.Confirm].ShouldBe(GamepadButton.A);
    }

    [Fact]
    public void Broken_saved_layout_falls_back_to_default()
    {
        var saved = new Dictionary<string, string> { ["Confirm"] = "B", ["Back"] = "B", ["Nonsense"] = "Z", ["Menu"] = "DPadUp" };
        var layout = new ControllerLayout(saved);
        layout[PadAction.Confirm].ShouldBe(GamepadButton.A);
        layout[PadAction.Back].ShouldBe(GamepadButton.B);
        layout[PadAction.Menu].ShouldBe(GamepadButton.Start);
    }

    [Fact]
    public void Directions_and_dpad_cannot_be_assigned()
    {
        var layout = new ControllerLayout();
        layout.Assign(PadAction.Up, GamepadButton.A);
        layout.Assign(PadAction.Confirm, GamepadButton.DPadUp);
        layout[PadAction.Confirm].ShouldBe(GamepadButton.A);
    }
}

public class BigPictureViewModelTests
{
    private sealed class FakeHost : IBigPictureHost
    {
        public string? LaunchNotice { get; set; }
        public List<BigPictureGame> Games { get; } = [];
        public HashSet<Guid> Running { get; } = [];
        public List<Guid> Launched { get; } = [];
        public List<Guid> Fronted { get; } = [];
        public List<(Guid, bool)> Favorites { get; } = [];
        public event EventHandler? SessionsChanged;

        public Task<IReadOnlyList<BigPictureGame>> GetGamesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<BigPictureGame>>(Games);
        public Task<bool> SetFavoriteAsync(Guid gameId, bool favorite, CancellationToken ct) { Favorites.Add((gameId, favorite)); return Task.FromResult(true); }
        public Task<PlayOutcome> PlayAsync(Guid gameId, CancellationToken ct) { Launched.Add(gameId); return Task.FromResult(new PlayOutcome(true, "Iniciando…")); }
        public bool IsRunning(Guid gameId) => Running.Contains(gameId);
        public bool BringToFront(Guid gameId) { Fronted.Add(gameId); return true; }
        public void Raise() => SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static BigPictureGame Game(string title, bool fav = false, int? playedDaysAgo = null, int addedDaysAgo = 1) =>
        new(Guid.NewGuid(), title, "Steam", null, null, fav, true,
            playedDaysAgo is { } d ? DateTimeOffset.UtcNow.AddDays(-d) : null, DateTimeOffset.UtcNow.AddDays(-addedDaysAgo), 3700, null, null, null);

    private static async Task<(BigPictureViewModel vm, FakeHost host)> Create()
    {
        var host = new FakeHost();
        host.Games.AddRange([Game("Zelda-like", fav: true), Game("Alpha", playedDaysAgo: 1), Game("Beta", playedDaysAgo: 3, addedDaysAgo: 9)]);
        var vm = new BigPictureViewModel(host);
        vm.SetLayout(new ControllerLayout(), false);
        await vm.LoadAsync(CancellationToken.None);
        return (vm, host);
    }

    [Fact]
    public async Task Home_has_continue_favorites_and_recent_rows()
    {
        var (vm, _) = await Create();
        vm.HomeRows.Select(r => r.Title).ShouldBe(["Continuar jogando", "Favoritos", "Adicionados recentemente"]);
        vm.HomeRows[0].Items.Select(i => i.Title).ShouldBe(["Alpha", "Beta"]);
    }

    [Fact]
    public async Task Running_game_gets_its_own_row_and_badge()
    {
        var (vm, host) = await Create();
        host.Running.Add(host.Games[2].Id);
        vm.RefreshRunning();
        vm.RunningTitle.ShouldBe("Beta");
        await vm.LoadAsync(CancellationToken.None);
        vm.HomeRows[0].Title.ShouldBe("Rodando agora");
    }

    [Fact]
    public async Task Shoulders_cycle_sections_and_back_returns_home_then_opens_menu()
    {
        var (vm, _) = await Create();
        vm.Handle(PadAction.NextSection);
        vm.Section.ShouldBe(BpSection.Library);
        vm.GridItems.Select(i => i.Title).ShouldBe(["Alpha", "Beta", "Zelda-like"]);
        vm.Handle(PadAction.PrevSection);
        vm.Handle(PadAction.PrevSection);
        vm.Section.ShouldBe(BpSection.Settings);
        vm.Handle(PadAction.Back);
        vm.Section.ShouldBe(BpSection.Home);
        vm.Handle(PadAction.Back);
        vm.IsMenuOpen.ShouldBeTrue();
        vm.Handle(PadAction.Back);
        vm.IsMenuOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task Play_launches_or_returns_to_a_running_game_never_relaunching()
    {
        var (vm, host) = await Create();
        var alpha = vm.HomeRows[0].Items[0];
        vm.OpenGameCommand.Execute(alpha);
        vm.Detail.ShouldBe(alpha);
        await vm.PlayCommand.ExecuteAsync(null);
        host.Launched.ShouldBe([alpha.Id]);

        host.Running.Add(alpha.Id);
        await vm.PlayCommand.ExecuteAsync(alpha);
        host.Launched.Count.ShouldBe(1);
        host.Fronted.ShouldBe([alpha.Id]);

        vm.Handle(PadAction.Back);
        vm.Detail.ShouldBeNull(); // leaving the game page does nothing to the game
        host.Running.ShouldContain(alpha.Id);
    }

    [Fact]
    public async Task Favorite_toggles_and_favorites_section_updates()
    {
        var (vm, host) = await Create();
        vm.GoToSection(BpSection.Favorites);
        vm.GridItems.Count.ShouldBe(1);
        await vm.ToggleFavoriteAsync(vm.GridItems[0]);
        host.Favorites.ShouldBe([(host.Games[0].Id, false)]);
        vm.GridItems.ShouldBeEmpty();
        vm.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public async Task Remapping_captures_the_next_button_and_updates_hints()
    {
        var (vm, _) = await Create();
        var changed = 0;
        vm.LayoutChanged += (_, _) => changed++;
        var confirm = vm.Mapping.First(m => m.Action == PadAction.Confirm);
        vm.StartCaptureCommand.Execute(confirm);
        vm.IsCapturing.ShouldBeTrue();
        vm.Handle(PadAction.Back).ShouldBeTrue(); // swallowed while capturing
        vm.OnButtonForCapture(GamepadButton.DPadUp).ShouldBeTrue();
        vm.IsCapturing.ShouldBeTrue(); // D-pad is not assignable: still waiting
        vm.OnButtonForCapture(GamepadButton.B);
        vm.IsCapturing.ShouldBeFalse();
        vm.Layout[PadAction.Confirm].ShouldBe(GamepadButton.B);
        vm.Mapping.First(m => m.Action == PadAction.Back).ButtonText.ShouldBe("A");
        vm.HintText.ShouldStartWith("B Abrir");
        changed.ShouldBe(1);
    }
}
