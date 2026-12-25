using System.Runtime.InteropServices;

namespace Noru.Streaming.Sunshine;

/// <summary>The main monitor now, and the refresh rates it offers at this resolution. Read-only.</summary>
public sealed record MonitorInfo(int Width, int Height, int Hz, IReadOnlyList<int> Rates)
{
    /// <summary>59 is how Windows lists 59.94 Hz: the same thing for a 60 FPS stream.</summary>
    public bool Offers60 => Rates.Any(r => r is 59 or 60);
    public bool Is60 => Hz is 59 or 60;
}

public enum DisplayMatchState { Off, On, Custom }

/// <summary>
/// Sunshine can switch the monitor to the frame rate the TV asked for and put it back afterwards. It ships turned off,
/// and a monitor at 100 Hz feeding a 60 FPS stream repeats and skips frames unevenly. Applied only after the user confirms.
/// </summary>
public static class DisplayMatch
{
    private const string Configuration = "dd_configuration_option";
    private const string RefreshRate = "dd_refresh_rate_option";
    /// <summary>Lightest mode: needs the monitor to be on, never turns monitors on or off or changes the main one.</summary>
    private const string Lightest = "verify_only";
    private const string Disabled = "disabled";

    public static DisplayMatchState State(IReadOnlyDictionary<string, string> conf)
    {
        ArgumentNullException.ThrowIfNull(conf);
        if (!IsActive(conf)) return DisplayMatchState.Off;
        return Value(conf, RefreshRate) switch
        {
            null or "auto" => DisplayMatchState.On,
            Disabled => DisplayMatchState.Off,
            _ => DisplayMatchState.Custom, // a fixed rate the user typed in Sunshine
        };
    }

    /// <summary>Everything the user has set, plus the refresh rate switch.</summary>
    public static Dictionary<string, string> Enable(IReadOnlyDictionary<string, string> conf)
    {
        ArgumentNullException.ThrowIfNull(conf);
        var merged = new Dictionary<string, string>(conf, StringComparer.OrdinalIgnoreCase) { [RefreshRate] = "auto" };
        if (IsActive(conf)) return merged; // the user already lets Sunshine manage the monitor: keep the way they chose
        merged[Configuration] = Lightest;
        // Turning the feature on would also bring these along; only the refresh rate was asked for.
        merged.TryAdd("dd_resolution_option", Disabled);
        merged.TryAdd("dd_hdr_option", Disabled);
        // Otherwise the monitor stays at 60 Hz while a game is left open after the TV disconnects.
        merged.TryAdd("dd_config_revert_on_disconnect", "enabled");
        return merged;
    }

    public static Dictionary<string, string> Disable(IReadOnlyDictionary<string, string> conf)
    {
        ArgumentNullException.ThrowIfNull(conf);
        var merged = new Dictionary<string, string>(conf, StringComparer.OrdinalIgnoreCase);
        if (string.Equals(Value(conf, Configuration), Lightest, StringComparison.OrdinalIgnoreCase)) merged[Configuration] = Disabled;
        else merged[RefreshRate] = Disabled; // the user's own monitor setup keeps working
        return merged;
    }

    public static string Describe(MonitorInfo? monitor, DisplayMatchState state)
    {
        var now = monitor is null ? "Não consegui ler a taxa do monitor." : $"Seu monitor principal está em {monitor.Hz} Hz.";
        return state switch
        {
            DisplayMatchState.On => $"✔ Ligado: ao transmitir, o Sunshine passa o monitor para a taxa pedida pela TV e depois volta ao normal. {now}",
            DisplayMatchState.Custom => $"O Sunshine está com uma taxa fixa que você escolheu no painel dele. O NORU não mexe nela. {now}",
            _ when monitor is { Offers60: false } => $"{now} Ele não oferece 60 Hz nesta resolução, então não há o que ajustar.",
            _ when monitor is { Is60: true } => $"{now} É a mesma taxa da transmissão, então não há o que ajustar.",
            _ => $"{now} A transmissão para a TV é de 60 quadros por segundo, e essa diferença pode causar pequenos trancos. " +
                 "O Sunshine pode igualar o monitor só durante a transmissão.",
        };
    }

    private static bool IsActive(IReadOnlyDictionary<string, string> conf) =>
        Value(conf, Configuration) is { } v && !v.Equals(Disabled, StringComparison.OrdinalIgnoreCase);

    private static string? Value(IReadOnlyDictionary<string, string> conf, string key) =>
        conf.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim().ToLowerInvariant() : null;
}

/// <summary>Asks Windows about the main monitor. Never changes a display mode.</summary>
public static class MonitorProbe
{
    private const int CurrentSettings = -1;

    public static MonitorInfo? Read()
    {
        var mode = NewMode();
        if (!EnumDisplaySettingsW(null, CurrentSettings, ref mode)) return null;
        var (width, height, hz) = (mode.Width, mode.Height, mode.Frequency);
        var rates = new SortedSet<int>();
        for (var i = 0; EnumDisplaySettingsW(null, i, ref mode); i++)
            if (mode.Width == width && mode.Height == height) rates.Add(mode.Frequency);
        return new MonitorInfo(width, height, hz, [.. rates]);
    }

    private static DeviceMode NewMode() => new() { Size = (short)Marshal.SizeOf<DeviceMode>() };

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string? device, int mode, ref DeviceMode settings);

    /// <summary>DEVMODEW, display variant.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DeviceMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TtOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPixel, Width, Height, Flags, Frequency, IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
}
