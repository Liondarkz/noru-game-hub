using System.Text;
using System.Text.RegularExpressions;

namespace Noru.Emulators.Profiles;

/// <summary>
/// Expands an argument template token by token, so a ROM path with spaces, quotes or parentheses always reaches the
/// emulator as one argument. The result is a Windows command line quoted with the CommandLineToArgvW rules.
/// </summary>
public static partial class ArgumentTemplate
{
    public static readonly string[] KnownTokens = ["rom", "romDir", "romName", "romNoExt", "emuDir", "core"];

    /// <summary>Null when valid; otherwise a message in Portuguese.</summary>
    public static string? Validate(string? template)
    {
        if (string.IsNullOrWhiteSpace(template)) return "Os argumentos não podem ficar vazios.";
        if (!template.Contains("{rom}", StringComparison.Ordinal)) return "Os argumentos precisam conter {rom} (o arquivo do jogo).";
        if (template.Count(c => c == '"') % 2 != 0) return "Há aspas sem fechar nos argumentos.";
        var unknown = TokenRegex().Matches(template).Select(m => m.Groups[1].Value).Where(t => !KnownTokens.Contains(t)).ToList();
        return unknown.Count > 0 ? "Marcador desconhecido: {" + unknown[0] + "}." : null;
    }

    /// <summary>Splits on whitespace; double quotes group text and are removed.</summary>
    public static IReadOnlyList<string> Tokenize(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var list = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        var any = false;
        foreach (var c in template)
        {
            if (c == '"') { inQuotes = !inQuotes; any = true; continue; }
            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (any || sb.Length > 0) list.Add(sb.ToString());
                sb.Clear();
                any = false;
                continue;
            }
            sb.Append(c);
        }
        if (any || sb.Length > 0) list.Add(sb.ToString());
        return list;
    }

    public static IReadOnlyList<string> Expand(string template, string romPath, string emulatorExe, string? core = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rom"] = romPath,
            ["romDir"] = Path.GetDirectoryName(romPath) ?? string.Empty,
            ["romName"] = Path.GetFileName(romPath),
            ["romNoExt"] = Path.GetFileNameWithoutExtension(romPath),
            ["emuDir"] = Path.GetDirectoryName(emulatorExe) ?? string.Empty,
            ["core"] = core ?? string.Empty,
        };
        return Tokenize(template).Select(t => TokenRegex().Replace(t, m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value)).ToList();
    }

    public static string ToCommandLine(IEnumerable<string> args) => string.Join(' ', args.Select(Quote));

    /// <summary>Quotes one argument so CommandLineToArgvW (and the CRT) read it back unchanged.</summary>
    public static string Quote(string arg)
    {
        ArgumentNullException.ThrowIfNull(arg);
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0) return arg;
        var sb = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') { sb.Append('\\', backslashes * 2 + 1).Append('"'); backslashes = 0; continue; }
            sb.Append('\\', backslashes).Append(c);
            backslashes = 0;
        }
        sb.Append('\\', backslashes * 2).Append('"');
        return sb.ToString();
    }

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex TokenRegex();
}
