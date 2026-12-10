using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Workers <c>Response</c> representing an HTTP response in the Fetch API, and provides fluent
/// builders for text, JSON, HTML, binary, streaming, Server-Sent Events, redirect, error, and WebSocket upgrade responses.
/// </summary>
/// <remarks>
/// Cloudflare Workers automatically computes the <c>Content-Length</c> header for fixed-length bodies (strings or byte arrays)
/// and uses chunked transfer encoding for arbitrary <c>ReadableStream</c> bodies. Always dispose responses obtained from
/// outbound <see cref="CfFetch"/> calls when no longer needed.
/// </remarks>
public sealed class CfResponse : IDisposable
{
    private CfHeaders? _headers;
    private CfBodyStream? _bodyStream;
    private bool _bodyStreamLoaded;
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>Response</c> object handle in the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new <see cref="CfResponse"/> wrapping an existing JavaScript <c>Response</c> handle.
    /// </summary>
    /// <param name="handle">The underlying JavaScript <c>Response</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfResponse(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>Response</c> object handle.
    /// </summary>
    /// <remarks>
    /// Only available when running inside the Cloudflare Workers WebAssembly runtime.
    /// </remarks>
    /// <exception cref="PlatformNotSupportedException">Always thrown outside the Cloudflare Workers WebAssembly runtime.</exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new <see cref="CfResponse"/> wrapping an existing JavaScript <c>Response</c> handle.
    /// </summary>
    /// <param name="handle">The underlying JavaScript <c>Response</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">Always thrown outside the Cloudflare Workers WebAssembly runtime.</exception>
    public CfResponse(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfResponse(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Gets the HTTP status code of the response (for example, <c>200</c> for success), corresponding to <c>response.status</c>.
    /// </summary>
    public int Status => CfInterop.ResGetStatus(NativeHandle);

    /// <summary>
    /// Gets the status message corresponding to <see cref="Status"/> (for example, <c>"OK"</c> for <c>200</c>),
    /// corresponding to <c>response.statusText</c>.
    /// </summary>
    public string StatusText => CfInterop.ResGetStatusText(NativeHandle);

    /// <summary>
    /// Gets a value indicating whether the response was successful (<see cref="Status"/> in the range <c>200</c>–<c>299</c>),
    /// corresponding to <c>response.ok</c>.
    /// </summary>
    public bool Ok => CfInterop.ResGetOk(NativeHandle);

    /// <summary>
    /// Gets the <see cref="CfHeaders"/> collection associated with this response, corresponding to <c>response.headers</c>.
    /// </summary>
    public CfHeaders Headers => _headers ??= new CfHeaders(CfInterop.ResGetHeaders(NativeHandle));

    /// <summary>
    /// Gets a lazy streaming handle to the response body (<c>response.body</c>), or <see langword="null"/> for bodyless responses.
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

    /// <summary>
    /// Reads the response stream to completion and returns the body as a UTF-8 string, equivalent to <c>response.text()</c>.
    /// </summary>
    /// <returns>A task that resolves with the text representation of the response body.</returns>
    public Task<string> TextAsync() => CfInterop.ResTextAsync(NativeHandle);

    /// <summary>
    /// Reads the response stream to completion and returns the body as a byte array, equivalent to <c>response.arrayBuffer()</c>.
    /// </summary>
    /// <returns>A task that resolves with the raw bytes of the response body.</returns>
    public Task<byte[]> BytesAsync() => CfInterop.ResBytesAsync(NativeHandle);

    /// <summary>
    /// Reads the response stream to completion and deserializes it from JSON using an AOT-safe <see cref="JsonTypeInfo{T}"/>,
    /// equivalent to <c>response.json()</c>.
    /// </summary>
    /// <typeparam name="T">The target CLR type to deserialize into.</typeparam>
    /// <param name="jsonTypeInfo">The source-generated <see cref="JsonTypeInfo{T}"/> metadata for <typeparamref name="T"/>.</param>
    /// <returns>A task that resolves with the deserialized value, or <see langword="default"/> if the response body is empty.</returns>
    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return bytes.Length == 0 ? default : JsonSerializer.Deserialize(bytes, jsonTypeInfo);
    }

    /// <summary>
    /// Reads the response stream to completion and deserializes it from JSON using the <see cref="JsonTypeInfo{T}"/>
    /// registered with <see cref="CfJson"/>.
    /// </summary>
    /// <typeparam name="T">The target CLR type to deserialize into.</typeparam>
    /// <returns>A task that resolves with the deserialized value, or <see langword="default"/> if the response body is empty.</returns>
    /// <remarks>
    /// Requires <typeparamref name="T"/> to be registered via <see cref="CfJson.Configure"/>, <see cref="CfJson.AddResolver"/>,
    /// or <see cref="WorkerAttribute.JsonContext"/>.
    /// </remarks>
    public Task<T?> JsonAsync<T>()
        => JsonAsync(CfJson.GetRequiredTypeInfo<T>());

    /// <summary>
    /// Reads the response body and parses it into a disposable <see cref="JsonDocument"/>.
    /// </summary>
    /// <returns>A task that resolves with the parsed <see cref="JsonDocument"/>.</returns>
    public async Task<JsonDocument> JsonDocumentAsync()
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return JsonDocument.Parse(bytes);
    }

