namespace Noru.Settings;

/// <summary>Setting keys and typed sections persisted in the Settings table.</summary>
public static class SettingKeys
{
    public const string Appearance = "appearance";
    public const string Library = "library";
    public const string Diagnostics = "diagnostics";
    public const string Window = "window";
    public const string Metadata = "metadata";
    public const string Launcher = "launcher";
    public const string Emulators = "emulators";
    public const string Streaming = "streaming";
    public const string BigPicture = "bigpicture";
    public const string Updates = "updates";
    public const string Tray = "tray";
    public const string Suggestions = "suggestions";
    /// <summary>Secret (DPAPI) key name for the Sunshine Web UI user name and password.</summary>
    public const string SunshineCredentialsSecret = "sunshine.credentials";
    /// <summary>Secret (DPAPI) key name for the user's SteamGridDB API key.</summary>
    public const string SteamGridDbApiKeySecret = "steamgriddb.apikey";
}

public sealed class MetadataSettings
{
    /// <summary>Download covers/descriptions automatically for games that have none.</summary>
    public bool AutoDownload { get; set; } = true;
    /// <summary>Steam Store language for descriptions and genres ("brazilian", "english"...).</summary>
    public string Language { get; set; } = "brazilian";
    /// <summary>Try to match non-Steam games to the Steam catalog by exact title (for art only).</summary>
    public bool MatchNonSteamGames { get; set; } = true;
}

public sealed class AppearanceSettings
{
    /// <summary>One of the accent keys defined by the theme ("violet", "blue", "cyan").</summary>
    public string Accent { get; set; } = "violet";
    public bool ReduceAnimations { get; set; }
    /// <summary>Slow lights behind the pages and Big Picture. They stop while another window is in front.</summary>
    public bool AnimatedBackground { get; set; } = true;
    /// <summary>Opening animation with the NORU logo when the main window opens. Off until the user turns it on.</summary>
    public bool ShowIntro { get; set; }
}

public sealed class LibrarySettings
{
    /// <summary>Scan for new/removed games when NORU starts (respecting the minimum interval).</summary>
    public bool ScanOnStartup { get; set; } = true;
    /// <summary>Also scan periodically while NORU stays open.</summary>
    public bool PeriodicScan { get; set; }
    /// <summary>While NORU is open, scan as soon as Steam finishes installing (or removes) a game.</summary>
    public bool WatchSteam { get; set; } = true;
    /// <summary>Minimum interval between automatic scans (startup and periodic). Manual scans ignore it.</summary>
    public int MinimumHoursBetweenAutomaticScans { get; set; } = 6;
}

public sealed class DiagnosticsSettings
{
    /// <summary>Serilog level name: Verbose, Debug, Information, Warning, Error.</summary>
    public string MinimumLogLevel { get; set; } = "Information";
}

public sealed class WindowSettings
{
    public double Width { get; set; } = 1440;
    public double Height { get; set; } = 900;
    public bool Maximized { get; set; }
}

/// <summary>Programs the user said are not games ("Não é jogo").</summary>
public sealed class SuggestionSettings
{
    public List<string> Dismissed { get; set; } = [];
}

/// <summary>What closing and minimizing the main window do. Both off: the usual Windows behaviour.</summary>
public sealed class TraySettings
{
    public bool KeepOnClose { get; set; }
    public bool MinimizeToTray { get; set; }
}

public sealed class LauncherSettings
{
    /// <summary>How long to wait for the game's process after launching (launchers may update/log in first).</summary>
    public int StartTimeoutSeconds { get; set; } = 180;
    /// <summary>A session ends after the game's processes have been gone for this long (handles restarts/relaunchers).</summary>
    public int ExitGraceSeconds { get; set; } = 15;
}

/// <summary>Extra folders where NORU looks for emulator executables (besides the usual install locations).</summary>
public sealed class BigPictureSettings
{
    /// <summary>Action name → button name (Noru.BigPicture.Input enums). Missing entries use the default layout.</summary>
    public Dictionary<string, string> Mapping { get; set; } = [];
    /// <summary>Left stick dead zone, 0.1–0.9 of the full range.</summary>
    public double Deadzone { get; set; } = 0.35;
    public int RepeatDelayMs { get; set; } = 400;
    public int RepeatIntervalMs { get; set; } = 120;
    /// <summary>Open NORU directly in Big Picture.</summary>
    public bool OpenOnStartup { get; set; }
    /// <summary>View + Menu held open NORU's menu over any screen while NORU is running.</summary>
    public bool QuickMenu { get; set; } = true;
}

public sealed class StreamingSettings
{
    /// <summary>Thumbprint of Sunshine's self-signed certificate, pinned on the first successful connection.</summary>
    public string? SunshineCertificateThumbprint { get; set; }
    /// <summary>0 = favorites, 1 = every installed game.</summary>
    public int SyncMode { get; set; }
    /// <summary>Games made available through "Jogar na TV" even when outside <see cref="SyncMode"/>.</summary>
    public List<Guid> ExtraGameIds { get; set; } = [];
    /// <summary>Noru.Streaming.Tv.TvSystem value.</summary>
    public int TvSystem { get; set; }
    /// <summary>Noru.Streaming.Tv.TvConnection value.</summary>
    public int TvConnection { get; set; }
}

/// <summary>New-version notice. NORU never installs anything without the user's click.</summary>
public sealed class UpdateSettings
{
    /// <summary>Ask GitHub once a day whether there is a newer version.</summary>
    public bool Notify { get; set; } = true;
    public DateTimeOffset? LastCheck { get; set; }
    /// <summary>Latest version seen ("0.9.0"); while it is newer than the running one, the notice comes back on every start.</summary>
    public string? LatestVersion { get; set; }
}

public sealed class EmulatorSettings
{
    public List<string> SearchFolders { get; set; } = [];
}
