using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Scanning;
using Noru.Database;
using Noru.GameScanner.Common;
using Noru.Settings;

namespace Noru.GameScanner.Library;

/// <summary>A program that looks like a game but is not in the library. Only the user's click adds it.</summary>
/// <param name="GameExecutable">Set when <see cref="ShortcutItem.Target"/> is a launcher and Windows has seen the game it opens.</param>
public sealed record GameSuggestion(ShortcutItem Item, string? GameExecutable)
{
    public string Key => KeyOf(Item.Target, Item.Arguments);
    internal static string KeyOf(string target, string? arguments) => PathNormalizer.Key(target) + (arguments is null ? string.Empty : " " + arguments);
}

/// <summary>What the library already has (or the user removed), so it is not suggested again.</summary>
public sealed record KnownGame(string? InstallPath, string? ExecutablePath, string? Arguments, bool Manual);

/// <summary>
/// Finds games outside the known stores: the user's own shortcuts, and the games Windows itself recorded when they were
/// played (Game Bar's list). Read-only, and it never walks the disk: only the folder of each shortcut is looked at.
/// </summary>
public sealed class GameSuggester(IRegistryReader registry, IDbContextFactory<NoruDbContext> factory, ISettingsService settings, ILogger<GameSuggester> logger)
{
    private const string GameBarKey = @"System\GameConfigStore\Children";

