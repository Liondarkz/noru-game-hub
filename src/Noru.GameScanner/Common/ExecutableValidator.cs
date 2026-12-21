using System.Diagnostics;
using Noru.Core.Scanning;

namespace Noru.GameScanner.Common;

public sealed record ExecutableCandidate(string Path, double Score);

/// <summary>
/// Decides whether an .exe is plausibly a game's main executable. Not every EXE is a game (spec §4):
/// installers, uninstallers, redistributables, crash reporters and helpers are rejected.
/// </summary>
public static class ExecutableValidator
{
    private static readonly string[] ExcludedNameFragments =
    [
        "unins", "uninstall", "setup", "install", "vcredist", "vc_redist", "dxsetup", "dxwebsetup", "directx",
        "dotnet", "ndp4", "oalinst", "physx", "crashreport", "crashhandler", "crashpad", "unitycrashhandler",
        "bugreport", "errorreport", "easyanticheat", "battleye", "beservice", "anticheat", "redist", "prereq",
        "updater", "update", "patcher", "cefprocess", "cefsharp", "webhelper", "helper", "notification",
        "touchup", "cleanup", "vulkan-1", "quicksfv", "eac_launcher", "register", "activation", "dxdiag",
        "ue4prereq", "ueprereq", "overlay", "steamerrorreporter", "gameoverlayui",
    ];

    private static readonly string[] ExcludedDirectoryFragments =
    [
        "_commonredist", "commonredist", "redist", "redistributables", "directx", "vcredist", "dotnetfx",
        "support", "prerequisites", "__installer", "installers", "easyanticheat", "battleye", "crashreport",
        "engine\\binaries\\thirdparty", "engine\\extras",
    ];

    /// <summary>True if the file is a Windows PE image with GUI/console subsystem and is not a DLL.</summary>
    public static bool IsPeExecutable(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var br = new BinaryReader(fs);
            if (fs.Length < 0x40 || br.ReadUInt16() != 0x5A4D) return false; // "MZ"
            fs.Position = 0x3C;
            var peOffset = br.ReadInt32();
            if (peOffset <= 0 || peOffset > fs.Length - 0x60) return false;
            fs.Position = peOffset;
            if (br.ReadUInt32() != 0x00004550) return false; // "PE\0\0"
            fs.Position = peOffset + 4 + 18; // COFF Characteristics
            var characteristics = br.ReadUInt16();
            if ((characteristics & 0x2000) != 0) return false; // IMAGE_FILE_DLL
            fs.Position = peOffset + 24 + 68; // Optional header Subsystem (same offset for PE32/PE32+)
            var subsystem = br.ReadUInt16();
            return subsystem is 2 or 3; // WINDOWS_GUI, WINDOWS_CUI
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            return false;
        }
    }

    public static bool IsExcludedName(string fileName)
    {
        var lower = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
        return ExcludedNameFragments.Any(f => lower.Contains(f, StringComparison.Ordinal));
    }

    private static bool IsExcludedDirectory(string relativeDir)
    {
        var lower = relativeDir.ToLowerInvariant();
        return ExcludedDirectoryFragments.Any(f => lower.Contains(f, StringComparison.Ordinal));
    }

    /// <summary>
    /// Ranks executables under <paramref name="installDir"/> (bounded depth, no blind full-disk search).
    /// Score 0..1: name similarity to the title/folder, shipping-binary patterns, size and depth.
    /// </summary>
    public static IReadOnlyList<ExecutableCandidate> RankExecutables(string installDir, string title, int maxDepth = 3, CancellationToken ct = default)
    {
        if (!Directory.Exists(installDir)) return [];
        var titleNorm = TitleNormalizer.Normalize(title).Replace(" ", string.Empty, StringComparison.Ordinal);
        var folderNorm = TitleNormalizer.Normalize(Path.GetFileName(installDir.TrimEnd('\\', '/'))).Replace(" ", string.Empty, StringComparison.Ordinal);
        var results = new List<ExecutableCandidate>();

        foreach (var file in EnumerateExecutables(installDir, maxDepth, ct))
        {
            var relativeDir = Path.GetRelativePath(installDir, Path.GetDirectoryName(file)!);
            if (IsExcludedName(file) || IsExcludedDirectory(relativeDir) || !IsPeExecutable(file)) continue;

            var name = Path.GetFileNameWithoutExtension(file);
            var nameNorm = TitleNormalizer.Normalize(name).Replace(" ", string.Empty, StringComparison.Ordinal);
            var depth = relativeDir == "." ? 0 : relativeDir.Count(c => c == '\\') + 1;

            double score = 0.25;
            score += Similarity(nameNorm, titleNorm) * 0.35;
            score += Similarity(nameNorm, folderNorm) * 0.15;
            if (name.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase)) score += 0.25;
            if (name.Contains("launcher", StringComparison.OrdinalIgnoreCase)) score -= 0.1;
            score += ProductNameBonus(file, titleNorm);
            try
            {
                var size = new FileInfo(file).Length;
                if (size > 20 * 1024 * 1024) score += 0.1;
                else if (size < 512 * 1024) score -= 0.1;
            }
            catch (IOException) { }
            score -= depth * 0.03;
            results.Add(new ExecutableCandidate(file, Math.Clamp(score, 0, 1)));
        }

        return results.OrderByDescending(r => r.Score).ThenBy(r => r.Path.Length).ToList();
    }

    private static double ProductNameBonus(string file, string titleNorm)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(file);
            var product = TitleNormalizer.Normalize(info.ProductName).Replace(" ", string.Empty, StringComparison.Ordinal);
            return product.Length > 0 && Similarity(product, titleNorm) > 0.7 ? 0.15 : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static IEnumerable<string> EnumerateExecutables(string root, int maxDepth, CancellationToken ct)
    {
        var pending = new Stack<(string Dir, int Depth)>();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (dir, depth) = pending.Pop();
            string[] files;
            string[] dirs;
            try
            {
                files = Directory.GetFiles(dir, "*.exe");
                dirs = depth < maxDepth ? Directory.GetDirectories(dir) : [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (var f in files) yield return f;
            foreach (var d in dirs)
            {
                var attrs = File.GetAttributes(d);
                if ((attrs & FileAttributes.ReparsePoint) != 0) continue; // do not follow junctions
                pending.Push((d, depth + 1));
            }
        }
    }

    /// <summary>Similarity 0..1 based on containment and longest common prefix.</summary>
    public static double Similarity(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0;
        if (a == b) return 1;
        if (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal))
            return (double)Math.Min(a.Length, b.Length) / Math.Max(a.Length, b.Length) * 0.5 + 0.5;
        var prefix = 0;
        while (prefix < a.Length && prefix < b.Length && a[prefix] == b[prefix]) prefix++;
        return (double)prefix / Math.Max(a.Length, b.Length);
    }
}
