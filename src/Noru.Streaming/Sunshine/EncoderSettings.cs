namespace Noru.Streaming.Sunshine;

public sealed record EncoderSetting(string Key, string Label, string Recommended, string? Current);

/// <summary>Sunshine server-side settings recommended for AMD AMF. Applied only after the user confirms.</summary>
public static class EncoderSettings
{
    public const string AmdEncoder = "amdvce";

    public static readonly IReadOnlyList<(string Key, string Label, string Value)> Recommended =
    [
        ("encoder", "Encoder", AmdEncoder),
        ("amd_usage", "Uso do AMF", "ultralowlatency"),
        ("amd_rc", "Controle de taxa", "cbr"),
        ("amd_quality", "Qualidade x velocidade", "speed"),
    ];

    public static IReadOnlyList<EncoderSetting> Compare(IReadOnlyDictionary<string, string> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return Recommended.Select(r => new EncoderSetting(r.Key, r.Label, r.Value, current.TryGetValue(r.Key, out var v) ? v : null)).ToList();
    }

    /// <summary>The user's explicit settings (sunshine.conf) plus the recommended encoder keys. Nothing else changes.</summary>
    public static Dictionary<string, string> Merge(IReadOnlyDictionary<string, string> explicitSettings)
    {
        ArgumentNullException.ThrowIfNull(explicitSettings);
        var merged = new Dictionary<string, string>(explicitSettings, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, _, value) in Recommended) merged[key] = value;
        return merged;
    }
}
