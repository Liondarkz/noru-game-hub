namespace Noru.Metadata.Sources;

/// <summary>
/// Public box art from the libretro-thumbnails project (one GitHub repository per system), looked up by the ROM's file name
/// in No-Intro/Redump style ("Super Metroid (Japan, USA) (En,Ja).png"). No key, images only; ROMs are never sent anywhere.
/// </summary>
public static class LibretroThumbnails
{
    // thumbnails.libretro.com answered with an empty index on 2026-12-20; the official GitHub repositories serve the same files.
    public const string BaseUrl = "https://raw.githubusercontent.com/libretro-thumbnails";

    private static readonly Dictionary<string, string> Systems = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nes"] = "Nintendo - Nintendo Entertainment System",
        ["snes"] = "Nintendo - Super Nintendo Entertainment System",
        ["n64"] = "Nintendo - Nintendo 64",
        ["gb"] = "Nintendo - Game Boy",
        ["gbc"] = "Nintendo - Game Boy Color",
        ["gba"] = "Nintendo - Game Boy Advance",
        ["nds"] = "Nintendo - Nintendo DS",
        ["3ds"] = "Nintendo - Nintendo 3DS",
        ["gamecube"] = "Nintendo - GameCube",
        ["wii"] = "Nintendo - Wii",
        ["ps1"] = "Sony - PlayStation",
        ["ps2"] = "Sony - PlayStation 2",
        ["psp"] = "Sony - PlayStation Portable",
        ["mastersystem"] = "Sega - Master System - Mark III",
        ["megadrive"] = "Sega - Mega Drive - Genesis",
        ["segacd"] = "Sega - Mega-CD - Sega CD",
        ["saturn"] = "Sega - Saturn",
        ["dreamcast"] = "Sega - Dreamcast",
        ["arcade"] = "MAME",
        ["neogeo"] = "SNK - Neo Geo",
    };

    public static bool Supports(string? consoleKey) => consoleKey is not null && Systems.ContainsKey(consoleKey);

    /// <summary>Box art URL for a ROM, or null when the console is not covered (e.g. Wii U).</summary>
    public static string? CoverUrl(string? consoleKey, string romPath)
    {
        if (consoleKey is null || !Systems.TryGetValue(consoleKey, out var system)) return null;
        var name = Path.GetFileNameWithoutExtension(romPath);
        if (string.IsNullOrWhiteSpace(name)) return null;
        return $"{BaseUrl}/{system.Replace(' ', '_')}/master/Named_Boxarts/{Uri.EscapeDataString(SafeName(name))}.png";
    }

    /// <summary>libretro replaces these characters with '_' in thumbnail file names.</summary>
    public static string SafeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var chars = name.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if ("&*/:`<>?\\|\"".Contains(chars[i], StringComparison.Ordinal)) chars[i] = '_';
        return new string(chars);
    }
}
