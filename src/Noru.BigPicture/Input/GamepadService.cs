using System.Diagnostics;

namespace Noru.BigPicture.Input;

/// <summary>Polls the pads at ~60 Hz on a background task and raises actions. Consumers marshal to the UI thread.</summary>
public sealed class GamepadService(IGamepadReader reader) : IAsyncDisposable
{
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
                var actions = Interpreter.Update(state, clock.Elapsed);
                if (Interpreter.JustPressed != GamepadButton.None) ButtonPressed?.Invoke(this, Interpreter.JustPressed);
                foreach (var a in actions) ActionRaised?.Invoke(this, a);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is null) return;
        await _cts.CancelAsync();
        if (_loop is not null) await _loop.ConfigureAwait(false);
        _cts.Dispose();
    }
}
