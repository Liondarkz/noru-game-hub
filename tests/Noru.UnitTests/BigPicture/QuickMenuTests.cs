using Noru.BigPicture.Input;
using Noru.BigPicture.QuickMenu;
using Shouldly;
using Xunit;

namespace Noru.UnitTests.BigPicture;

public sealed class PadMouseTests
{
    private sealed class Output : IMouseOutput
    {
        public int X, Y, WheelTotal;
        public List<string> Clicks { get; } = [];
        public void Move(int dx, int dy) { X += dx; Y += dy; }
        public void Button(MouseButton button, bool down) => Clicks.Add($"{button} {(down ? "down" : "up")}");
        public void Wheel(int amount) => WheelTotal += amount;
    }

    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(16);
    private readonly Output _out = new();
    private readonly PadMouse _mouse;
    public PadMouseTests() => _mouse = new PadMouse(_out);
    private void Run(GamepadState s, int ticks = 1, bool active = true) { for (var i = 0; i < ticks; i++) _mouse.Update(s, Tick, active); }
    private static GamepadState Pad(GamepadButton b = GamepadButton.None, short ly = 0, short rx = 0, short ry = 0, byte lt = 0, byte rt = 0) => new(true, b, 0, ly, rx, ry, lt, rt);

    [Fact]
    public void Right_stick_moves_and_ignores_drift()
    {
        Run(Pad(rx: 3000, ry: -3000), 60);
        (_out.X, _out.Y).ShouldBe((0, 0));
        Run(Pad(rx: 32767), 60); // about a second at full tilt
        _out.X.ShouldBeInRange(1400, 1800);
        _out.Y.ShouldBe(0);
        Run(Pad(ry: 32767), 10); // stick up = pointer up
        _out.Y.ShouldBeLessThan(0);
        _mouse.Update(Pad(rx: 32767), TimeSpan.FromSeconds(5), true); // a stall is not a jump
        _out.X.ShouldBeLessThan(2000);
    }

    [Fact]
    public void Slow_movements_are_not_lost()
    {
        Run(Pad(rx: 8000), 120);
        _out.X.ShouldBeGreaterThan(5);
    }

    [Fact]
    public void A_and_the_left_trigger_click_and_the_left_stick_scrolls()
    {
        Run(Pad());
        Run(Pad(GamepadButton.A), 3);
        Run(Pad());
        Run(Pad(lt: 255), 3);
        Run(Pad(rt: 255), 3);
        Run(Pad());
        _out.Clicks.ShouldBe(["Left down", "Left up", "Left down", "Left up", "Right down", "Right up"]);
        Run(Pad(ly: -32767), 30);
        _out.WheelTotal.ShouldBeLessThan(0);
    }

    [Fact]
    public void The_press_that_turned_it_on_does_not_click_and_turning_off_lets_go()
    {
        Run(Pad(GamepadButton.A), 5);
        _out.Clicks.ShouldBeEmpty();
        Run(Pad());
        Run(Pad(GamepadButton.A));
        Run(Pad(GamepadButton.A), active: false);
        _out.Clicks.ShouldBe(["Left down", "Left up"]);
        Run(Pad(GamepadButton.A)); // still held when the mode comes back
        _out.Clicks.Count.ShouldBe(2);
        Run(Pad());
        Run(Pad(GamepadButton.A));
        _mouse.Update(GamepadState.Disconnected, Tick, true);
        _out.Clicks[^1].ShouldBe("Left up");
    }
}

public sealed class QuickMenuTests : IAsyncDisposable
{
    public ValueTask DisposeAsync() => _pad.DisposeAsync();

    private sealed class Reader : IGamepadReader
    {
        public GamepadState Read() => GamepadState.Disconnected;
        public int ConnectedCount => 0;
    }

    private sealed class NoMouse : IMouseOutput
    {
        public void Move(int dx, int dy) { }
        public void Button(MouseButton button, bool down) { }
        public void Wheel(int amount) { }
    }

    private sealed class Windows : IWindowControl
    {
        public List<OpenWindow> Open { get; } = [new(1, 10, "Meu Jogo", "jogo"), new(2, 20, "Navegador", "browser")];
        public List<string> Log { get; } = [];
        public bool Hung, Elevated;
        public OpenWindow? Foreground() => Open.FirstOrDefault();
        public IReadOnlyList<OpenWindow> List() => Open;
        public bool IsOpen(OpenWindow w) => Open.Contains(w);
        public bool BringToFront(OpenWindow w) { Log.Add("front " + w.Title); return true; }
        public WindowRequest RequestClose(OpenWindow w)
        {
            Log.Add("close " + w.Title);
            if (Elevated) return WindowRequest.Denied;
            if (!Hung) Open.Remove(w);
            return WindowRequest.Done;
        }
        public bool CanForce(OpenWindow w) => !WindowControl.IsProtected(w.ProcessName);
        public WindowRequest ForceClose(OpenWindow w)
        {
            Log.Add("force " + w.Title);
            if (Elevated) return WindowRequest.Denied;
            Open.Remove(w);
            return WindowRequest.Done;
        }
    }

