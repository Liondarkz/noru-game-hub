using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Noru.Streaming.Sunshine;

public sealed record SunshineCredentials(string UserName, string Password);

public sealed record SunshineApp(int Index, string Name, string? Cmd, IReadOnlyList<string> Detached, string? ImagePath);

/// <summary>An app NORU creates in Sunshine: a detached command (NORU starts the game and returns at once).</summary>
public sealed record SunshineAppSpec(string Name, IReadOnlyList<string> Detached, string? ImagePath, string? WorkingDirectory);

public sealed record PairedClient(string Name, string? Uuid);

public sealed record PendingPairing(string Id, string Name, string? Address);

public enum SunshineApiError { NotRunning, Unauthorized, NotConfigured, CertificateChanged, Rejected, Protocol }

public sealed class SunshineApiException : Exception
{
    public SunshineApiException() : this(SunshineApiError.Protocol, "Erro do Sunshine.") { }
    public SunshineApiException(string message) : this(SunshineApiError.Protocol, message) { }
    public SunshineApiException(string message, Exception inner) : base(message, inner) { Error = SunshineApiError.Protocol; }
    public SunshineApiException(SunshineApiError error, string message, Exception? inner = null) : base(message, inner) { Error = error; }
    public SunshineApiError Error { get; }
}

/// <summary>
/// Sunshine's self-signed certificate is accepted only for the local machine and pinned on first use
/// (the thumbprint is kept in NORU's settings; a different certificate afterwards is refused).
/// </summary>
public sealed class CertificatePin(string? expectedThumbprint)
{
    public string? Expected { get; } = expectedThumbprint;
    public string? Observed { get; private set; }
    public bool Mismatch { get; private set; }

    public bool Validate(Uri? requestUri, X509Certificate? certificate)
    {
        if (requestUri is null || certificate is null || !IsLocal(requestUri)) return false;
        using var cert = new X509Certificate2(certificate);
        Observed = cert.Thumbprint;
        if (Expected is null) return true;
        Mismatch = !string.Equals(Expected, Observed, StringComparison.OrdinalIgnoreCase);
        return !Mismatch;
    }

    public static bool IsLocal(Uri uri) => uri.IsLoopback;
}

public interface ISunshineConnectionFactory
{
    HttpClient Create(CertificatePin pin);
}

public sealed class SunshineConnectionFactory : ISunshineConnectionFactory
{
    public HttpClient Create(CertificatePin pin)
    {
        ArgumentNullException.ThrowIfNull(pin);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            SslOptions = new SslClientAuthenticationOptions(),
        };
        Uri? target = null;
        handler.SslOptions.RemoteCertificateValidationCallback = (_, cert, _, _) => pin.Validate(target, cert);
        return new HttpClient(new TargetTracker(handler, u => target = u), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(60) };
    }

    /// <summary>Remembers the request URI so the certificate callback can check that the host is local.</summary>
    private sealed class TargetTracker(HttpMessageHandler inner, Action<Uri?> track) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            track(request.RequestUri);
            return base.SendAsync(request, cancellationToken);
        }
    }
}

