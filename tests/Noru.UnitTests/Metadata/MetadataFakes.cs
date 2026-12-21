using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace Noru.UnitTests.Metadata;

/// <summary>HTTP handler that answers from a routing function and records every request (no network).</summary>
public sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> route) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Requests) Requests.Add(request);
        var response = route(request);
        response.RequestMessage = request;
        return Task.FromResult(response);
    }

    public static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Bytes(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    public static HttpResponseMessage Status(HttpStatusCode code) => new(code) { Content = new StringContent(string.Empty) };
}

public static class TestImages
{
    /// <summary>Minimal PNG header with the given size (enough for signature + IHDR parsing).</summary>
    public static byte[] Png(int width, int height, byte salt = 0)
    {
        var b = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(8), 13);
        "IHDR"u8.CopyTo(b.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), height);
        b[32] = salt;
        return b;
    }

    /// <summary>Minimal JPEG: SOI + SOF0 with the given size.</summary>
    public static byte[] Jpeg(int width, int height, byte salt = 0)
    {
        var b = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, salt, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08 };
        b.AddRange([(byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width]);
        b.AddRange(new byte[12]);
        b.AddRange([0xFF, 0xD9]);
        return [.. b];
    }
}
