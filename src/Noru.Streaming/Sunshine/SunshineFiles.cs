using System.Globalization;
using System.Text.RegularExpressions;

namespace Noru.Streaming.Sunshine;

/// <summary>One encoder Sunshine reported as working in its own log ("Found HEVC encoder: hevc_amf [amdvce]").</summary>
public sealed record DetectedEncoder(string Codec, string Encoder, string Api);

public sealed record EncoderDetection(IReadOnlyList<DetectedEncoder> Encoders, DateTimeOffset? DetectedAt)
{
    /// <summary>Sunshine itself found AMD's encoder working: the only case where the AMF settings make sense.</summary>
    public bool UsesAmd => Encoders.Any(e => e.Api == EncoderSettings.AmdEncoder);
}

/// <summary>Read-only parsers for Sunshine's own files (log, sunshine.conf). Never writes them.</summary>
public static partial class SunshineFiles
{
    [GeneratedRegex(@"^\[(?<ts>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})(?:\.\d+)?\]:\s*\w+:\s*Found (?<codec>H\.264|HEVC|AV1) encoder: (?<enc>\S+) \[(?<api>[^\]]+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex FoundEncoder();

    [GeneratedRegex(@"^\[(?<ts>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})", RegexOptions.CultureInvariant)]
    private static partial Regex Timestamp();

    /// <summary>The encoders of the latest detection run in the log (the last block of "Found ... encoder" lines).</summary>
    public static EncoderDetection ParseEncoders(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var latest = new List<DetectedEncoder>();
        DateTimeOffset? at = null;
        var inBlock = false;
        foreach (var line in lines)
        {
            var m = FoundEncoder().Match(line);
            if (!m.Success) { inBlock = false; continue; }
            if (!inBlock) { latest.Clear(); inBlock = true; }
            latest.Add(new DetectedEncoder(m.Groups["codec"].Value, m.Groups["enc"].Value, m.Groups["api"].Value));
            at = ParseTimestamp(m.Groups["ts"].Value);
        }
        // Several codecs are logged on consecutive lines; keep one per codec (last wins).
        var unique = latest.GroupBy(e => e.Codec).Select(g => g.Last()).ToList();
        return new EncoderDetection(unique, unique.Count == 0 ? null : at);
    }

    /// <summary>Log lines about clients, sessions, pairing and encoders — shown as-is (real events, newest last).</summary>
    public static IReadOnlyList<string> SessionEvents(IEnumerable<string> lines, int max)
    {
        ArgumentNullException.ThrowIfNull(lines);
        string[] keys = ["client", "session", "pair", "encoder", "stream", "launch", "error"];
        return lines.Where(l => Timestamp().IsMatch(l) && keys.Any(k => l.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .TakeLast(max).ToList();
    }

    /// <summary>"key = value" lines of sunshine.conf (comments and blank lines ignored).</summary>
    public static Dictionary<string, string> ParseConf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0) continue;
            result[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return result;
    }

    /// <summary>Reads a file that Sunshine may have open for writing.</summary>
    public static async Task<string?> ReadSharedAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return null;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync(ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static DateTimeOffset? ParseTimestamp(string text) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt)
            ? new DateTimeOffset(dt) : null;
}
