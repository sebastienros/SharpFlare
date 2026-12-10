using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps an incoming or outgoing Cloudflare Workers <c>Request</c>, representing an HTTP request in the Fetch API.
/// </summary>
/// <remarks>
/// Incoming <c>Request</c> objects passed to a Worker's fetch handler are immutable; to modify properties of an incoming
/// request or construct an outbound subrequest, create a new instance with <see cref="Create"/>.
/// Always dispose manually created or cloned instances (or use <c>using</c>) to release underlying JavaScript handles.
/// </remarks>
public sealed class CfRequest : IDisposable
{
    private Uri? _uri;
    private string? _path;
    private CfHeaders? _headers;
    private CfBodyStream? _bodyStream;
    private bool _bodyStreamLoaded;
    private CfRequestProperties? _cf;
    private bool _cfLoaded;
    private IReadOnlyDictionary<string, string>? _query;
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _queryAll;
    private IReadOnlyDictionary<string, string>? _cookies;
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>Request</c> object handle in the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new <see cref="CfRequest"/> wrapping an existing JavaScript <c>Request</c> handle.
    /// </summary>
    /// <param name="handle">The underlying JavaScript <c>Request</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfRequest(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>Request</c> object handle.
    /// </summary>
    /// <remarks>
    /// Only available when running inside the Cloudflare Workers WebAssembly runtime.
    /// </remarks>
    /// <exception cref="PlatformNotSupportedException">Always thrown outside the Cloudflare Workers WebAssembly runtime.</exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new <see cref="CfRequest"/> wrapping an existing JavaScript <c>Request</c> handle.
    /// </summary>
    /// <param name="handle">The underlying JavaScript <c>Request</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">Always thrown outside the Cloudflare Workers WebAssembly runtime.</exception>
    public CfRequest(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfRequest(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Constructs a new <see cref="CfRequest"/> suitable for <see cref="CfFetch"/>, <see cref="Bindings.CfCache"/>,
    /// <see cref="Bindings.CfServiceFetcher"/>, or desktop unit tests.
    /// </summary>
    /// <param name="url">The absolute request URL.</param>
    /// <param name="method">The HTTP request method (defaults to <c>"GET"</c>). Cloudflare Workers supports all standard HTTP methods except <c>CONNECT</c>.</param>
    /// <param name="headers">Optional HTTP request headers to attach to the request.</param>
    /// <param name="textBody">Optional UTF-8 text request body. Requests using <c>GET</c> or <c>HEAD</c> cannot have a body.</param>
    /// <param name="bytesBody">Optional binary request body. Requests using <c>GET</c> or <c>HEAD</c> cannot have a body.</param>
    /// <param name="bodyStream">Optional streaming request body (<c>ReadableStream</c>). Using a non-fixed-length stream sends the body with chunked transfer encoding.</param>
    /// <returns>A newly created <see cref="CfRequest"/> instance.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="url"/> or <paramref name="method"/> is <see langword="null"/> or empty.</exception>
    public static CfRequest Create(
        string url,
        string method = "GET",
        CfHeaders? headers = null,
        string? textBody = null,
        byte[]? bytesBody = null,
        CfBodyStream? bodyStream = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(url);
        ArgumentException.ThrowIfNullOrEmpty(method);
        var handle = CfInterop.ReqCreate(
            url,
            method,
            headers?.NativeHandle,
            textBody,
            bytesBody,
            bodyStream?.NativeHandle);
        return new CfRequest(handle);
    }

    /// <summary>
    /// Gets the HTTP request method (for example, <c>"GET"</c>, <c>"POST"</c>, <c>"PUT"</c>, or <c>"DELETE"</c>),
    /// corresponding to <c>request.method</c>.
    /// </summary>
    public string Method => CfInterop.ReqGetMethod(NativeHandle);

    /// <summary>
    /// Gets the full URL string of the request, corresponding to <c>request.url</c>.
    /// </summary>
    public string Url => CfInterop.ReqGetUrl(NativeHandle);

    /// <summary>
    /// Gets the parsed <see cref="System.Uri"/> representation of <see cref="Url"/>.
    /// </summary>
    public Uri Uri => _uri ??= new Uri(Url);

    /// <summary>
    /// Gets the URL pathname component of the request (for example, <c>"/api/items"</c>).
    /// </summary>
    public string Path => _path ??= CfInterop.ReqGetPathname(NativeHandle);

    /// <summary>
    /// Gets a first-value-wins lookup dictionary of URL query parameters (consistent with <see cref="GetQuery"/>).
    /// </summary>
    /// <remarks>
    /// Use <see cref="QueryAll"/> or <see cref="GetQueryValues"/> to access all values when a query key appears multiple times.
    /// </remarks>
    public IReadOnlyDictionary<string, string> Query
    {
        get
        {
            if (_query is null)
            {
                EnsureQueryLoaded();
            }
            return _query!;
        }
    }

    /// <summary>
    /// Gets a multi-value query parameter dictionary preserving all values for repeated query keys.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> QueryAll
    {
        get
        {
            if (_queryAll is null)
            {
                EnsureQueryLoaded();
            }
            return _queryAll!;
        }
    }

    /// <summary>
    /// Returns the first value of the specified URL query parameter, or <see langword="null"/> if not present.
    /// </summary>
    /// <param name="name">The case-sensitive query parameter name.</param>
    /// <returns>The first query parameter value if present; otherwise, <see langword="null"/>.</returns>
    public string? GetQuery(string name)
        => _query is not null
            ? (_query.TryGetValue(name, out var value) ? value : null)
            : CfInterop.ReqGetQueryParam(NativeHandle, name);

    /// <summary>
    /// Returns all values associated with the specified URL query parameter.
    /// </summary>
    /// <param name="name">The case-sensitive query parameter name.</param>
    /// <returns>A read-only list of values for <paramref name="name"/>, or an empty list if the parameter is absent.</returns>
    public IReadOnlyList<string> GetQueryValues(string name)
        => QueryAll.TryGetValue(name, out var values) ? values : Array.Empty<string>();

    /// <summary>
    /// Gets the <see cref="CfHeaders"/> collection associated with this request, corresponding to <c>request.headers</c>.
    /// </summary>
    /// <remarks>
    /// Compared to browsers, Cloudflare Workers imposes very few restrictions on headers and treats headers such as
    /// <c>Cookie</c> like any other header.
    /// </remarks>
    public CfHeaders Headers => _headers ??= new CfHeaders(CfInterop.ReqGetHeaders(NativeHandle));

    /// <summary>
    /// Gets a lazy streaming handle to the request body (<c>request.body</c>), or <see langword="null"/> for bodyless requests.
    /// </summary>
    public CfBodyStream? BodyStream
    {
        get
        {
            if (!_bodyStreamLoaded)
            {
                _bodyStreamLoaded = true;
                var streamHandle = CfInterop.ReqGetBody(NativeHandle);
                if (streamHandle is not null)
                {
                    _bodyStream = new CfBodyStream(streamHandle);
                }
            }
            return _bodyStream;
        }
    }

    /// <summary>
    /// Gets the parsed cookies from the incoming <c>Cookie</c> request header.
    /// </summary>
    public IReadOnlyDictionary<string, string> Cookies
        => _cookies ??= CfCookieHelper.ParseRequestCookies(Headers.Get("cookie"));

    /// <summary>
    /// Returns the value of the specified cookie from the incoming <c>Cookie</c> request header, or <see langword="null"/> if not found.
    /// </summary>
    /// <param name="name">The case-sensitive cookie name.</param>
    /// <returns>The decoded cookie value if present; otherwise, <see langword="null"/>.</returns>
    public string? GetCookie(string name)
        => Cookies.TryGetValue(name, out var value) ? value : null;

    /// <summary>
    /// Gets Cloudflare-specific metadata about the incoming request provided by Cloudflare's global network
    /// (<c>request.cf</c>), or <see langword="null"/> if unavailable.
    /// </summary>
    /// <remarks>
    /// The <c>request.cf</c> object is populated on inbound requests handled by Cloudflare Workers and is not available
    /// in the Cloudflare Workers dashboard or Playground preview editor.
    /// </remarks>
    public CfRequestProperties? Cf
    {
        get
        {
            if (!_cfLoaded)
            {
                _cfLoaded = true;
                var json = CfInterop.ReqGetCfJson(NativeHandle);
                if (!string.IsNullOrEmpty(json))
                {
                    _cf = CfRequestProperties.FromJson(json);
                }
            }
            return _cf;
        }
    }

    /// <summary>
    /// Reads the request body to completion and returns it as a UTF-8 string, equivalent to <c>request.text()</c>.
    /// </summary>
    /// <returns>A task that resolves with the text representation of the request body.</returns>
    public Task<string> TextAsync() => CfInterop.ReqTextAsync(NativeHandle);

    /// <summary>
    /// Reads the request body to completion and returns it as a byte array, equivalent to <c>request.arrayBuffer()</c>.
    /// </summary>
    /// <returns>A task that resolves with the raw bytes of the request body.</returns>
    public Task<byte[]> BytesAsync() => CfInterop.ReqBytesAsync(NativeHandle);

    /// <summary>
    /// Reads and deserializes the JSON request body using an AOT-safe <see cref="JsonTypeInfo{T}"/>, equivalent to <c>request.json()</c>.
    /// </summary>
    /// <typeparam name="T">The target CLR type to deserialize into.</typeparam>
    /// <param name="jsonTypeInfo">The source-generated <see cref="JsonTypeInfo{T}"/> metadata for <typeparamref name="T"/>.</param>
    /// <returns>A task that resolves with the deserialized value, or <see langword="default"/> if the request body is empty.</returns>
    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return bytes.Length == 0 ? default : JsonSerializer.Deserialize(bytes, jsonTypeInfo);
    }

    /// <summary>
    /// Reads and deserializes the JSON request body using the <see cref="JsonTypeInfo{T}"/> registered with <see cref="CfJson"/>.
    /// </summary>
    /// <typeparam name="T">The target CLR type to deserialize into.</typeparam>
    /// <returns>A task that resolves with the deserialized value, or <see langword="default"/> if the request body is empty.</returns>
    /// <remarks>
    /// Requires <typeparamref name="T"/> to be registered via <see cref="CfJson.Configure"/>, <see cref="CfJson.AddResolver"/>,
    /// or <see cref="WorkerAttribute.JsonContext"/>.
    /// </remarks>
    public Task<T?> JsonAsync<T>()
        => JsonAsync(CfJson.GetRequiredTypeInfo<T>());

    /// <summary>
    /// Reads and parses the request body into a disposable <see cref="JsonDocument"/>.
    /// </summary>
    /// <returns>A task that resolves with the parsed <see cref="JsonDocument"/>.</returns>
    public async Task<JsonDocument> JsonDocumentAsync()
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return JsonDocument.Parse(bytes);
    }

