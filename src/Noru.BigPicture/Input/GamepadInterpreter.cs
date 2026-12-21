namespace Noru.BigPicture.Input;

public enum PadAction
{
    None = 0,
    Up, Down, Left, Right,
    Confirm, Back, Favorite, Details, Menu, View, PrevSection, NextSection,
    /// <summary>View + Menu held for a second: bring Big Picture back over a running game (never closes the game).</summary>
    ReturnToBigPicture,
}

/// <summary>Button layout for the remappable actions. Directions are always D-pad and left stick.</summary>
public sealed class ControllerLayout
{
    public static readonly IReadOnlyList<PadAction> Remappable =
        [PadAction.Confirm, PadAction.Back, PadAction.Favorite, PadAction.Details, PadAction.Menu, PadAction.View, PadAction.PrevSection, PadAction.NextSection];

    public static readonly IReadOnlyDictionary<PadAction, GamepadButton> Default = new Dictionary<PadAction, GamepadButton>
    {
        [PadAction.Confirm] = GamepadButton.A,
        [PadAction.Back] = GamepadButton.B,
        [PadAction.Favorite] = GamepadButton.X,
        [PadAction.Details] = GamepadButton.Y,
        [PadAction.Menu] = GamepadButton.Start,
        [PadAction.View] = GamepadButton.Back,
        [PadAction.PrevSection] = GamepadButton.LeftShoulder,
        [PadAction.NextSection] = GamepadButton.RightShoulder,
    };

    public static readonly IReadOnlyList<GamepadButton> AssignableButtons =
    [
        GamepadButton.A, GamepadButton.B, GamepadButton.X, GamepadButton.Y, GamepadButton.Start, GamepadButton.Back,
        GamepadButton.LeftShoulder, GamepadButton.RightShoulder, GamepadButton.LeftThumb, GamepadButton.RightThumb,
    ];

    private readonly Dictionary<PadAction, GamepadButton> _map;

    public ControllerLayout(IReadOnlyDictionary<string, string>? saved = null)
    {
        _map = new Dictionary<PadAction, GamepadButton>(Default);
        if (saved is null) return;
        foreach (var (k, v) in saved)
        {
            if (Enum.TryParse<PadAction>(k, out var action) && Remappable.Contains(action)
                && Enum.TryParse<GamepadButton>(v, out var button) && AssignableButtons.Contains(button))
                _map[action] = button;
        }
        // A broken saved layout (two actions on one button, or Confirm/Back missing) falls back to the default.
        if (_map.Values.Distinct().Count() != _map.Count) _map = new Dictionary<PadAction, GamepadButton>(Default);
    }

    public GamepadButton this[PadAction action] => _map[action];

    public PadAction ActionFor(GamepadButton button) => _map.FirstOrDefault(p => p.Value == button).Key;

    /// <summary>Assigns a button; the action that had it gets this action's old button (swap), so nothing is left without a button.</summary>
    public void Assign(PadAction action, GamepadButton button)
    {
        if (!Remappable.Contains(action) || !AssignableButtons.Contains(button)) return;
        var old = _map[action];
        var other = ActionFor(button);
        if (other != PadAction.None && other != action) _map[other] = old;
        _map[action] = button;
    }

    public Dictionary<string, string> ToSettings() => _map.ToDictionary(p => p.Key.ToString(), p => p.Value.ToString());

    public static string ButtonLabel(GamepadButton b) => b switch
    {
        GamepadButton.Start => "Menu (Start)",
        GamepadButton.Back => "Exibir (Select)",
        GamepadButton.LeftShoulder => "LB",
        GamepadButton.RightShoulder => "RB",
        GamepadButton.LeftThumb => "L3",
        GamepadButton.RightThumb => "R3",
        _ => b.ToString(),
    };

    public static string ActionLabel(PadAction a) => a switch
    {
        PadAction.Confirm => "Confirmar",
        PadAction.Back => "Voltar",
        PadAction.Favorite => "Favoritar",
        PadAction.Details => "Detalhes",
        PadAction.Menu => "Menu",
        PadAction.View => "Trocar visão",
        PadAction.PrevSection => "Seção anterior",
        PadAction.NextSection => "Próxima seção",
        _ => a.ToString(),
    };
}

