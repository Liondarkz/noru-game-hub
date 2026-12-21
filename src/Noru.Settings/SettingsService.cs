using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Database;

namespace Noru.Settings;

/// <summary>Typed JSON settings stored in SQLite. Unknown or corrupt values fall back to defaults (and are logged).</summary>
public sealed class SettingsService(
    IDbContextFactory<NoruDbContext> factory,
    IClock clock,
    ILogger<SettingsService> logger) : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<T> GetAsync<T>(string key, CancellationToken ct = default) where T : class, new()
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        if (entry is null) return new T();
        try
        {
            return JsonSerializer.Deserialize<T>(entry.ValueJson, JsonOptions) ?? new T();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Setting {SettingKey} is corrupt; using defaults", key);
            return new T();
        }
    }

    public async Task SetAsync<T>(string key, T value, CancellationToken ct = default) where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        var json = JsonSerializer.Serialize(value, JsonOptions);
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (entry is null)
        {
            db.Settings.Add(new SettingEntry { Key = key, ValueJson = json, UpdatedAt = clock.UtcNow });
        }
        else
        {
            entry.ValueJson = json;
            entry.UpdatedAt = clock.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        logger.LogDebug("Setting {SettingKey} saved", key);
    }
}
