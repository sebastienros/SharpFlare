using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Workers <c>Response</c> and provides fluent builders for text, JSON, HTML, binary,
/// redirect, error, and WebSocket upgrade responses.
/// </summary>
public sealed class CfResponse
{
    private CfHeaders? _headers;

    public JSObject Handle { get; }

    public CfResponse(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public int Status => CfInterop.ResGetStatus(Handle);

    public string StatusText => CfInterop.ResGetStatusText(Handle);

    public bool Ok => CfInterop.ResGetOk(Handle);

    public CfHeaders Headers => _headers ??= new CfHeaders(CfInterop.ResGetHeaders(Handle));

    public Task<string> TextAsync() => CfInterop.ResTextAsync(Handle);

    public Task<byte[]> BytesAsync() => CfInterop.ResBytesAsync(Handle);

    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var text = await TextAsync();
        return JsonSerializer.Deserialize(text, jsonTypeInfo);
    }

    public async Task<JsonDocument> JsonDocumentAsync()
    {
        var text = await TextAsync();
        return JsonDocument.Parse(text);
    }

    public CfResponse Clone() => new(CfInterop.ResClone(Handle));

    /// <summary>
    /// Sets a header on this response and returns the same response for chaining.
    /// </summary>
    public CfResponse WithHeader(string name, string value)
    {
        Headers.Set(name, value);
        return this;
    }

    public static CfResponse OkText(string body) => Text(body, 200);

    public static CfResponse Text(string body, int status = 200, string contentType = "text/plain; charset=utf-8", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type"))
        {
            headers.Set("content-type", contentType);
        }
        return new CfResponse(CfInterop.ResCreateText(body, status, null, headers.Handle));
    }

    public static CfResponse Html(string html, int status = 200, CfHeaders? headers = null)
        => Text(html, status, "text/html; charset=utf-8", headers);

    public static CfResponse Json(string rawJson, int status = 200, CfHeaders? headers = null)
        => Text(rawJson, status, "application/json; charset=utf-8", headers);

    public static CfResponse Json<T>(T value, JsonTypeInfo<T> jsonTypeInfo, int status = 200, CfHeaders? headers = null)
    {
        var rawJson = JsonSerializer.Serialize(value, jsonTypeInfo);
        return Json(rawJson, status, headers);
    }

    public static CfResponse Bytes(byte[] body, int status = 200, string contentType = "application/octet-stream", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type"))
        {
            headers.Set("content-type", contentType);
        }
        return new CfResponse(CfInterop.ResCreateBytes(body, status, null, headers.Handle));
    }

    public static CfResponse Empty(int status = 204, CfHeaders? headers = null)
        => new(CfInterop.ResCreateText(null, status, null, headers?.Handle));

    public static CfResponse Redirect(string url, int status = 302)
        => new(CfInterop.ResCreateRedirect(url, status));

    public static CfResponse Error(string message, int status = 500)
        => Text(message, status);

    public static CfResponse BadRequest(string message = "Bad Request") => Text(message, 400);

    public static CfResponse Unauthorized(string message = "Unauthorized") => Text(message, 401);

    public static CfResponse Forbidden(string message = "Forbidden") => Text(message, 403);

    public static CfResponse NotFound(string message = "Not Found") => Text(message, 404);

    public static CfResponse MethodNotAllowed(string message = "Method Not Allowed") => Text(message, 405);

    /// <summary>
    /// Creates an HTTP 101 Switching Protocols response attaching the client side of a <see cref="CfWebSocketPair"/>.
    /// </summary>
    public static CfResponse WebSocketUpgrade(CfWebSocket clientSocket, CfHeaders? headers = null)
        => new(CfInterop.ResCreateWebSocket(clientSocket.Handle, headers?.Handle));
}
