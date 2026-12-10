using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps an incoming or outgoing Cloudflare Workers <c>Request</c>.
/// </summary>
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
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfRequest(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfRequest(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfRequest(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Constructs a new <see cref="CfRequest"/> suitable for <see cref="CfFetch"/>, <see cref="Bindings.CfCache"/>,
    /// <see cref="Bindings.CfServiceFetcher"/>, or desktop unit tests.
    /// </summary>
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

    public string Method => CfInterop.ReqGetMethod(NativeHandle);

    public string Url => CfInterop.ReqGetUrl(NativeHandle);

    public Uri Uri => _uri ??= new Uri(Url);

    public string Path => _path ??= CfInterop.ReqGetPathname(NativeHandle);

    /// <summary>
    /// First-value-wins lookup dictionary of URL query parameters (consistent with <see cref="GetQuery"/>).
    /// Use <see cref="QueryAll"/> or <see cref="GetQueryValues"/> to access repeated keys.
    /// </summary>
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
    /// Multi-value query parameter dictionary preserving all values for repeated query keys.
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

    public string? GetQuery(string name)
        => _query is not null
            ? (_query.TryGetValue(name, out var value) ? value : null)
            : CfInterop.ReqGetQueryParam(NativeHandle, name);

    public IReadOnlyList<string> GetQueryValues(string name)
        => QueryAll.TryGetValue(name, out var values) ? values : Array.Empty<string>();

    public CfHeaders Headers => _headers ??= new CfHeaders(CfInterop.ReqGetHeaders(NativeHandle));

    /// <summary>
    /// Lazy streaming handle to the request body (<c>request.body</c>), or <c>null</c> for bodyless requests.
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
    /// Parsed cookies from the incoming <c>Cookie</c> request header.
    /// </summary>
    public IReadOnlyDictionary<string, string> Cookies
        => _cookies ??= CfCookieHelper.ParseRequestCookies(Headers.Get("cookie"));

    public string? GetCookie(string name)
        => Cookies.TryGetValue(name, out var value) ? value : null;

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

    public Task<string> TextAsync() => CfInterop.ReqTextAsync(NativeHandle);

    public Task<byte[]> BytesAsync() => CfInterop.ReqBytesAsync(NativeHandle);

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

    /// <summary>
    /// Parses a <c>multipart/form-data</c> or <c>application/x-www-form-urlencoded</c> request body.
    /// </summary>
    public async Task<CfFormData> FormDataAsync()
    {
        using var fdResult = await CfInterop.ReqFormDataReadAsync(NativeHandle).ConfigureAwait(false);
        var metaJson = CfInterop.FormDataGetMetaJson(fdResult);
        var blobHandles = CfInterop.FormDataGetFiles(fdResult);
        return CfFormData.FromHost(metaJson, blobHandles);
    }

    public CfRequest Clone() => new(CfInterop.ReqClone(NativeHandle));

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
