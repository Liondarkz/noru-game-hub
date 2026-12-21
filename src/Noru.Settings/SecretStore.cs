using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Database;

namespace Noru.Settings;

/// <summary>Secrets protected by DPAPI. Values are never logged; only key names are (ADR-006).</summary>
public sealed class SecretStore(
    IDbContextFactory<NoruDbContext> factory,
    ISecretProtector protector,
    IClock clock,
    ILogger<SecretStore> logger) : ISecretStore
{
    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await db.Secrets.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        if (entry is null) return null;
        try
        {
            return protector.Unprotect(entry.ProtectedValue);
        }
        catch (CryptographicException)
        {
            // Typical after restoring a backup on another machine/user: DPAPI data is not portable.
            logger.LogWarning("Secret {SecretName} cannot be decrypted for this user/machine and must be re-entered", key);
            return null;
        }
    }

    public async Task SetAsync(string key, string value, CancellationToken ct = default)
    {
        var protectedValue = protector.Protect(value);
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await db.Secrets.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (entry is null)
        {
            db.Secrets.Add(new SecretEntry { Key = key, ProtectedValue = protectedValue, UpdatedAt = clock.UtcNow });
        }
        else
        {
            entry.ProtectedValue = protectedValue;
            entry.UpdatedAt = clock.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Secret {SecretName} stored", key);
    }

    public async Task<bool> RemoveAsync(string key, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var removed = await db.Secrets.Where(s => s.Key == key).ExecuteDeleteAsync(ct);
        return removed > 0;
    }

    public async Task<bool> HasAsync(string key, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Secrets.AnyAsync(s => s.Key == key, ct);
    }
}