    /// <summary>
    /// Parses a <c>multipart/form-data</c> or <c>application/x-www-form-urlencoded</c> request body,
    /// equivalent to <c>request.formData()</c>.
    /// </summary>
    /// <returns>A task that resolves with a disposable <see cref="CfFormData"/> containing the parsed fields and uploaded files.</returns>
    public async Task<CfFormData> FormDataAsync()
    {
        using var fdResult = await CfInterop.ReqFormDataReadAsync(NativeHandle).ConfigureAwait(false);
        var metaJson = CfInterop.FormDataGetMetaJson(fdResult);
        var blobHandles = CfInterop.FormDataGetFiles(fdResult);
        return CfFormData.FromHost(metaJson, blobHandles);
    }

    /// <summary>
    /// Creates a copy of this <see cref="CfRequest"/>, equivalent to <c>request.clone()</c>.
    /// </summary>
    /// <returns>A new <see cref="CfRequest"/> instance cloned from this request.</returns>
    public CfRequest Clone() => new(CfInterop.ReqClone(NativeHandle));

    /// <summary>
    /// Releases the underlying JavaScript handles for this request, its headers, and its body stream.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bodyStream?.Dispose();
        _headers?.Dispose();
        NativeHandle.Dispose();
    }

    private void EnsureQueryLoaded()
    {
        var pairs = SharpFlareJson.ReadStringPairs(CfInterop.ReqGetQueryJson(NativeHandle));
        var firstWins = new Dictionary<string, string>(pairs.Count, StringComparer.Ordinal);
        var allMutable = new Dictionary<string, List<string>>(pairs.Count, StringComparer.Ordinal);

        foreach (var pair in pairs)
        {
            if (!firstWins.ContainsKey(pair.Key))
            {
                firstWins[pair.Key] = pair.Value;
            }
            if (!allMutable.TryGetValue(pair.Key, out var list))
            {
                list = [];
                allMutable[pair.Key] = list;
            }
            list.Add(pair.Value);
        }

        var allReadOnly = new Dictionary<string, IReadOnlyList<string>>(allMutable.Count, StringComparer.Ordinal);
        foreach (var kv in allMutable)
        {
            allReadOnly[kv.Key] = kv.Value;
        }

        _query = firstWins;
        _queryAll = allReadOnly;
    }
}
