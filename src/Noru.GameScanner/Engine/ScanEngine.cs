using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Core.Scanning;
using Noru.Database;

namespace Noru.GameScanner.Engine;

public sealed record ScanProgress(string Message, int CompletedProviders, int TotalProviders);

public sealed record ScanSummary(long ScanRunId, ScanStatus Status, int Found, int Added, int Updated, int Moved, int Missing, int NeedsConfirmation, int Errors, TimeSpan Duration);

/// <summary>
/// Runs every provider, then reconciles the results with the database incrementally:
/// new → Added (or NeedsConfirmation), changed path → Moved, not found → Missing (never deleted),
/// found again → Reinstalled. Nothing on disk or in other launchers is ever modified.
/// </summary>
public sealed class ScanEngine(
    IEnumerable<IGameLibraryProvider> providers,
    IDbContextFactory<NoruDbContext> factory,
    IClock clock,
    ILogger<ScanEngine> logger) : IDisposable
{
    public const string ManualExePrefix = "exe:";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<IGameLibraryProvider> _providers = providers.ToList();

    public bool IsRunning => _gate.CurrentCount == 0;

    public void Dispose() => _gate.Dispose();

    /// <summary>Returns null when a scan is already running (scans never overlap).</summary>
    public async Task<ScanSummary?> RunAsync(ScanTrigger trigger, IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        if (!await _gate.WaitAsync(0, ct)) return null;
        try
        {
            return await RunCoreAsync(trigger, progress, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ScanSummary> RunCoreAsync(ScanTrigger trigger, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var started = clock.UtcNow;
        await using var db = await factory.CreateDbContextAsync(ct);
        var run = new ScanRun { Trigger = trigger, StartedAt = started, Status = ScanStatus.Running };
        db.ScanRuns.Add(run);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Scan {ScanRunId} started ({Trigger})", run.Id, trigger);

        try
        {
            var folders = await db.LibraryFolders.AsNoTracking()
                .Where(f => f.Enabled && f.Kind == LibraryFolderKind.PcGames)
                .Select(f => new ScanFolder(f.Path, f.Recursive)).ToListAsync(ct);
            var request = new ScanRequest(folders);

            var done = 0;
            progress?.Report(new ScanProgress("Procurando jogos…", 0, _providers.Count));
            var results = await Task.WhenAll(_providers.Select(async p =>
            {
                var result = await SafeScanAsync(p, request, ct);
                var n = Interlocked.Increment(ref done);
                progress?.Report(new ScanProgress($"{p.PlatformKey}: {result.Games.Count} encontrado(s)", n, _providers.Count));
                return result;
            }));

            progress?.Report(new ScanProgress("Atualizando a biblioteca…", _providers.Count, _providers.Count));
            var reconciler = new Reconciler(db, run, clock.UtcNow);
            await reconciler.ApplyAsync(results, folders, ct);

            run.FinishedAt = clock.UtcNow;
            run.Status = results.Any(r => !r.Complete) || run.Errors > 0 ? ScanStatus.CompletedWithErrors : ScanStatus.Completed;
            run.Notes = string.Join('\n', results.SelectMany(r => r.Notes.Select(n => $"[{r.PlatformKey}] {n}")));
            await db.SaveChangesAsync(ct);

            var summary = new ScanSummary(run.Id, run.Status, run.Found, run.Added, run.Updated, run.Moved, run.Missing,
                reconciler.NeedsConfirmationCount, run.Errors, run.FinishedAt.Value - started);
            logger.LogInformation("Scan {ScanRunId} finished: {@Summary}", run.Id, summary);
            return summary;
        }
        catch (OperationCanceledException)
        {
            await MarkAsync(run.Id, ScanStatus.Cancelled, "Varredura cancelada.");
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Scan {ScanRunId} failed", run.Id);
            await MarkAsync(run.Id, ScanStatus.Failed, ex.Message);
            throw;
        }
    }

    private async Task MarkAsync(long runId, ScanStatus status, string note)
    {
        // Fresh context: the scan context may hold half-applied changes that must not be saved.
        await using var db = await factory.CreateDbContextAsync(CancellationToken.None);
        var run = await db.ScanRuns.FindAsync(runId);
        if (run is null) return;
        run.Status = status;
        run.FinishedAt = clock.UtcNow;
        run.Notes = note;
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<ProviderScanResult> SafeScanAsync(IGameLibraryProvider provider, ScanRequest request, CancellationToken ct)
    {
        try
        {
            return await Task.Run(() => provider.ScanAsync(request, ct), ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // One broken launcher must not break the whole scan, nor mark its games as missing.
            logger.LogError(ex, "Provider {Platform} failed", provider.PlatformKey);
            return ProviderScanResult.Failed(provider.PlatformKey, $"Falha ao ler: {ex.Message}");
        }
    }
}