/// <summary>Client of Sunshine's local Web UI API (https://localhost:47990/api/...), HTTP Basic auth.</summary>
public sealed class SunshineApiClient(HttpClient http, Uri baseUri, SunshineCredentials credentials, CertificatePin pin)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public CertificatePin Pin => pin;

    public async Task<IReadOnlyList<SunshineApp>> GetAppsAsync(CancellationToken ct)
    {
        var root = await SendAsync(HttpMethod.Get, "api/apps", null, ct);
        var apps = root?["apps"] as JsonArray ?? [];
        var result = new List<SunshineApp>();
        for (var i = 0; i < apps.Count; i++)
        {
            if (apps[i] is not JsonObject a) continue;
            var detached = (a["detached"] as JsonArray)?.Select(d => d?.GetValue<string>() ?? string.Empty).Where(d => d.Length > 0).ToList() ?? [];
            result.Add(new SunshineApp(i, Str(a, "name") ?? string.Empty, Str(a, "cmd"), detached, Str(a, "image-path")));
        }
        return result;
    }

    /// <summary>Creates (index -1) or replaces (index of the app) an app.</summary>
    public async Task SaveAppAsync(SunshineAppSpec spec, int index, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var body = new JsonObject
        {
            ["name"] = spec.Name,
            ["output"] = string.Empty,
            ["cmd"] = string.Empty,
            ["index"] = index,
            ["exclude-global-prep-cmd"] = false,
            ["elevated"] = false,
            ["auto-detach"] = true,
            ["wait-all"] = true,
            ["exit-timeout"] = 5,
            ["prep-cmd"] = new JsonArray(),
            ["detached"] = new JsonArray(spec.Detached.Select(d => (JsonNode?)JsonValue.Create(d)).ToArray()),
            ["image-path"] = spec.ImagePath ?? string.Empty,
            ["working-dir"] = spec.WorkingDirectory ?? string.Empty,
        };
        EnsureStatus(await SendAsync(HttpMethod.Post, "api/apps", body, ct), "salvar o app");
    }

    public async Task DeleteAppAsync(int index, CancellationToken ct) =>
        EnsureStatus(await SendAsync(HttpMethod.Delete, $"api/apps/{index}", null, ct), "remover o app");

    public async Task<IReadOnlyList<PairedClient>> GetClientsAsync(CancellationToken ct)
    {
        var root = await SendAsync(HttpMethod.Get, "api/clients/list", null, ct);
        return (root?["named_certs"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(c => new PairedClient(Str(c, "name") ?? "(sem nome)", Str(c, "uuid"))).ToList();
    }

    /// <summary>Pairing requests waiting for a PIN (newer Sunshine). Null when this Sunshine has no such list.</summary>
    public async Task<IReadOnlyList<PendingPairing>?> GetPendingPairingsAsync(CancellationToken ct)
    {
        try
        {
            var root = await SendAsync(HttpMethod.Get, "api/pin", null, ct);
            return (root?["pairings"] as JsonArray ?? []).OfType<JsonObject>()
                .Select(p => new PendingPairing(Str(p, "id") ?? string.Empty, Str(p, "name") ?? "(sem nome)", Str(p, "address")))
                .Where(p => p.Id.Length > 0).ToList();
        }
        catch (SunshineApiException ex) when (ex.Error == SunshineApiError.Rejected)
        {
            return null;
        }
    }

    /// <summary>Sends the PIN the Moonlight client shows. True when Sunshine reports the pairing as completed.</summary>
    public async Task<bool> SendPinAsync(string pin, string deviceName, string? pairingId, CancellationToken ct)
    {
        var body = new JsonObject { ["pin"] = pin, ["name"] = deviceName };
        if (!string.IsNullOrEmpty(pairingId)) body["pairing_id"] = NormalizePairingId(pairingId);
        var root = await SendAsync(HttpMethod.Post, "api/pin", body, ct);
        return IsTrue(root?["status"]);
    }

    public async Task<JsonObject> GetConfigAsync(CancellationToken ct) =>
        await SendAsync(HttpMethod.Get, "api/config", null, ct) as JsonObject ?? [];

    /// <summary>Sunshine rewrites sunshine.conf with exactly these keys: always send the full set of explicit settings.</summary>
    public async Task SaveConfigAsync(IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(values);
        var body = new JsonObject();
        foreach (var (k, v) in values) body[k] = v;
        EnsureStatus(await SendAsync(HttpMethod.Post, "api/config", body, ct), "salvar a configuração");
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(baseUri, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.UserName}:{credentials.Password}")));
        if (body is not null) request.Content = new StringContent(body.ToJsonString(Json), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex) when (pin.Mismatch || ex.InnerException is AuthenticationException)
        {
            throw new SunshineApiException(SunshineApiError.CertificateChanged,
                "O certificado do Sunshine mudou desde a última conexão. Se você reinstalou o Sunshine, use \"Esquecer conexão\" e conecte de novo.", ex);
        }
        catch (HttpRequestException ex) when (ex.InnerException is SocketException || ex.HttpRequestError == HttpRequestError.ConnectionError)
        {
            throw new SunshineApiException(SunshineApiError.NotRunning, "O Sunshine não está respondendo em " + baseUri.Authority + ". Ele está aberto?", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new SunshineApiException(SunshineApiError.NotRunning, "O Sunshine demorou demais para responder.", ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new SunshineApiException(SunshineApiError.Unauthorized, "Usuário ou senha do Sunshine incorretos.");
            if ((int)response.StatusCode is >= 300 and < 400)
                throw new SunshineApiException(SunshineApiError.NotConfigured, "O Sunshine ainda não tem usuário e senha. Abra o painel do Sunshine e crie-os primeiro.");
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.BadRequest)
            {
                var reason = ErrorText(await response.Content.ReadAsStringAsync(ct));
                throw new SunshineApiException(SunshineApiError.Rejected, $"O Sunshine recusou o pedido ({(int)response.StatusCode})" + (reason is null ? "." : $": {reason}"));
            }
            if (!response.IsSuccessStatusCode)
                throw new SunshineApiException(SunshineApiError.Protocol, $"O Sunshine respondeu com erro {(int)response.StatusCode}.");
            var text = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(text)) return null;
            try { return JsonNode.Parse(text); }
            catch (JsonException ex) { throw new SunshineApiException("Resposta inesperada do Sunshine.", ex); }
        }
    }

    internal static string NormalizePairingId(string id)
    {
        var hex = new string(id.Where(Uri.IsHexDigit).ToArray());
        return hex.Length == 32 ? hex : id;
    }

    /// <summary>Sunshine's explanation in an error response ({"error": "..."} or plain text), shortened.</summary>
    internal static string? ErrorText(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        string? text = null;
        try
        {
            var node = JsonNode.Parse(body) as JsonObject;
            text = Str(node, "error") ?? Str(node, "message") ?? Str(node, "status_message");
        }
        catch (JsonException) { text = body; }
        text = text?.Trim();
        return string.IsNullOrEmpty(text) ? null : text.Length > 200 ? text[..200] : text;
    }

    private static void EnsureStatus(JsonNode? root, string action)
    {
        if (root?["status"] is { } status && !IsTrue(status))
            throw new SunshineApiException(SunshineApiError.Rejected, $"O Sunshine não conseguiu {action}" + (Str(root as JsonObject, "error") is { } e ? $": {e}" : "."));
    }

    private static bool IsTrue(JsonNode? node) => node switch
    {
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        JsonValue v when v.TryGetValue<string>(out var s) => string.Equals(s, "true", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    private static string? Str(JsonObject? o, string key) => o?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