    /// <summary>
    /// Creates a clone of this <see cref="CfResponse"/>, equivalent to <c>response.clone()</c>.
    /// </summary>
    /// <returns>A new <see cref="CfResponse"/> cloned from this response.</returns>
    public CfResponse Clone() => new(CfInterop.ResClone(NativeHandle));

    /// <summary>
    /// Sets a header on this response and returns the same <see cref="CfResponse"/> instance for fluent chaining.
    /// </summary>
    /// <param name="name">The HTTP header name.</param>
    /// <param name="value">The HTTP header value.</param>
    /// <returns>This <see cref="CfResponse"/> instance.</returns>
    public CfResponse WithHeader(string name, string value)
    {
        Headers.Set(name, value);
        return this;
    }

    /// <summary>
    /// Appends a <c>Set-Cookie</c> header to this response and returns the same <see cref="CfResponse"/> instance for fluent chaining.
    /// </summary>
    /// <param name="name">The cookie name.</param>
    /// <param name="value">The cookie value (URL-encoded when serialized).</param>
    /// <param name="options">Optional cookie attributes; when <see langword="null"/>, default secure options from <see cref="CfCookieOptions"/> are used.</param>
    /// <returns>This <see cref="CfResponse"/> instance.</returns>
    public CfResponse WithCookie(string name, string value, CfCookieOptions? options = null)
    {
        Headers.Append("Set-Cookie", CfCookieHelper.FormatSetCookie(name, value, options));
        return this;
    }

    /// <summary>
    /// Appends an expired <c>Set-Cookie</c> header (<c>Expires=Thu, 01 Jan 1970 00:00:00 GMT; Max-Age=0</c>) to instruct
    /// the client to delete the specified cookie.
    /// </summary>
    /// <param name="name">The name of the cookie to delete.</param>
    /// <param name="path">The cookie path matching the original cookie (defaults to <c>"/"</c>).</param>
    /// <param name="domain">Optional cookie domain matching the original cookie.</param>
    /// <returns>This <see cref="CfResponse"/> instance.</returns>
    public CfResponse DeleteCookie(string name, string? path = "/", string? domain = null)
        => WithCookie(name, string.Empty, new CfCookieOptions
        {
            Path = path,
            Domain = domain,
            Expires = DateTimeOffset.UnixEpoch,
            MaxAge = TimeSpan.Zero,
        });

    /// <summary>
    /// Creates an HTTP <c>200 OK</c> plain-text response (<c>text/plain; charset=utf-8</c>).
    /// </summary>
    /// <param name="body">The UTF-8 text response body.</param>
    /// <returns>A new <see cref="CfResponse"/>.</returns>
    public static CfResponse OkText(string body) => Text(body, 200);

    /// <summary>
    /// Creates a text response with the specified status code, content type, and optional headers.
    /// </summary>
    /// <param name="body">The UTF-8 text response body.</param>
    /// <param name="status">The HTTP status code (defaults to <c>200</c>).</param>
    /// <param name="contentType">The <c>Content-Type</c> header value if not already specified in <paramref name="headers"/> (defaults to <c>"text/plain; charset=utf-8"</c>).</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new <see cref="CfResponse"/>.</returns>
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

    /// <summary>
    /// Creates an HTML response (<c>text/html; charset=utf-8</c>) with the specified status code and optional headers.
    /// </summary>
    /// <param name="html">The HTML markup string.</param>
    /// <param name="status">The HTTP status code (defaults to <c>200</c>).</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new <see cref="CfResponse"/>.</returns>
    public static CfResponse Html(string html, int status = 200, CfHeaders? headers = null)
        => Text(html, status, "text/html; charset=utf-8", headers);

    /// <summary>
    /// Creates a JSON response (<c>application/json; charset=utf-8</c>) from a pre-serialized JSON string.
    /// </summary>
    /// <param name="rawJson">The raw JSON string payload.</param>
    /// <param name="status">The HTTP status code (defaults to <c>200</c>).</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new <see cref="CfResponse"/>.</returns>
    public static CfResponse Json(string rawJson, int status = 200, CfHeaders? headers = null)
        => Text(rawJson, status, "application/json; charset=utf-8", headers);

