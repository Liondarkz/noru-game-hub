namespace Noru.Emulators.Profiles;

/// <summary>
/// How NORU starts one emulator. Argument syntax comes from each emulator's documented command line and is marked
/// <see cref="Verified"/> only after a real launch with an installed version (see docs/TEST_REPORT.md).
/// </summary>
public sealed record EmulatorProfile(
    string Key,
    string DisplayName,
    IReadOnlyList<string> ExeNames,
    IReadOnlyList<string> Consoles,
    string ArgumentsTemplate,
    string Notes,
    bool Verified = false,
    IReadOnlyDictionary<string, string[]>? Cores = null,
    IReadOnlyDictionary<string, string>? ExtraExtensions = null);

public static class EmulatorProfiles
{
    /// <summary>Profiles shipped with NORU. Tokens: {rom} {romDir} {romName} {romNoExt} {emuDir} {core}.</summary>
    public static IReadOnlyList<EmulatorProfile> All { get; } =
    [
        new("pcsx2", "PCSX2", ["pcsx2-qt.exe", "pcsx2-qtx64.exe", "pcsx2-qtx64-avx2.exe", "pcsx2x64.exe", "pcsx2.exe"], ["ps2"],
            "-batch -fullscreen -- {rom}",
            "A BIOS do PS2 é configurada no próprio PCSX2 e precisa ser extraída do seu console. -batch fecha o PCSX2 junto com o jogo.",
            Verified: true, // 2.9.248.0, God of War, 2026-12-20 (docs/TEST_REPORT.md)
            ExtraExtensions: new Dictionary<string, string> { ["ps2"] = ".zso;.gz;.elf" }),
        new("cemu", "Cemu", ["cemu.exe"], ["wiiu"],
            "-f -g {rom}",
            "Chaves e firmware do Wii U ficam no Cemu (obtidos do seu próprio console). Jogos extraídos: aponte a pasta que contém as pastas code/content/meta.",
            ExtraExtensions: new Dictionary<string, string> { ["wiiu"] = ".elf" }),
        new("snes9x", "Snes9x", ["snes9x-x64.exe", "snes9x.exe"], ["snes"],
            "{rom}",
            "Tela cheia: Alt+Enter dentro do Snes9x (fica salvo na configuração dele)."),
        new("bsnes", "bsnes", ["bsnes.exe"], ["snes"],
            "--fullscreen {rom}",
            "bsnes v115 ou mais novo."),
        new("retroarch", "RetroArch", ["retroarch.exe"], ["snes", "ps2"],
            "-f -L {emuDir}\\cores\\{core}.dll {rom}",
            "Usa o núcleo instalado na pasta cores do RetroArch (instale pelo Online Updater dele). NORU não baixa núcleos.",
            Cores: new Dictionary<string, string[]>
            {
                ["snes"] = ["snes9x_libretro", "bsnes_libretro", "bsnes_hd_beta_libretro", "mesen-s_libretro", "snes9x2010_libretro"],
                ["ps2"] = ["pcsx2_libretro"],
            }),
    ];

    public static EmulatorProfile? Get(string? key) => All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    public static EmulatorProfile? FindByExe(string exePath)
    {
        var name = Path.GetFileName(exePath);
        return All.FirstOrDefault(p => p.ExeNames.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
    }
}
