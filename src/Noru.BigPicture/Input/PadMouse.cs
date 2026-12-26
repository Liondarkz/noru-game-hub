using System.Runtime.InteropServices;

namespace Noru.BigPicture.Input;

public enum MouseButton { Left, Right }

public interface IMouseOutput
{
    void Move(int dx, int dy);
    void Button(MouseButton button, bool down);
    /// <summary>120 = one wheel notch, positive = up.</summary>
    void Wheel(int amount);
}

/// <summary>Turns the pad into a mouse while the user has the mode on: right stick moves, A/LT click, B/RT right-click
/// (the triggers are the same as in Moonlight's own virtual mouse), left stick scrolls.</summary>
public sealed class PadMouse(IMouseOutput output)
{
    private const double Dead = 0.15;
    private const double PixelsPerSecond = 1700;
    private const double WheelPerSecond = 1500;
    private const byte TriggerPoint = 64;

    private double _x, _y, _wheel;
    private bool _left, _right;
    private bool _armed;

    /// <summary>One poll. <paramref name="active"/> false lets go of everything (mode off, menu open, pad gone).</summary>
    public void Update(GamepadState state, TimeSpan elapsed, bool active)
    {
        if (!active || !state.Connected)
        {
            Set(false, false);
            (_x, _y, _wheel, _armed) = (0, 0, 0, false);
            return;
        }
        var left = (state.Buttons & GamepadButton.A) != 0 || state.LeftTrigger > TriggerPoint;
        var right = (state.Buttons & GamepadButton.B) != 0 || state.RightTrigger > TriggerPoint;
        // The press that chose "Usar como mouse" in the menu must not also click what is behind it.
        if (!_armed)
        {
            if (left || right) return;
            _armed = true;
        }
        Set(left, right);

        // After a stall, never jump across the screen.
        var seconds = Math.Min(elapsed.TotalSeconds, 0.05);
        var (sx, sy) = Curve(state.RightX, state.RightY);
        _x += sx * PixelsPerSecond * seconds;
        _y -= sy * PixelsPerSecond * seconds;
        var (dx, dy) = ((int)_x, (int)_y);
        if (dx != 0 || dy != 0) output.Move(dx, dy);
        _x -= dx;
        _y -= dy;

        _wheel += Curve(0, state.LeftY).Y * WheelPerSecond * seconds;
        var wheel = (int)(_wheel / 30) * 30;
        if (wheel != 0) output.Wheel(wheel);
        _wheel -= wheel;
    }

    private void Set(bool left, bool right)
    {
        if (left != _left) output.Button(MouseButton.Left, _left = left);
        if (right != _right) output.Button(MouseButton.Right, _right = right);
    }

    /// <summary>Dead zone removed, then squared: small movements are precise and full tilt crosses the screen in about a second.</summary>
    private static (double X, double Y) Curve(short rawX, short rawY)
    {
        var (x, y) = (rawX / 32767.0, rawY / 32767.0);
        var length = Math.Sqrt(x * x + y * y);
        if (length <= Dead) return (0, 0);
        var scaled = Math.Pow((Math.Min(length, 1) - Dead) / (1 - Dead), 2);
        return (x / length * scaled, y / length * scaled);
    }
}

/// <summary>SendInput. Windows ignores it over windows that run as administrator; NORU does not elevate itself to get around that.</summary>
public sealed partial class WindowsMouseOutput : IMouseOutput
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx, Dy;
        public int Data;
        public uint Flags, Time;
        public nuint Extra;
    }

    /// <summary>INPUT; the mouse member is the largest of its union, so the size matches.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint SendInput(uint count, in Input input, int size);

    private static void Send(uint flags, int dx = 0, int dy = 0, int data = 0) =>
        _ = SendInput(1, new Input { Type = 0, Mouse = new MouseInput { Dx = dx, Dy = dy, Data = data, Flags = flags } }, Marshal.SizeOf<Input>());

    public void Move(int dx, int dy) => Send(0x0001, dx, dy);

    public void Button(MouseButton button, bool down) => Send((button, down) switch
    {
        (MouseButton.Left, true) => 0x0002u,
        (MouseButton.Left, false) => 0x0004u,
        (_, true) => 0x0008u,
        _ => 0x0010u,
    });

    public void Wheel(int amount) => Send(0x0800, data: amount);
}
