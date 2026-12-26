using System.Runtime.InteropServices;

namespace Noru.BigPicture.Input;

/// <summary>XInput button bits (XINPUT_GAMEPAD_*). GameSir/8BitDo/Xbox pads and the virtual Xbox pad Sunshine
/// creates for a Moonlight client all report through XInput.</summary>
[Flags]
public enum GamepadButton : ushort
{
    None = 0,
    DPadUp = 0x0001,
    DPadDown = 0x0002,
    DPadLeft = 0x0004,
    DPadRight = 0x0008,
    Start = 0x0010,
    Back = 0x0020,
    LeftThumb = 0x0040,
    RightThumb = 0x0080,
    LeftShoulder = 0x0100,
    RightShoulder = 0x0200,
    A = 0x1000,
    B = 0x2000,
    X = 0x4000,
    Y = 0x8000,
}

public readonly record struct GamepadState(bool Connected, GamepadButton Buttons, short LeftX, short LeftY,
    short RightX = 0, short RightY = 0, byte LeftTrigger = 0, byte RightTrigger = 0)
{
    public static GamepadState Disconnected => new(false, GamepadButton.None, 0, 0);
}

public interface IGamepadReader
{
    /// <summary>All connected pads merged (buttons OR'ed, each stick with the largest deflection).</summary>
    GamepadState Read();
    int ConnectedCount { get; }
}

public sealed partial class XInputReader : IGamepadReader
{
    private const uint ErrorSuccess = 0;
    private bool _unavailable;

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }

    [LibraryImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static partial uint XInputGetState(uint userIndex, out XInputState state);

    public int ConnectedCount { get; private set; }

    public GamepadState Read()
    {
        if (_unavailable) return GamepadState.Disconnected;
        var buttons = GamepadButton.None;
        short lx = 0, ly = 0, rx = 0, ry = 0;
        byte lt = 0, rt = 0;
        var connected = 0;
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out var s) != ErrorSuccess) continue;
                connected++;
                buttons |= (GamepadButton)s.Gamepad.Buttons;
                if (Math.Abs((int)s.Gamepad.ThumbLX) + Math.Abs((int)s.Gamepad.ThumbLY) > Math.Abs((int)lx) + Math.Abs((int)ly))
                {
                    lx = s.Gamepad.ThumbLX;
                    ly = s.Gamepad.ThumbLY;
                }
                if (Math.Abs((int)s.Gamepad.ThumbRX) + Math.Abs((int)s.Gamepad.ThumbRY) > Math.Abs((int)rx) + Math.Abs((int)ry))
                {
                    rx = s.Gamepad.ThumbRX;
                    ry = s.Gamepad.ThumbRY;
                }
                lt = Math.Max(lt, s.Gamepad.LeftTrigger);
                rt = Math.Max(rt, s.Gamepad.RightTrigger);
            }
        }
        catch (DllNotFoundException) { _unavailable = true; }
        catch (EntryPointNotFoundException) { _unavailable = true; }
        ConnectedCount = connected;
        return connected == 0 ? GamepadState.Disconnected : new GamepadState(true, buttons, lx, ly, rx, ry, lt, rt);
    }
}
