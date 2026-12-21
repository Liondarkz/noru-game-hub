using System.Text.RegularExpressions;

namespace Noru.Emulators.Roms;

public sealed record RomCandidate(string Path, long Size, string Title);

/// <summary>
/// Lists game files in the folders the user configured. Read-only: never opens files for writing, never extracts,
/// never follows anything outside the given folders. Multi-file sets (.cue/.bin, .m3u) become one entry.
/// </summary>
public static partial class RomScanner
{
    public const int MaxDepth = 6;

    public static IReadOnlyList<RomCandidate> Scan(IEnumerable<string> folders, IEnumerable<string> extensions, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(folders);
        var exts = new HashSet<string>(extensions.Select(NormalizeExt).Where(e => e.Length > 1), StringComparer.OrdinalIgnoreCase);
        if (exts.Count == 0) return [];
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = MaxDepth, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System | FileAttributes.Hidden | FileAttributes.ReparsePoint,
        };

        var files = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders.Where(Directory.Exists))
        {
            foreach (var path in Directory.EnumerateFiles(folder, "*", options))
            {
                ct.ThrowIfCancellationRequested();
                var ext = Path.GetExtension(path);
                if (exts.Contains(ext) || ext.Equals(".cue", StringComparison.OrdinalIgnoreCase) || ext.Equals(".m3u", StringComparison.OrdinalIgnoreCase))
                    files.TryAdd(Path.GetFullPath(path), new FileInfo(path));
            }
        }

        // Files that belong to a playlist (.m3u) or a cue sheet are launched through it.
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files.Values.Where(f => IsExt(f, ".m3u") || IsExt(f, ".cue")))
        {
            foreach (var referenced in ReadReferences(f)) covered.Add(referenced);
        }

        var result = new List<RomCandidate>();
        foreach (var f in files.Values.OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase))
        {
            if (covered.Contains(f.FullName)) continue;
            var ext = f.Extension;
            // .cue/.m3u only count when the console accepts them (or the files they point to).
            if ((IsExt(f, ".cue") || IsExt(f, ".m3u")) && !exts.Contains(ext) && !ReadReferences(f).Any(r => exts.Contains(Path.GetExtension(r)))) continue;
            if (IsExt(f, ".cue") && !exts.Contains(".cue") && !exts.Contains(".bin")) continue;
            result.Add(new RomCandidate(f.FullName, f.Length, TitleFor(f.FullName)));
        }
        return result;
    }

    /// <summary>Title from a file name: "Super Metroid (Japan, USA) (En,Ja) [!].sfc" → "Super Metroid". Disc numbers are kept.</summary>
    public static string TitleFor(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        // Extracted Wii U games: ...\Game Name\code\something.rpx → "Game Name".
        if (Path.GetExtension(path).Equals(".rpx", StringComparison.OrdinalIgnoreCase))
        {
            var dir = Path.GetDirectoryName(path);
            if (dir is not null && Path.GetFileName(dir).Equals("code", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(dir) is { } gameDir)
                return CleanTitle(Path.GetFileName(gameDir));
        }
        return CleanTitle(Path.GetFileNameWithoutExtension(path));
    }

    public static string CleanTitle(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var s = raw.Replace('_', ' ');
        s = BracketRegex().Replace(s, " ");
        s = ParenRegex().Replace(s, m => DiscRegex().IsMatch(m.Value) ? m.Value : " ");
        s = SpacesRegex().Replace(s, " ").Trim(' ', '-', '.');
        return s.Length == 0 ? raw.Trim() : s;
    }

    private static List<string> ReadReferences(FileInfo sheet)
    {
        string[] lines;
        try
        {
            if (sheet.Length > 256 * 1024) return [];
            lines = File.ReadAllLines(sheet.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
        var dir = sheet.DirectoryName!;
        var refs = new List<string>();
        foreach (var line in lines)
        {
            var t = line.Trim();
            string? name = null;
            if (IsExt(sheet, ".cue"))
            {
                var m = CueFileRegex().Match(t);
                if (m.Success) name = m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : m.Groups[2].Value;
            }
            else if (t.Length > 0 && !t.StartsWith('#'))
            {
                name = t;
            }
            if (name is null || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
            try
            {
                var full = Path.GetFullPath(Path.Combine(dir, name));
                refs.Add(full);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // ignore malformed entries
            }
        }
        return refs;
    }

    private static bool IsExt(FileInfo f, string ext) => f.Extension.Equals(ext, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeExt(string e)
    {
        var t = e.Trim();
        return t.StartsWith('.') ? t : "." + t;
    }

    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex BracketRegex();

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex ParenRegex();

    [GeneratedRegex(@"^\((Disc|Disco|CD|Disk)\s*\d+[^)]*\)$", RegexOptions.IgnoreCase)]
    private static partial Regex DiscRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex SpacesRegex();

    [GeneratedRegex("^FILE\\s+(?:\"([^\"]+)\"|(\\S+))", RegexOptions.IgnoreCase)]
    private static partial Regex CueFileRegex();
}
