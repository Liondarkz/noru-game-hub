using System.Net;
using System.Net.Http.Headers;

namespace Noru.Metadata.Sources;

/// <summary>A remote source asked us to slow down (HTTP 429). The queue waits and retries.</summary>
public sealed class RateLimitedException(TimeSpan retryAfter, string host)
    : Exception($"Limite de requisições atingido em {host}; nova tentativa em {retryAfter.TotalSeconds:N0} s.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>Invalid or missing API key (HTTP 401/403).</summary>
public sealed class UnauthorizedSourceException(string source) : Exception($"{source}: chave de API inválida ou ausente.");

public static class NoruHttp
{
    /// <summary>Generic client identification (no user data).</summary>
    public const string UserAgent = "NORU-GAME-HUB/0.3 (Windows desktop game launcher)";

    public static HttpClient CreateClient(HttpMessageHandler? handler = null)
    {
        var client = handler is null
            ? new HttpClient(new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
            })
            : new HttpClient(handler);
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        return client;
    }

    internal static void ThrowIfRateLimited(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.TooManyRequests) return;
        var retry = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60);
        throw new RateLimitedException(retry, response.RequestMessage?.RequestUri?.Host ?? "?");
    }
}

/// <summary>Enforces a minimum interval between requests to one host (polite use of public endpoints).</summary>
public sealed class RequestGate(TimeSpan minInterval, TimeProvider? time = null) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    public async Task WaitAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var wait = _next - _time.GetUtcNow();
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _next = _time.GetUtcNow() + minInterval;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();
}
