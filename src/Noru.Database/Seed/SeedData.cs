using Noru.Core.Domain;

namespace Noru.Database.Seed;

/// <summary>Reference data inserted by migrations. Ids are stable: never renumber, only append.</summary>
public static class SeedData
{
    public const string DefaultStreamingProfileName = "NORU TV — LOW LATENCY 1080P60";

    public static readonly Platform[] Platforms =
    [
        new() { Id = 1, Key = "steam", Name = "Steam", Kind = PlatformKind.PcStore },
        new() { Id = 2, Key = "epic", Name = "Epic Games Store", Kind = PlatformKind.PcStore },
        new() { Id = 3, Key = "gog", Name = "GOG Galaxy", Kind = PlatformKind.PcStore },
        new() { Id = 4, Key = "ubisoft", Name = "Ubisoft Connect", Kind = PlatformKind.PcStore },
        new() { Id = 5, Key = "ea", Name = "EA App", Kind = PlatformKind.PcStore },
        new() { Id = 6, Key = "battlenet", Name = "Battle.net", Kind = PlatformKind.PcStore },
        new() { Id = 7, Key = "xbox", Name = "Xbox / Microsoft Store", Kind = PlatformKind.PcStore },
        new() { Id = 8, Key = "riot", Name = "Riot Games", Kind = PlatformKind.PcStore },
        new() { Id = 9, Key = "rockstar", Name = "Rockstar Games Launcher", Kind = PlatformKind.PcStore },
        new() { Id = 10, Key = "manual", Name = "Manual / Independente", Kind = PlatformKind.Manual },
        new() { Id = 11, Key = "emulated", Name = "Emulação", Kind = PlatformKind.Emulated },
    ];

    public static readonly GameConsole[] Consoles =
    [
        C(1, "nes", "Nintendo", "NES", ".nes;.zip;.7z"),
        C(2, "snes", "Nintendo", "Super Nintendo", ".sfc;.smc;.zip;.7z"),
        C(3, "n64", "Nintendo", "Nintendo 64", ".n64;.z64;.v64;.zip;.7z"),
        C(4, "gb", "Nintendo", "Game Boy", ".gb;.zip;.7z"),
        C(5, "gbc", "Nintendo", "Game Boy Color", ".gbc;.zip;.7z"),
        C(6, "gba", "Nintendo", "Game Boy Advance", ".gba;.zip;.7z"),
        C(7, "nds", "Nintendo", "Nintendo DS", ".nds;.zip;.7z"),
        C(8, "3ds", "Nintendo", "Nintendo 3DS", ".3ds;.cci;.cxi;.3dsx"),
        C(9, "gamecube", "Nintendo", "GameCube", ".iso;.gcm;.rvz;.ciso"),
        C(10, "wii", "Nintendo", "Wii", ".iso;.wbfs;.rvz;.wad"),
        C(11, "wiiu", "Nintendo", "Wii U", ".wua;.wud;.wux;.rpx"),
        C(12, "switch", "Nintendo", "Nintendo Switch", ".nsp;.xci"),
        C(13, "ps1", "Sony", "PlayStation", ".cue;.chd;.pbp;.m3u;.iso"),
        C(14, "ps2", "Sony", "PlayStation 2", ".iso;.chd;.cso;.bin"),
        C(15, "ps3", "Sony", "PlayStation 3", ".iso;.pkg"),
        C(16, "psp", "Sony", "PSP", ".iso;.cso;.pbp;.chd"),
        C(17, "psvita", "Sony", "PS Vita", ".vpk;.zip"),
        C(18, "xbox", "Microsoft", "Xbox", ".iso;.xiso"),
        C(19, "xbox360", "Microsoft", "Xbox 360", ".iso;.xex;.zar"),
        C(20, "mastersystem", "Sega", "Master System", ".sms;.zip;.7z"),
        C(21, "megadrive", "Sega", "Mega Drive", ".md;.gen;.smd;.bin;.zip;.7z"),
        C(22, "segacd", "Sega", "Sega CD", ".cue;.chd;.iso"),
        C(23, "saturn", "Sega", "Saturn", ".cue;.chd;.iso"),
        C(24, "dreamcast", "Sega", "Dreamcast", ".gdi;.cdi;.chd"),
        C(25, "arcade", "Arcade", "Arcade / MAME", ".zip;.7z;.chd"),
        C(26, "neogeo", "SNK", "Neo Geo", ".zip;.7z"),
    ];

    public static readonly StreamingProfile[] StreamingProfiles =
    [
        new()
        {
            Id = 1, Name = DefaultStreamingProfileName, Width = 1920, Height = 1080, Fps = 60,
            BitrateKbps = 30_000, MinBitrateKbps = 10_000, MaxBitrateKbps = 50_000,
            CodecPreference = CodecPreference.Hevc, FallbackCodec = CodecPreference.H264,
            Encoder = "amdvce", AudioChannels = 2, IsDefault = true,
        },
    ];

    private static GameConsole C(int id, string key, string manufacturer, string name, string ext) =>
        new() { Id = id, Key = key, Manufacturer = manufacturer, Name = name, DefaultExtensions = ext };
}