    /// <summary>
    /// Creates a JSON response (<c>application/json; charset=utf-8</c>) by serializing <paramref name="value"/>
    /// with an AOT-safe <see cref="JsonTypeInfo{T}"/>, equivalent to <c>Response.json()</c>.
    /// </summary>
    /// <typeparam name="T">The CLR type of <paramref name="value"/>.</typeparam>
    /// <param name="value">The value to serialize as JSON.</param>
    /// <param name="jsonTypeInfo">The source-generated <see cref="JsonTypeInfo{T}"/> metadata for <typeparamref name="T"/>.</param>
    /// <param name="status">The HTTP status code (defaults to <c>200</c>).</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new <see cref="CfResponse"/>.</returns>
    public static CfResponse Json<T>(T value, JsonTypeInfo<T> jsonTypeInfo, int status = 200, CfHeaders? headers = null)
    {
        var utf8 = JsonSerializer.SerializeToUtf8Bytes(value, jsonTypeInfo);
        return Bytes(utf8, status, "application/json; charset=utf-8", headers);
    }

    /// <summary>
    /// Creates a JSON response (<c>application/json; charset=utf-8</c>) by serializing <paramref name="value"/>
    /// using the <see cref="JsonTypeInfo{T}"/> registered with <see cref="CfJson"/>.
    /// </summary>
    /// <typeparam name="T">The CLR type of <paramref name="value"/>.</typeparam>
    /// <param name="value">The value to serialize as JSON.</param>
    /// <param name="status">The HTTP status code (defaults to <c>200</c>).</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new <see cref="CfResponse"/>.</returns>
    /// <remarks>
    /// Requires <typeparamref name="T"/> to be registered via <see cref="CfJson.Configure"/>, <see cref="CfJson.AddResolver"/>,
    /// or <see cref="WorkerAttribute.JsonContext"/>.
    /// </remarks>
    public static CfResponse Json<T>(T value, int status = 200, CfHeaders? headers = null)
        => Json(value, CfJson.GetRequiredTypeInfo<T>(), status, headers);

    /// <summary>
    /// Creates a binary response from a byte array with the specified status code, content type, and optional headers.
    /// </summary>
    /// <param name="body">The raw response payload bytes.</param>
    /// <param name="status">The HTTP status code (defaults to <c>200</c>).</param>
    /// <param name="contentType">The <c>Content-Type</c> header value if not already specified in <paramref name="headers"/> (defaults to <c>"application/octet-stream"</c>).</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new <see cref="CfResponse"/>.</returns>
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
    /// <param name="stream">The readable stream providing the response body.</param>
    /// <param name="status">The HTTP status code (defaults to <c>200</c>).</param>
    /// <param name="contentType">Optional <c>Content-Type</c> header value to set if not already present in <paramref name="headers"/>.</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new streaming <see cref="CfResponse"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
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
    /// Zero-copy streams an R2 object directly to the HTTP response, populating <c>ETag</c> and <c>Content-Type</c> headers.
    /// Returns <c>304 Not Modified</c> when <see cref="CfR2Object.HasBody"/> is <see langword="false"/> (conditional <c>onlyIf</c> miss).
    /// </summary>
    /// <param name="r2Object">The R2 object to stream.</param>
    /// <param name="status">The HTTP status code used when the object body is returned (defaults to <c>200</c>).</param>
    /// <returns>A new streaming <see cref="CfResponse"/>, or an empty <c>304 Not Modified</c> response if the object has no body.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="r2Object"/> is <see langword="null"/>.</exception>
    /// <exception cref="SharpFlareException">Thrown when <see cref="CfR2Object.HasBody"/> is <see langword="true"/> but the object has no readable body stream.</exception>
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
    /// Returns a Server-Sent Events (SSE) response (<c>text/event-stream; charset=utf-8</c> with <c>Cache-Control: no-cache</c>)
    /// backed by an existing event <see cref="CfBodyStream"/>.
    /// </summary>
    /// <param name="eventStream">The readable stream emitting formatted SSE frames.</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new streaming SSE <see cref="CfResponse"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="eventStream"/> is <see langword="null"/>.</exception>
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
    /// </summary>
    /// <param name="producer">An asynchronous callback that writes SSE events to the provided <see cref="CfSseWriter"/>.</param>
    /// <param name="ctx">Optional <see cref="CfExecutionContext"/> whose <c>waitUntil()</c> is used so Cloudflare Workers extends isolate lifetime until streaming finishes.</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new streaming SSE <see cref="CfResponse"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="producer"/> is <see langword="null"/>.</exception>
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
    /// <param name="events">The asynchronous sequence of SSE events to stream to the client.</param>
    /// <param name="ctx">Optional <see cref="CfExecutionContext"/> used to extend Worker lifetime until the stream completes.</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new streaming SSE <see cref="CfResponse"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="events"/> is <see langword="null"/>.</exception>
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