    /// <summary>Folders handled by a store provider: suggesting from them would bring back what the user removed or uninstalled.</summary>
    private static readonly string[] StoreFolders = [@"\steamapps\", @"\Riot Games\", @"\WindowsApps\", @"\XboxGames\", @"\Rockstar Games\Launcher\"];

    /// <summary>Stores, emulators and tools (start of the file name) that look like games but are not.</summary>
    private static readonly string[] NotGames =
    [
        "steam.exe", "epicgameslauncher", "riotclient", "battle.net", "eadesktop", "ealauncher", "origin.exe", "ubisoftconnect", "ubisoftgamelauncher",
        "upc.exe", "uplay", "galaxyclient", "goggalaxy", "overwolf", "curseforge", "playnite", "heroic.exe",
        "pcsx2", "rpcs3", "xenia", "cemu", "snes9x", "bsnes", "retroarch", "dolphin", "yuzu", "ryujinx", "duckstation", "ppsspp",
        "unity.exe", "unity hub", "unrealeditor", "ue4editor", "blender", "obs32", "obs64", "discord", "norugamehub",
    ];

    /// <summary>Anywhere in the file name: installers, uninstallers and game-making tools.</summary>
    private static readonly string[] NotGameWords = ["setup", "install", "unins000", "studio"];

    public async Task<IReadOnlyList<GameSuggestion>> FindAsync(CancellationToken ct = default)
    {
        var shortcuts = await ShortcutCatalog.LoadAsync();
        await using var db = await factory.CreateDbContextAsync(ct);
        var known = await db.GameInstallations.AsNoTracking()
            .Select(i => new KnownGame(i.InstallPath, i.ExecutablePath, i.Arguments, i.Platform!.Key == "manual")).ToListAsync(ct);
        var titles = await db.Games.AsNoTracking().Select(g => g.Title).ToListAsync(ct);
        titles.AddRange((await db.IgnoredInstallations.AsNoTracking().Select(i => i.Title).ToListAsync(ct)).OfType<string>());
        var dismissed = (await settings.GetAsync<SuggestionSettings>(SettingKeys.Suggestions, ct)).Dismissed;
        var found = await Task.Run(() => Pick(shortcuts, RecordedByWindows(), known, titles, dismissed, ct), ct);
        logger.LogInformation("{Count} program(s) look like games outside the library", found.Count);
        return found;
    }

    public async Task DismissAsync(GameSuggestion suggestion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        var cfg = await settings.GetAsync<SuggestionSettings>(SettingKeys.Suggestions, ct);
        if (cfg.Dismissed.Contains(suggestion.Key)) return;
        cfg.Dismissed.Add(suggestion.Key);
        await settings.SetAsync(SettingKeys.Suggestions, cfg, ct);
    }

    /// <summary>Executables Windows marked as games on this PC. Only those that still exist.</summary>
    internal IReadOnlyList<string> RecordedByWindows() =>
        registry.GetSubKeyNames(RegistryRoot.CurrentUser, GameBarKey)
            .Select(k => PathNormalizer.Clean(registry.GetString(RegistryRoot.CurrentUser, $@"{GameBarKey}\{k}", "MatchedExeFullPath")))
            .OfType<string>().Where(File.Exists).DistinctBy(PathNormalizer.Key).ToList();

    internal static List<GameSuggestion> Pick(IReadOnlyList<ShortcutItem> shortcuts, IReadOnlyList<string> recorded, IReadOnlyList<KnownGame> known,
        IReadOnlyList<string> knownTitles, IReadOnlyCollection<string> dismissed, CancellationToken ct = default)
    {
        var titles = knownTitles.Select(TitleNormalizer.Normalize).ToHashSet(StringComparer.Ordinal);
        recorded = recorded.Where(r => !Excluded(r)).ToList();
        var result = new List<GameSuggestion>();
        var covered = new List<string>(); // game folders already explained by a shortcut, suggested or not
        foreach (var s in shortcuts)
        {
            ct.ThrowIfCancellationRequested();
            if (Excluded(s.Target)) continue;
            var folder = GameFolder(s.Target);
            var games = recorded.Where(r => PathNormalizer.Key(r) == PathNormalizer.Key(s.Target) || (folder is not null && PathNormalizer.IsSameOrInside(r, folder))).ToList();
            var launcher = IsLauncher(s);
            if (games.Count == 0 && !launcher && (folder is null || !HasGameFiles(folder, ct))) continue;
            if (folder is not null) covered.Add(folder);
            if (InLibrary(s.Target, s.Arguments, known) || titles.Contains(TitleNormalizer.Normalize(s.Title))) continue;
            result.Add(new GameSuggestion(s, launcher && games.Count == 1 && PathNormalizer.Key(games[0]) != PathNormalizer.Key(s.Target) ? games[0] : null));
        }
        foreach (var exe in recorded)
        {
            if (covered.Any(c => PathNormalizer.IsSameOrInside(exe, c)) || InLibrary(exe, null, known)) continue;
            var title = TitleOf(exe);
            if (titles.Contains(TitleNormalizer.Normalize(title))) continue;
            result.Add(new GameSuggestion(new ShortcutItem(title, exe, null, null, ShortcutOrigin.Windows), null));
        }
        return result.Where(r => !dismissed.Contains(r.Key)).DistinctBy(r => TitleNormalizer.Normalize(r.Item.Title))
            .OrderBy(r => r.Item.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static bool Excluded(string exe) =>
        StoreFolders.Any(f => exe.Contains(f, StringComparison.OrdinalIgnoreCase))
        || NotGames.Any(n => Path.GetFileName(exe).StartsWith(n, StringComparison.OrdinalIgnoreCase))
        || NotGameWords.Any(n => Path.GetFileName(exe).Contains(n, StringComparison.OrdinalIgnoreCase));

    private static bool IsLauncher(ShortcutItem s) =>
        Path.GetFileNameWithoutExtension(s.Target).Contains("launcher", StringComparison.OrdinalIgnoreCase)
        || s.Title.Contains("launcher", StringComparison.OrdinalIgnoreCase);

    private static bool InLibrary(string exe, string? arguments, IReadOnlyList<KnownGame> known) => known.Any(k =>
        PathNormalizer.Key(k.ExecutablePath) == PathNormalizer.Key(exe)
            ? !k.Manual || arguments is null || k.Arguments == arguments // one launcher, several games
            : k.InstallPath is not null && !IsShared(k.InstallPath) && PathNormalizer.IsSameOrInside(exe, k.InstallPath));

    /// <summary>The folder that holds the whole game; null when the program sits in a folder shared with others.</summary>
    internal static string? GameFolder(string exe)
    {
        var dir = Path.GetDirectoryName(exe);
        if (dir is null || IsShared(dir)) return null;
        if (Path.GetFileName(dir).ToUpperInvariant() is "LAUNCHER" or "BIN" or "BIN64" or "X64" && Path.GetDirectoryName(dir) is { } parent && !IsShared(parent)) return parent;
        return dir;
    }

    private static bool IsShared(string dir)
    {
        if (Path.GetPathRoot(dir)?.TrimEnd('\\').Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) == true) return true;
        var key = PathNormalizer.Key(dir);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] shared =
        [
            profile, Path.Combine(profile, "Downloads"), local, Path.Combine(local, "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ];
        return shared.Any(s => PathNormalizer.Key(s) == key);
    }

    /// <summary>Files that game engines and anti-cheats leave next to a game. Bounded: a few levels, a few thousand names.</summary>
    internal static bool HasGameFiles(string folder, CancellationToken ct)
    {
        if (File.Exists(Path.Combine(folder, "resources", "app.asar"))) return false; // Electron: overlays and companions ship game libraries too
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true };
        try
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(folder, "*", options).Take(4000))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path);
                if (name.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase) || GameFiles.Contains(name)) return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* not readable: no evidence */ }
        return false;
    }

    private static readonly HashSet<string> GameFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "UnityPlayer.dll", "GameAssembly.dll", "steam_api.dll", "steam_api64.dll", "data.win", "Paks", "bink2w64.dll",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BattlEye", "AntiCheatExpert", "EOSSDK-Win64-Shipping.dll",
    };

    private static string TitleOf(string exe)
    {
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            if (!string.IsNullOrWhiteSpace(info.ProductName) && !info.ProductName.Contains("Unreal", StringComparison.OrdinalIgnoreCase)) return info.ProductName.Trim();
        }
        catch (IOException) { }
        return Path.GetFileNameWithoutExtension(exe).Replace('_', ' ');
    }
}
