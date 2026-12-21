using System.IO.Pipes;
using System.Text;

namespace Noru.Infrastructure.Runtime;

/// <summary>
/// Ensures one NORU instance per user. A second launch (e.g. "NoruGameHub.exe --launch {id} --tv" from Sunshine)
/// forwards its arguments to the running instance through a named pipe and exits.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly string _pipeName;
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();

    public SingleInstanceGuard(string appId)
    {
        var user = Environment.UserName;
        _pipeName = $"{appId}-{user}-pipe";
        _mutex = new Mutex(initiallyOwned: true, $@"Local\{appId}-{user}-mutex", out var createdNew);
        IsPrimary = createdNew;
    }

    public bool IsPrimary { get; }

    /// <summary>Raised on a thread-pool thread with the arguments of a secondary launch.</summary>
    public event EventHandler<IReadOnlyList<string>>? ArgumentsReceived;

    public void StartListening()
    {
        if (!IsPrimary) throw new InvalidOperationException("Only the primary instance listens.");
        _ = Task.Run(ListenLoopAsync);
    }

    public async Task<bool> SendToPrimaryAsync(IReadOnlyList<string> args, TimeSpan timeout)
    {
        try
        {
            await using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            await client.ConnectAsync((int)timeout.TotalMilliseconds).ConfigureAwait(false);
            var payload = Encoding.UTF8.GetBytes(string.Join('\n', args));
            await client.WriteAsync(payload).ConfigureAwait(false);
            await client.FlushAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException)
        {
            return false;
        }
    }

    private async Task ListenLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8);
                var text = await reader.ReadToEndAsync(_cts.Token).ConfigureAwait(false);
                var args = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                ArgumentsReceived?.Invoke(this, args);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // Broken client connection: keep listening.
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        if (IsPrimary)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { /* not owned by this thread */ }
        }
        _mutex.Dispose();
    }
}
