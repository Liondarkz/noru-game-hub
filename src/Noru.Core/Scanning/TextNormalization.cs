using System.Globalization;
using System.Text;

namespace Noru.Core.Scanning;

public static class TitleNormalizer
{
    /// <summary>"ELDEN RING™: Edição Deluxe" → "elden ring edicao deluxe". Used for duplicate detection and matching.</summary>
    public static string Normalize(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var decomposed = title.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = true;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                lastWasSpace = false;
            }
            else if (!lastWasSpace && c is not ('™' or '®' or '©' or '\''))
            {
                sb.Append(' ');
                lastWasSpace = true;
            }
        }
        return sb.ToString().Trim();
    }

    /// <summary>Sort key: normalized title without a leading article.</summary>
    public static string SortKey(string? title)
    {
        var n = Normalize(title);
        foreach (var article in new[] { "the ", "a ", "o " })
        {
            if (n.StartsWith(article, StringComparison.Ordinal) && n.Length > article.Length) return n[article.Length..];
        }
        return n;
    }
}

public static class PathNormalizer
{
    /// <summary>Full path, backslashes, no trailing separator, upper-invariant for comparison (Windows paths are case-insensitive).</summary>
    public static string? Key(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var full = Path.GetFullPath(path.Trim().Trim('"').Replace('/', '\\'));
            return full.TrimEnd('\\').ToUpperInvariant();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static string? Clean(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"').Replace('/', '\\')).TrimEnd('\\');
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool IsSameOrInside(string? candidate, string? root)
    {
        var c = Key(candidate);
        var r = Key(root);
        if (c is null || r is null) return false;
        return c == r || c.StartsWith(r + "\\", StringComparison.Ordinal);
    }
}