    private readonly Windows _windows = new();
    private readonly GamepadService _pad = new(new Reader(), new PadMouse(new NoMouse()));
    private readonly QuickMenuViewModel _vm;
    private int _dismissed, _bigPicture;

    public QuickMenuTests()
    {
        _vm = new QuickMenuViewModel(_windows, _pad, () => { _bigPicture++; return Task.CompletedTask; }) { CloseWait = TimeSpan.FromMilliseconds(300) };
        _vm.Dismissed += (_, _) => _dismissed++;
        _vm.Open();
    }

    private string Selected => _vm.Items.Single(i => i.IsSelected).Id;
    private Task Choose(string id) => _vm.Items.First(i => i.Id == "quick-" + id).Run();

    [Fact]
    public void Opens_on_the_safe_choice_and_moves_around()
    {
        Selected.ShouldBe("quick-return");
        _vm.Handle(PadAction.Up);
        Selected.ShouldBe("quick-close"); // wraps
        _vm.Handle(PadAction.Down);
        _vm.Handle(PadAction.Confirm);
        _windows.Log.ShouldBe(["front Meu Jogo"]);
        _dismissed.ShouldBe(1);
    }

    [Fact]
    public async Task Goes_to_big_picture_and_to_another_window_without_closing_anything()
    {
        await Choose("bigpicture");
        _bigPicture.ShouldBe(1);
        _vm.Open();
        await Choose("windows");
        _vm.Items.Select(i => i.Text).ShouldBe(["Meu Jogo", "Navegador"]);
        _vm.Handle(PadAction.Back);
        Selected.ShouldBe("quick-return");
        await Choose("windows");
        _vm.Handle(PadAction.Down);
        _vm.Handle(PadAction.Confirm);
        _windows.Log.ShouldBe(["front Navegador"]);
        _dismissed.ShouldBe(2);
    }

    [Fact]
    public async Task Closing_asks_first_and_starts_on_no()
    {
        await Choose("close");
        Selected.ShouldBe("quick-no");
        _windows.Log.ShouldBeEmpty();
        await Choose("yes");
        _windows.Log.ShouldBe(["close Meu Jogo"]);
        _vm.Message!.ShouldContain("foi fechado");
        _vm.Items.ShouldNotContain(i => i.Id == "quick-close"); // nothing in front any more
    }

    [Fact]
    public async Task A_hung_game_is_forced_only_after_a_second_choice()
    {
        _windows.Hung = true;
        await Choose("close");
        await Choose("yes");
        _windows.Log.ShouldBe(["close Meu Jogo"]);
        Selected.ShouldBe("quick-look");
        await Choose("force");
        _windows.Log.ShouldBe(["close Meu Jogo", "force Meu Jogo"]);
        _vm.Message!.ShouldContain("foi fechado");
    }

    [Fact]
    public async Task Says_when_windows_refuses_or_the_program_is_protected()
    {
        _windows.Elevated = true;
        await Choose("close");
        await Choose("yes");
        await Choose("force");
        _vm.Message!.ShouldContain("administrador");

        _windows.Open.Insert(0, new OpenWindow(3, 30, "Pasta", "explorer"));
        _vm.Open();
        await Choose("close");
        await Choose("yes");
        _vm.Items.ShouldNotContain(i => i.Id == "quick-force");
        WindowControl.IsProtected("Sunshine").ShouldBeTrue(); // it keeps the TV connected
    }

    [Fact]
    public async Task Leaving_the_menu_while_a_game_closes_does_not_change_the_next_screen()
    {
        _windows.Hung = true;
        await Choose("close");
        var closing = Choose("yes");
        _vm.Left();
        _vm.Open();
        await closing;
        Selected.ShouldBe("quick-return");
        _vm.Message.ShouldBeNull();
    }

    [Fact]
    public async Task Mouse_mode_is_switched_from_the_menu()
    {
        await Choose("mouse");
        _pad.MouseMode.ShouldBeTrue();
        _vm.Open();
        _vm.Items.Single(i => i.Id == "quick-mouse").Text.ShouldStartWith("Desligar");
        await Choose("mouse");
        _pad.MouseMode.ShouldBeFalse();
    }
}
