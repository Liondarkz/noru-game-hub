using System.Text;

namespace Noru.GameScanner.Common;

/// <summary>Node of Valve's text KeyValues format (libraryfolders.vdf, appmanifest_*.acf).</summary>
public sealed class VdfNode
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Get(string key) => Values.TryGetValue(key, out var v) ? v : null;
    public VdfNode? Child(string key) => Children.TryGetValue(key, out var c) ? c : null;
}

/// <summary>Minimal, tolerant parser for Valve text KeyValues. Supports quoted/unquoted tokens, escapes and // comments.</summary>
public static class VdfParser
{
    public static VdfNode Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var pos = 0;
        var root = new VdfNode();
        ParseBody(text, ref pos, root, topLevel: true);
        return root;
    }

    private static void ParseBody(string text, ref int pos, VdfNode node, bool topLevel)
    {
        while (true)
        {
            var key = NextToken(text, ref pos, out var kind);
            if (kind == TokenKind.End)
            {
                if (!topLevel) throw new FormatException("Unexpected end of VDF (missing '}').");
                return;
            }
            if (kind == TokenKind.Close)
            {
                if (topLevel) throw new FormatException("Unexpected '}' in VDF.");
                return;
            }
            if (kind != TokenKind.String) throw new FormatException($"Unexpected token at {pos}.");

            var value = NextToken(text, ref pos, out var valueKind);
            switch (valueKind)
            {
                case TokenKind.String:
                    node.Values[key!] = value!;
                    break;
                case TokenKind.Open:
                    var child = new VdfNode();
                    ParseBody(text, ref pos, child, topLevel: false);
                    node.Children[key!] = child;
                    break;
                default:
                    throw new FormatException($"Key '{key}' has no value.");
            }
        }
    }

    private enum TokenKind { String, Open, Close, End }

    private static string? NextToken(string text, ref int pos, out TokenKind kind)
    {
        while (pos < text.Length)
        {
            var c = text[pos];
            if (char.IsWhiteSpace(c)) { pos++; continue; }
            if (c == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
            {
                while (pos < text.Length && text[pos] != '\n') pos++;
                continue;
            }
            break;
        }
        if (pos >= text.Length) { kind = TokenKind.End; return null; }

        var ch = text[pos];
        if (ch == '{') { pos++; kind = TokenKind.Open; return null; }
        if (ch == '}') { pos++; kind = TokenKind.Close; return null; }

        var sb = new StringBuilder();
        kind = TokenKind.String;
        if (ch == '"')
        {
            pos++;
            while (pos < text.Length && text[pos] != '"')
            {
                if (text[pos] == '\\' && pos + 1 < text.Length)
                {
                    var next = text[pos + 1];
                    sb.Append(next switch { 'n' => '\n', 't' => '\t', _ => next });
                    pos += 2;
                    continue;
                }
                sb.Append(text[pos++]);
            }
            if (pos >= text.Length) throw new FormatException("Unterminated string in VDF.");
            pos++; // closing quote
            return sb.ToString();
        }

        while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && text[pos] is not ('{' or '}' or '"')) sb.Append(text[pos++]);
        return sb.ToString();
    }
}
