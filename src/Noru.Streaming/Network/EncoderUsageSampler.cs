using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Noru.Streaming.Network;

/// <summary>GPU video-encode engine utilization from Windows' "GPU Engine" performance counters (real value, 0–100%).
/// Null when the counters are unavailable.</summary>
public sealed partial class EncoderUsageSampler : IDisposable
{
    private const string Category = "GPU Engine";
    private readonly Dictionary<string, PerformanceCounter> _counters = new(StringComparer.Ordinal);

    [GeneratedRegex(@"luid_(?<luid>0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)_phys_\d+_eng_(?<eng>\d+)_engtype_VideoEncode", RegexOptions.CultureInvariant)]
    private static partial Regex EncodeInstance();

    public double? Sample()
    {
        try
        {
            if (!PerformanceCounterCategory.Exists(Category)) return null;
            var names = new PerformanceCounterCategory(Category).GetInstanceNames().Where(n => EncodeInstance().IsMatch(n)).ToHashSet(StringComparer.Ordinal);
            foreach (var stale in _counters.Keys.Where(k => !names.Contains(k)).ToList())
            {
                _counters[stale].Dispose();
                _counters.Remove(stale);
            }
            var perEngine = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                if (!_counters.TryGetValue(name, out var counter))
                    _counters[name] = counter = new PerformanceCounter(Category, "Utilization Percentage", name, readOnly: true);
                float value;
                try { value = counter.NextValue(); }
                catch (InvalidOperationException) { continue; } // the process behind the instance just exited
                var m = EncodeInstance().Match(name);
                var engine = m.Groups["luid"].Value + "/" + m.Groups["eng"].Value;
                perEngine[engine] = perEngine.GetValueOrDefault(engine) + value;
            }
            return perEngine.Count == 0 ? 0 : Math.Min(100, perEngine.Values.Max());
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public void Dispose()
    {
        foreach (var c in _counters.Values) c.Dispose();
        _counters.Clear();
    }
}
