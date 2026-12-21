using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Scanning;
using Noru.Database;

namespace Noru.Launcher.Sessions;

/// <summary>User-defined arguments / working directory / elevation for executable-based installations.</summary>
public sealed class LaunchOptionsService(IDbContextFactory<NoruDbContext> factory, IClock clock, ILogger<LaunchOptionsService> logger)
{
    public async Task<string?> UpdateAsync(Guid installationId, string? arguments, string? workingDirectory, bool runAsAdmin, CancellationToken ct = default)
    {
        var dir = PathNormalizer.Clean(workingDirectory);
        if (dir is not null && !Directory.Exists(dir)) return "A pasta de trabalho não existe.";
        if (arguments is { Length: > 2000 }) return "Argumentos longos demais.";

        await using var db = await factory.CreateDbContextAsync(ct);
        var inst = await db.GameInstallations.FirstOrDefaultAsync(i => i.Id == installationId, ct);
        if (inst is null) return "Instalação não encontrada.";
        if (inst.LaunchUri is not null && inst.ExecutablePath is null)
            return "Este jogo é iniciado pelo launcher da loja; as opções ficam no próprio launcher.";
        inst.Arguments = string.IsNullOrWhiteSpace(arguments) ? null : arguments.Trim();
        inst.WorkingDirectory = dir ?? (inst.ExecutablePath is { } exe ? Path.GetDirectoryName(exe) : inst.WorkingDirectory);
        inst.RunAsAdmin = runAsAdmin;
        inst.UserEdited = true; // scans keep the user's choices
        inst.LastSeenAt = inst.LastSeenAt == default ? clock.UtcNow : inst.LastSeenAt;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Launch options updated for installation {InstallationId} (admin: {Admin})", installationId, runAsAdmin);
        return null;
    }
}