/// <summary>Turns raw pad states into navigation actions: edge-triggered buttons, D-pad/stick with dead zone and
/// key-repeat, and the View+Menu chord. Pure logic (time is passed in) so it is unit-tested without hardware.</summary>
public sealed class GamepadInterpreter(ControllerLayout layout, double deadzone = 0.35, int repeatDelayMs = 400, int repeatIntervalMs = 120)
{
    public static readonly TimeSpan ChordHold = TimeSpan.FromSeconds(1);

    private GamepadButton _previous;
    private PadAction _heldDirection;
    private TimeSpan _nextRepeat;
    private TimeSpan? _chordSince;
    private bool _chordFired;
    private bool _chordFormed;

    public ControllerLayout Layout { get; set; } = layout;
    public double Deadzone { get; set; } = Math.Clamp(deadzone, 0.1, 0.9);

    /// <summary>Buttons that went down in the last update (for "press the new button" when remapping).</summary>
    public GamepadButton JustPressed { get; private set; }

    public IReadOnlyList<PadAction> Update(GamepadState state, TimeSpan now)
    {
        var actions = new List<PadAction>();
        var buttons = state.Connected ? state.Buttons : GamepadButton.None;
        var pressed = buttons & ~_previous;
        var released = _previous & ~buttons;
        JustPressed = pressed;

        // Directions with repeat.
        var direction = state.Connected ? Direction(state) : PadAction.None;
        if (direction != _heldDirection)
        {
            _heldDirection = direction;
            if (direction != PadAction.None)
            {
                actions.Add(direction);
                _nextRepeat = now + TimeSpan.FromMilliseconds(repeatDelayMs);
            }
        }
        else if (direction != PadAction.None && now >= _nextRepeat)
        {
            actions.Add(direction);
            _nextRepeat = now + TimeSpan.FromMilliseconds(repeatIntervalMs);
        }

        // View + Menu chord.
        var menuButton = Layout[PadAction.Menu];
        var viewButton = Layout[PadAction.View];
        var chordDown = (buttons & menuButton) != 0 && (buttons & viewButton) != 0;
        if (chordDown)
        {
            _chordFormed = true;
            _chordSince ??= now;
            if (!_chordFired && now - _chordSince >= ChordHold)
            {
                _chordFired = true;
                actions.Add(PadAction.ReturnToBigPicture);
            }
        }
        else _chordSince = null;

        foreach (var button in ControllerLayout.AssignableButtons)
        {
            var action = Layout.ActionFor(button);
            if (action == PadAction.None) continue;
            if (action is PadAction.Menu or PadAction.View)
            {
                // Fired on release so holding both for the chord does not also open the menu.
                if ((released & button) != 0 && !_chordFormed) actions.Add(action);
            }
            else if ((pressed & button) != 0) actions.Add(action);
        }
        if ((buttons & (menuButton | viewButton)) == 0)
        {
            _chordFormed = false;
            _chordFired = false;
        }

        _previous = buttons;
        return actions;
    }

    private PadAction Direction(GamepadState s)
    {
        if ((s.Buttons & GamepadButton.DPadUp) != 0) return PadAction.Up;
        if ((s.Buttons & GamepadButton.DPadDown) != 0) return PadAction.Down;
        if ((s.Buttons & GamepadButton.DPadLeft) != 0) return PadAction.Left;
        if ((s.Buttons & GamepadButton.DPadRight) != 0) return PadAction.Right;
        var x = s.LeftX / 32767.0;
        var y = s.LeftY / 32767.0;
        if (Math.Max(Math.Abs(x), Math.Abs(y)) < Deadzone) return PadAction.None;
        return Math.Abs(x) > Math.Abs(y) ? (x > 0 ? PadAction.Right : PadAction.Left) : (y > 0 ? PadAction.Up : PadAction.Down);
    }
}