    /// <summary>
    /// Creates a bodyless response with the specified status code and optional headers.
    /// </summary>
    /// <param name="status">The HTTP status code (defaults to <c>204 No Content</c>).</param>
    /// <param name="headers">Optional custom response headers.</param>
    /// <returns>A new bodyless <see cref="CfResponse"/>.</returns>
    public static CfResponse Empty(int status = 204, CfHeaders? headers = null)
        => new(CfInterop.ResCreateText(null, status, null, headers?.NativeHandle));

    /// <summary>
    /// Creates an HTTP redirect response pointing to <paramref name="url"/>, equivalent to <c>Response.redirect(url, status)</c>.
    /// </summary>
    /// <param name="url">The destination URL for the <c>Location</c> header.</param>
    /// <param name="status">The redirect status code (<c>301</c>, <c>302</c>, <c>303</c>, <c>307</c>, or <c>308</c>; defaults to <c>302</c>).</param>
    /// <returns>A new redirect <see cref="CfResponse"/>.</returns>
    public static CfResponse Redirect(string url, int status = 302)
        => new(CfInterop.ResCreateRedirect(url, status));

    /// <summary>
    /// Creates a plain-text error response with the specified message and status code.
    /// </summary>
    /// <param name="message">The error message body.</param>
    /// <param name="status">The HTTP error status code (defaults to <c>500 Internal Server Error</c>).</param>
    /// <returns>A new error <see cref="CfResponse"/>.</returns>
    public static CfResponse Error(string message, int status = 500)
        => Text(message, status);

    /// <summary>
    /// Creates an HTTP <c>400 Bad Request</c> plain-text response.
    /// </summary>
    /// <param name="message">The response body message (defaults to <c>"Bad Request"</c>).</param>
    /// <returns>A new <c>400</c> <see cref="CfResponse"/>.</returns>
    public static CfResponse BadRequest(string message = "Bad Request") => Text(message, 400);

    /// <summary>
    /// Creates an HTTP <c>401 Unauthorized</c> plain-text response.
    /// </summary>
    /// <param name="message">The response body message (defaults to <c>"Unauthorized"</c>).</param>
    /// <returns>A new <c>401</c> <see cref="CfResponse"/>.</returns>
    public static CfResponse Unauthorized(string message = "Unauthorized") => Text(message, 401);

    /// <summary>
    /// Creates an HTTP <c>403 Forbidden</c> plain-text response.
    /// </summary>
    /// <param name="message">The response body message (defaults to <c>"Forbidden"</c>).</param>
    /// <returns>A new <c>403</c> <see cref="CfResponse"/>.</returns>
    public static CfResponse Forbidden(string message = "Forbidden") => Text(message, 403);

    /// <summary>
    /// Creates an HTTP <c>404 Not Found</c> plain-text response.
    /// </summary>
    /// <param name="message">The response body message (defaults to <c>"Not Found"</c>).</param>
    /// <returns>A new <c>404</c> <see cref="CfResponse"/>.</returns>
    public static CfResponse NotFound(string message = "Not Found") => Text(message, 404);

    /// <summary>
    /// Creates an HTTP <c>405 Method Not Allowed</c> plain-text response.
    /// </summary>
    /// <param name="message">The response body message (defaults to <c>"Method Not Allowed"</c>).</param>
    /// <returns>A new <c>405</c> <see cref="CfResponse"/>.</returns>
    public static CfResponse MethodNotAllowed(string message = "Method Not Allowed") => Text(message, 405);

    /// <summary>
    /// Creates an HTTP <c>101 Switching Protocols</c> response attaching the client side of a <see cref="CfWebSocketPair"/>
    /// via Cloudflare Workers' <c>response.webSocket</c> extension.
    /// </summary>
    /// <param name="clientSocket">The client <see cref="CfWebSocket"/> from a <see cref="CfWebSocketPair"/>.</param>
    /// <param name="headers">Optional additional response headers (for example, <c>Sec-WebSocket-Protocol</c>).</param>
    /// <returns>A new <c>101</c> WebSocket upgrade <see cref="CfResponse"/>.</returns>
    public static CfResponse WebSocketUpgrade(CfWebSocket clientSocket, CfHeaders? headers = null)
        => new(CfInterop.ResCreateWebSocket(clientSocket.NativeHandle, headers?.NativeHandle));

    /// <summary>
    /// Releases the underlying JavaScript handles for this response, its headers, and its body stream.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bodyStream?.Dispose();
        _headers?.Dispose();
        NativeHandle.Dispose();
    }
}
