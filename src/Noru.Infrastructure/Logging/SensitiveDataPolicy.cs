using Serilog.Core;
using Serilog.Events;

namespace Noru.Infrastructure.Logging;

/// <summary>Masks log properties whose names suggest secrets (keys, tokens, passwords). Spec §14.</summary>
public sealed class SensitiveDataEnricher : ILogEventEnricher
{
    public const string Mask = "***";
    private static readonly string[] SensitiveFragments =
        ["password", "passwd", "secret", "token", "apikey", "api_key", "authorization", "credential", "pin"];

    public static bool IsSensitiveName(string name)
    {
        var lower = name.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        return SensitiveFragments.Any(f => lower.Contains(f, StringComparison.Ordinal))
               || lower.EndsWith("key", StringComparison.Ordinal);
    }

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        foreach (var name in logEvent.Properties.Keys.ToList())
        {
            if (IsSensitiveName(name))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue(Mask)));
            }
        }
    }
}
