using System.Diagnostics;

namespace Noru.BigPicture.Input;

/// <summary>Polls the pads at ~60 Hz on a background task and raises actions. Consumers marshal to the UI thread.</summary>
public sealed class GamepadService(IGamepadReader reader, PadMouse mouse) : IAsyncDisposable
{
    private volatile bool _mouseMode;
    private volatile bool _menuOpen;

    /// <summary>The pad is moving the Windows mouse; the other NORU windows leave it alone.</summary>
    public bool MouseMode { get => _mouseMode; set => _mouseMode = value; }

    /// <summary>The quick menu is on the screen and is the only one listening to the pad.</summary>
    public bool MenuOpen { get => _menuOpen; set => _menuOpen = value; }

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private int _connected = -1;

    public GamepadInterpreter Interpreter { get; } = new(new ControllerLayout());

    public event EventHandler<PadAction>? ActionRaised;
    public event EventHandler<GamepadButton>? ButtonPressed;
    public event EventHandler<int>? ConnectionChanged;

    public int ConnectedCount => Math.Max(0, _connected);

    public void Start()
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16));
        var idle = 0;
        var last = clock.Elapsed;
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                // Without a pad, check only every ~1 s (XInput on empty slots is comparatively slow).
                if (_connected == 0 && ++idle % 60 != 0) continue;
                var state = reader.Read();
                if (reader.ConnectedCount != _connected)
                {
                    _connected = reader.ConnectedCount;
                    ConnectionChanged?.Invoke(this, _connected);
                }
                var now = clock.Elapsed;
                mouse.Update(state, now - last, MouseMode && !MenuOpen);
                last = now;
                var actions = Interpreter.Update(state, now);
                if (Interpreter.JustPressed != GamepadButton.None) ButtonPressed?.Invoke(this, Interpreter.JustPressed);
                foreach (var a in actions) ActionRaised?.Invoke(this, a);
            }
        }
        catch (OperationCanceledException) { }
        finally { mouse.Update(GamepadState.Disconnected, TimeSpan.Zero, false); } // never leave a button held
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is null) return;
        await _cts.CancelAsync();
        if (_loop is not null) await _loop.ConfigureAwait(false);
        _cts.Dispose();
    }
}
