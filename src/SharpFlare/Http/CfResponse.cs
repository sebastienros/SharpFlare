using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Workers <c>Response</c> and provides fluent builders for text, JSON, HTML, binary,
/// streaming, Server-Sent Events, redirect, error, and WebSocket upgrade responses.
/// </summary>
public sealed class CfResponse : IDisposable
{
    private CfHeaders? _headers;
    private CfBodyStream? _bodyStream;
    private bool _bodyStreamLoaded;
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfResponse(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfResponse(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfResponse(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public int Status => CfInterop.ResGetStatus(NativeHandle);

    public string StatusText => CfInterop.ResGetStatusText(NativeHandle);

    public bool Ok => CfInterop.ResGetOk(NativeHandle);

    public CfHeaders Headers => _headers ??= new CfHeaders(CfInterop.ResGetHeaders(NativeHandle));

    /// <summary>
    /// Lazy streaming handle to the response body (<c>response.body</c>), or <c>null</c> for bodyless responses.
    /// </summary>
    public CfBodyStream? BodyStream
    {
        get
        {
            if (!_bodyStreamLoaded)
            {
                _bodyStreamLoaded = true;
                var streamHandle = CfInterop.ResGetBody(NativeHandle);
                if (streamHandle is not null)
                {
                    _bodyStream = new CfBodyStream(streamHandle);
                }
            }
            return _bodyStream;
        }
    }

    public Task<string> TextAsync() => CfInterop.ResTextAsync(NativeHandle);

    public Task<byte[]> BytesAsync() => CfInterop.ResBytesAsync(NativeHandle);

    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return bytes.Length == 0 ? default : JsonSerializer.Deserialize(bytes, jsonTypeInfo);
    }

    public Task<T?> JsonAsync<T>()
        => JsonAsync(CfJson.GetRequiredTypeInfo<T>());

    public async Task<JsonDocument> JsonDocumentAsync()
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return JsonDocument.Parse(bytes);
    }

    public CfResponse Clone() => new(CfInterop.ResClone(NativeHandle));

    /// <summary>
    /// Sets a header on this response and returns the same response for chaining.
    /// </summary>
    public CfResponse WithHeader(string name, string value)
    {
        Headers.Set(name, value);
        return this;
    }

    /// <summary>
    /// Appends a <c>Set-Cookie</c> header to this response and returns the same response for chaining.
    /// </summary>
    public CfResponse WithCookie(string name, string value, CfCookieOptions? options = null)
    {
        Headers.Append("Set-Cookie", CfCookieHelper.FormatSetCookie(name, value, options));
        return this;
    }

    /// <summary>
    /// Appends an expired <c>Set-Cookie</c> header to delete a cookie on the client.
    /// </summary>
    public CfResponse DeleteCookie(string name, string? path = "/", string? domain = null)
        => WithCookie(name, string.Empty, new CfCookieOptions
        {
            Path = path,
            Domain = domain,
            Expires = DateTimeOffset.UnixEpoch,
            MaxAge = TimeSpan.Zero,
        });

    public static CfResponse OkText(string body) => Text(body, 200);

    public static CfResponse Text(string body, int status = 200, string contentType = "text/plain; charset=utf-8", CfHeaders? headers = null)
    {
        var ownsHeaders = headers is null;
        headers ??= new CfHeaders();
        try
        {
            if (!headers.Has("content-type"))
            {
                headers.Set("content-type", contentType);
            }
            return new CfResponse(CfInterop.ResCreateText(body, status, null, headers.NativeHandle));
        }
        finally
        {
            if (ownsHeaders) headers.Dispose();
        }
    }

    public static CfResponse Html(string html, int status = 200, CfHeaders? headers = null)
        => Text(html, status, "text/html; charset=utf-8", headers);

    public static CfResponse Json(string rawJson, int status = 200, CfHeaders? headers = null)
        => Text(rawJson, status, "application/json; charset=utf-8", headers);

    public static CfResponse Json<T>(T value, JsonTypeInfo<T> jsonTypeInfo, int status = 200, CfHeaders? headers = null)
    {
        var utf8 = JsonSerializer.SerializeToUtf8Bytes(value, jsonTypeInfo);
        return Bytes(utf8, status, "application/json; charset=utf-8", headers);
    }

    public static CfResponse Json<T>(T value, int status = 200, CfHeaders? headers = null)
        => Json(value, CfJson.GetRequiredTypeInfo<T>(), status, headers);

    public static CfResponse Bytes(byte[] body, int status = 200, string contentType = "application/octet-stream", CfHeaders? headers = null)
    {
        var ownsHeaders = headers is null;
        headers ??= new CfHeaders();
        try
        {
            if (!headers.Has("content-type"))
            {
                headers.Set("content-type", contentType);
            }
            return new CfResponse(CfInterop.ResCreateBytes(body, status, null, headers.NativeHandle));
        }
        finally
        {
            if (ownsHeaders) headers.Dispose();
        }
    }

    /// <summary>
    /// Creates a zero-copy streaming response backed by an existing <see cref="CfBodyStream"/>.
    /// </summary>
    public static CfResponse Stream(
        CfBodyStream stream,
        int status = 200,
        string? contentType = null,
        CfHeaders? headers = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var ownsHeaders = headers is null && contentType is not null;
        if (contentType is not null)
        {
            headers ??= new CfHeaders();
            if (!headers.Has("content-type"))
            {
                headers.Set("content-type", contentType);
            }
        }

        try
        {
            return new CfResponse(CfInterop.ResCreateStream(stream.NativeHandle, status, null, headers?.NativeHandle));
        }
        finally
        {
            if (ownsHeaders) headers?.Dispose();
        }
    }

    /// <summary>
    /// Zero-copy streams an R2 object directly to the HTTP response.
    /// Returns <c>304 Not Modified</c> when <see cref="CfR2Object.HasBody"/> is <c>false</c> (conditional <c>onlyIf</c> miss).
    /// </summary>
    public static CfResponse FromR2Object(CfR2Object r2Object, int status = 200)
    {
        ArgumentNullException.ThrowIfNull(r2Object);
        using var headers = new CfHeaders();
        if (!string.IsNullOrEmpty(r2Object.HttpETag))
        {
            headers.Set("ETag", r2Object.HttpETag);
        }
        else if (!string.IsNullOrEmpty(r2Object.ETag))
        {
            headers.Set("ETag", r2Object.ETag);
        }

        if (!string.IsNullOrEmpty(r2Object.ContentType))
        {
            headers.Set("Content-Type", r2Object.ContentType);
        }

        if (!r2Object.HasBody)
        {
            return Empty(304, headers);
        }

        var bodyStream = r2Object.BodyStream
            ?? throw new SharpFlareException($"R2 object '{r2Object.Key}' reported HasBody=true but had no readable stream.");
        return new CfResponse(CfInterop.ResCreateStream(bodyStream.NativeHandle, status, null, headers.NativeHandle));
    }

    /// <summary>
    /// Returns a Server-Sent Events (SSE) response backed by an existing event <see cref="CfBodyStream"/>.
    /// </summary>
    public static CfResponse ServerSentEvents(CfBodyStream eventStream, CfHeaders? headers = null)
    {
        ArgumentNullException.ThrowIfNull(eventStream);
        var ownsHeaders = headers is null;
        headers ??= new CfHeaders();
        try
        {
            if (!headers.Has("content-type"))
            {
                headers.Set("content-type", "text/event-stream; charset=utf-8");
            }
            if (!headers.Has("cache-control"))
            {
                headers.Set("cache-control", "no-cache");
            }
            return new CfResponse(CfInterop.ResCreateStream(eventStream.NativeHandle, 200, null, headers.NativeHandle));
        }
        finally
        {
            if (ownsHeaders) headers.Dispose();
        }
    }

    /// <summary>
    /// Creates a streaming Server-Sent Events (SSE) response driven asynchronously by <paramref name="producer"/>.
    /// Pass <paramref name="ctx"/> so Cloudflare Workers extends isolate lifetime until streaming finishes.
    /// </summary>
    public static CfResponse ServerSentEvents(
        Func<CfSseWriter, Task> producer,
        CfExecutionContext? ctx = null,
        CfHeaders? headers = null)
    {
        ArgumentNullException.ThrowIfNull(producer);
        var pair = CfInterop.SseCreateTransformStream();
        var readable = pair[0];
        var writerHandle = pair[1];

        CfResponse response;
        using (var bodyStream = new CfBodyStream(readable))
        {
            response = ServerSentEvents(bodyStream, headers);
        }

        var sseWriter = new CfSseWriter(writerHandle);
        var pumpTask = PumpSseProducerAsync(sseWriter, producer);
        ctx?.WaitUntil(pumpTask);
        return response;
    }

    /// <summary>
    /// Creates a streaming Server-Sent Events (SSE) response from an <see cref="IAsyncEnumerable{T}"/> of <see cref="CfSseEvent"/>.
    /// </summary>
    public static CfResponse ServerSentEvents(
        IAsyncEnumerable<CfSseEvent> events,
        CfExecutionContext? ctx = null,
        CfHeaders? headers = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        return ServerSentEvents(async writer =>
        {
            await foreach (var evt in events.ConfigureAwait(false))
            {
                await writer.SendAsync(evt).ConfigureAwait(false);
            }
        }, ctx, headers);
    }

    private static async Task PumpSseProducerAsync(CfSseWriter sseWriter, Func<CfSseWriter, Task> producer)
    {
        try
        {
            await producer(sseWriter).ConfigureAwait(false);
            await sseWriter.CompleteAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await sseWriter.AbortAsync(ex.Message).ConfigureAwait(false);
        }
    }

    public static CfResponse Empty(int status = 204, CfHeaders? headers = null)
        => new(CfInterop.ResCreateText(null, status, null, headers?.NativeHandle));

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
        => new(CfInterop.ResCreateWebSocket(clientSocket.NativeHandle, headers?.NativeHandle));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bodyStream?.Dispose();
        _headers?.Dispose();
        NativeHandle.Dispose();
    }
}
