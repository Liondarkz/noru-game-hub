using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Database;
using Noru.Metadata.Sources;

namespace Noru.Metadata.Engine;

public enum DownloadState { Queued, Running, Waiting, Done, Failed, Cancelled }

/// <summary>Snapshot of one queue entry, for the Downloads page.</summary>
public sealed record DownloadItem(long Id, Guid GameId, string Title, DownloadState State, string? Message, DateTimeOffset UpdatedAt);

/// <summary>
/// Background queue for metadata/art fetches: one game at a time (public endpoints are rate-limited),
/// waits and retries on HTTP 429, never blocks the UI. Entries are kept in memory for the session.
/// </summary>
public sealed class DownloadManager : IAsyncDisposable
{
    private const int MaxRateLimitRetries = 3;
    private readonly Channel<(long Id, RefreshOptions Options)> _channel = Channel.CreateUnbounded<(long, RefreshOptions)>();
    private readonly Dictionary<long, DownloadItem> _items = [];
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly MetadataService _service;
    private readonly IDbContextFactory<NoruDbContext> _factory;
    private readonly ILogger<DownloadManager> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Task _worker;
    private long _nextId;

    public DownloadManager(MetadataService service, IDbContextFactory<NoruDbContext> factory, ILogger<DownloadManager> logger,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _service = service;
        _factory = factory;
        _logger = logger;
        _delay = delay ?? Task.Delay;
        _worker = Task.Run(WorkAsync);
    }

    /// <summary>Raised (on a background thread) whenever an entry changes.</summary>
    public event EventHandler<DownloadItem>? ItemChanged;

    public IReadOnlyList<DownloadItem> Snapshot()
    {
        lock (_lock) return _items.Values.OrderByDescending(i => i.Id).ToList();
    }

    public bool IsBusy
    {
        get { lock (_lock) return _items.Values.Any(i => i.State is DownloadState.Queued or DownloadState.Running or DownloadState.Waiting); }
    }

    /// <summary>Queues a game unless it is already pending. Returns false when it was already queued.</summary>
    public bool Enqueue(Guid gameId, string title, RefreshOptions? options = null)
    {
        DownloadItem item;
        lock (_lock)
        {
            if (_items.Values.Any(i => i.GameId == gameId && i.State is DownloadState.Queued or DownloadState.Running or DownloadState.Waiting)) return false;
            item = new DownloadItem(++_nextId, gameId, title, DownloadState.Queued, null, DateTimeOffset.UtcNow);
            _items[item.Id] = item;
        }
        ItemChanged?.Invoke(this, item);
        _channel.Writer.TryWrite((item.Id, options ?? new RefreshOptions()));
        return true;
    }

    /// <summary>Queues every visible game that never had metadata fetched.</summary>
    public async Task<int> EnqueueMissingAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var pending = await db.Games.AsNoTracking()
            .Where(g => g.MetadataFetchedAt == null && !g.IsHidden && !g.NeedsConfirmation)
            .OrderBy(g => g.SortTitle).Select(g => new { g.Id, g.Title }).ToListAsync(ct);
        return pending.Count(g => Enqueue(g.Id, g.Title));
    }

    /// <summary>Completes when nothing is queued or running (used by tests and shutdown).</summary>
    public async Task WhenIdleAsync(TimeSpan timeout)
    {
        var end = DateTimeOffset.UtcNow + timeout;
        while (IsBusy && DateTimeOffset.UtcNow < end) await Task.Delay(50);
    }

    private void Update(long id, DownloadState state, string? message)
    {
        DownloadItem item;
        lock (_lock)
        {
            item = _items[id] with { State = state, Message = message, UpdatedAt = DateTimeOffset.UtcNow };
            _items[id] = item;
        }
        ItemChanged?.Invoke(this, item);
    }

    private async Task WorkAsync()
    {
        var ct = _stop.Token;
        try
        {
            await foreach (var (id, options) in _channel.Reader.ReadAllAsync(ct))
            {
                DownloadItem item;
                lock (_lock) item = _items[id];
                await ProcessAsync(item, options, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task ProcessAsync(DownloadItem item, RefreshOptions options, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            Update(item.Id, DownloadState.Running, "Buscando arte e informações…");
            try
            {
                var result = await _service.RefreshAsync(item.GameId, options, ct);
                Update(item.Id, result.Success ? DownloadState.Done : DownloadState.Failed, result.Status);
                return;
            }
            catch (RateLimitedException ex) when (attempt < MaxRateLimitRetries)
            {
                _logger.LogInformation("Rate limited while fetching {GameId}; waiting {Seconds}s", item.GameId, ex.RetryAfter.TotalSeconds);
                Update(item.Id, DownloadState.Waiting, ex.Message);
                await _delay(ex.RetryAfter, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Update(item.Id, DownloadState.Cancelled, "Cancelado.");
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Metadata fetch failed for {GameId}", item.GameId);
                Update(item.Id, DownloadState.Failed, ex is RateLimitedException ? "Limite de requisições persistente; tente mais tarde." : "Falhou: " + ex.Message);
                return;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        await _stop.CancelAsync();
        try { await _worker; } catch (OperationCanceledException) { }
        _stop.Dispose();
    }
}
