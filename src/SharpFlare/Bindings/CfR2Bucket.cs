using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

public sealed class CfR2PutOptions
{
    public string? ContentType { get; set; }
    public string? CacheControl { get; set; }
    public string? ContentDisposition { get; set; }
    public string? ContentEncoding { get; set; }
    public string? ContentLanguage { get; set; }
    public Dictionary<string, string>? CustomMetadata { get; set; }
}

/// <summary>
/// Byte range specification for partial <see cref="CfR2Bucket.GetAsync(string, CfR2GetOptions?)"/> reads.
/// </summary>
public sealed class CfR2Range
{
    public long? Offset { get; set; }
    public long? Length { get; set; }
    public long? Suffix { get; set; }
}

/// <summary>
/// Preconditions for conditional <see cref="CfR2Bucket.GetAsync(string, CfR2GetOptions?)"/> reads.
/// </summary>
public sealed class CfR2Conditional
{
    public string? EtagMatches { get; set; }
    public string? EtagDoesNotMatch { get; set; }
    public DateTimeOffset? UploadedBefore { get; set; }
    public DateTimeOffset? UploadedAfter { get; set; }
}

/// <summary>
/// Options for range and conditional R2 object retrieval.
/// </summary>
public sealed class CfR2GetOptions
{
    public CfR2Range? Range { get; set; }
    public CfR2Conditional? OnlyIf { get; set; }
}

public sealed class CfR2ObjectInfo
{
    public string Key { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public long Size { get; init; }
    public string ETag { get; init; } = string.Empty;
    public string HttpETag { get; init; } = string.Empty;
    public DateTimeOffset? Uploaded { get; init; }
    public string? ContentType { get; init; }
    public bool HasBody { get; init; }
    public IReadOnlyDictionary<string, string> CustomMetadata { get; init; } = new Dictionary<string, string>();

    internal static CfR2ObjectInfo FromJson(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return new CfR2ObjectInfo();
        return ReadFromReader(ref reader);
    }

    internal static CfR2ObjectInfo ReadFromReader(ref Utf8JsonReader reader)
    {
        string key = string.Empty, version = string.Empty, etag = string.Empty, httpEtag = string.Empty;
        long size = 0;
        string? uploaded = null, contentType = null;
        bool hasBody = false;
        Dictionary<string, string>? customMeta = null;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.ValueTextEquals("key"u8)) { reader.Read(); key = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
            else if (reader.ValueTextEquals("version"u8)) { reader.Read(); version = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
            else if (reader.ValueTextEquals("size"u8)) { reader.Read(); size = SharpFlareJson.GetNullableInt64(ref reader) ?? 0; }
            else if (reader.ValueTextEquals("etag"u8)) { reader.Read(); etag = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
            else if (reader.ValueTextEquals("httpEtag"u8)) { reader.Read(); httpEtag = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
            else if (reader.ValueTextEquals("uploaded"u8)) { reader.Read(); uploaded = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("contentType"u8)) { reader.Read(); contentType = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("hasBody"u8)) { reader.Read(); hasBody = SharpFlareJson.GetBoolOrDefault(ref reader); }
            else if (reader.ValueTextEquals("customMetadata"u8)) { reader.Read(); customMeta = reader.TokenType == JsonTokenType.StartObject ? SharpFlareJson.ReadStringDictionary(ref reader) : null; }
            else { reader.Read(); reader.Skip(); }
        }

        return new CfR2ObjectInfo
        {
            Key = key,
            Version = version,
            Size = size,
            ETag = etag,
            HttpETag = httpEtag,
            Uploaded = uploaded is not null && DateTimeOffset.TryParse(uploaded, out var dt) ? dt : null,
            ContentType = contentType,
            HasBody = hasBody,
            CustomMetadata = customMeta ?? new Dictionary<string, string>(),
        };
    }
}

public sealed class CfR2Object : IDisposable
{
    private CfBodyStream? _bodyStream;
    private bool _bodyStreamLoaded;
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfR2Object(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
        var metaJson = CfInterop.R2ObjectMetadataJson(handle);
        Info = CfR2ObjectInfo.FromJson(metaJson);
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfR2Object(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
        var metaJson = CfInterop.R2ObjectMetadataJson(nativeHandle);
        Info = CfR2ObjectInfo.FromJson(metaJson);
    }
#endif

    public CfR2ObjectInfo Info { get; }

    public string Key => Info.Key;
    public long Size => Info.Size;
    public string ETag => Info.ETag;
    public string HttpETag => Info.HttpETag;
    public string? ContentType => Info.ContentType;
    public bool HasBody => Info.HasBody;
    public IReadOnlyDictionary<string, string> CustomMetadata => Info.CustomMetadata;

    /// <summary>
    /// Lazy streaming handle to the R2 object body (<c>r2Object.body</c>), or <c>null</c> if
    /// <see cref="HasBody"/> is <c>false</c> (for example, on a failed conditional <c>OnlyIf</c> check).
    /// </summary>
    public CfBodyStream? BodyStream
    {
        get
        {
            if (!_bodyStreamLoaded)
            {
                _bodyStreamLoaded = true;
                var streamHandle = CfInterop.R2ObjectGetBody(NativeHandle);
                if (streamHandle is not null)
                {
                    _bodyStream = new CfBodyStream(streamHandle);
                }
            }
            return _bodyStream;
        }
    }

    public Task<string> TextAsync() => CfInterop.R2ObjectTextAsync(NativeHandle);

    public Task<byte[]> BytesAsync() => CfInterop.R2ObjectBytesAsync(NativeHandle);

    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return bytes.Length == 0 ? default : JsonSerializer.Deserialize(bytes, jsonTypeInfo);
    }

    public Task<T?> JsonAsync<T>()
        => JsonAsync(CfJson.GetRequiredTypeInfo<T>());

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bodyStream?.Dispose();
        NativeHandle.Dispose();
    }
}

public sealed class CfR2ListResult
{
    public IReadOnlyList<CfR2ObjectInfo> Objects { get; init; } = [];
    public bool Truncated { get; init; }
    public string? Cursor { get; init; }
    public IReadOnlyList<string> DelimitedPrefixes { get; init; } = [];
}

/// <summary>
/// Wraps a Cloudflare R2 Object Storage bucket binding (<c>R2Bucket</c>).
/// </summary>
public sealed class CfR2Bucket : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfR2Bucket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfR2Bucket(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public async Task<CfR2Object?> GetAsync(string key, CfR2GetOptions? options = null)
    {
        var obj = await CfInterop.R2GetAsync(NativeHandle, key, SerializeGetOptions(options)).ConfigureAwait(false);
        return obj is null ? null : new CfR2Object(obj);
    }

    public async Task<CfR2ObjectInfo?> HeadAsync(string key)
    {
        using var obj = await CfInterop.R2HeadAsync(NativeHandle, key).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    public async Task<CfR2ObjectInfo?> PutAsync(string key, string value, CfR2PutOptions? options = null)
    {
        using var obj = await CfInterop.R2PutTextAsync(NativeHandle, key, value, SerializePutOptions(options)).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    public async Task<CfR2ObjectInfo?> PutAsync(string key, byte[] value, CfR2PutOptions? options = null)
    {
        using var obj = await CfInterop.R2PutBytesAsync(NativeHandle, key, value, SerializePutOptions(options)).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    /// <summary>
    /// Uploads a <see cref="CfBodyStream"/> directly to R2 without buffering the payload into Wasm memory.
    /// </summary>
    public async Task<CfR2ObjectInfo?> PutAsync(string key, CfBodyStream stream, CfR2PutOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var obj = await CfInterop.R2PutStreamAsync(NativeHandle, key, stream.NativeHandle, SerializePutOptions(options)).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    public Task DeleteAsync(params string[] keys)
        => CfInterop.R2DeleteAsync(NativeHandle, keys);

    public async Task<CfR2ListResult> ListAsync(string? prefix = null, int? limit = null, string? cursor = null, string? delimiter = null)
    {
        var json = await CfInterop.R2ListJsonAsync(NativeHandle, prefix, limit, cursor, delimiter).ConfigureAwait(false);
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return new CfR2ListResult();

        var objects = new List<CfR2ObjectInfo>();
        var truncated = false;
        string? nextCursor = null;
        List<string> prefixes = [];

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.ValueTextEquals("objects"u8))
            {
                reader.Read();
                if (reader.TokenType == JsonTokenType.StartArray)
                {
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    {
                        if (reader.TokenType == JsonTokenType.StartObject)
                        {
                            objects.Add(CfR2ObjectInfo.ReadFromReader(ref reader));
                        }
                        else
                        {
                            reader.Skip();
                        }
                    }
                }
                else
                {
                    reader.Skip();
                }
            }
            else if (reader.ValueTextEquals("truncated"u8)) { reader.Read(); truncated = SharpFlareJson.GetBoolOrDefault(ref reader); }
            else if (reader.ValueTextEquals("cursor"u8)) { reader.Read(); nextCursor = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("delimitedPrefixes"u8)) { reader.Read(); prefixes = SharpFlareJson.ReadStringList(ref reader); }
            else { reader.Read(); reader.Skip(); }
        }

        return new CfR2ListResult
        {
            Objects = objects,
            Truncated = truncated,
            Cursor = nextCursor,
            DelimitedPrefixes = prefixes,
        };
    }

    private static string? SerializePutOptions(CfR2PutOptions? options)
    {
        if (options is null) return null;
        return SharpFlareJson.WriteObject(w =>
        {
            if (options.ContentType is not null) w.WriteString("contentType"u8, options.ContentType);
            if (options.CacheControl is not null) w.WriteString("cacheControl"u8, options.CacheControl);
            if (options.ContentDisposition is not null) w.WriteString("contentDisposition"u8, options.ContentDisposition);
            if (options.ContentEncoding is not null) w.WriteString("contentEncoding"u8, options.ContentEncoding);
            if (options.ContentLanguage is not null) w.WriteString("contentLanguage"u8, options.ContentLanguage);
            if (options.CustomMetadata is not null)
            {
                w.WriteStartObject("customMetadata"u8);
                foreach (var kv in options.CustomMetadata)
                {
                    w.WriteString(kv.Key, kv.Value);
                }
                w.WriteEndObject();
            }
        });
    }

    private static string? SerializeGetOptions(CfR2GetOptions? options)
    {
        if (options is null || (options.Range is null && options.OnlyIf is null))
        {
            return null;
        }

        return SharpFlareJson.WriteObject(w =>
        {
            if (options.Range is { } r)
            {
                w.WriteStartObject("range"u8);
                if (r.Offset.HasValue) w.WriteNumber("offset"u8, r.Offset.Value);
                if (r.Length.HasValue) w.WriteNumber("length"u8, r.Length.Value);
                if (r.Suffix.HasValue) w.WriteNumber("suffix"u8, r.Suffix.Value);
                w.WriteEndObject();
            }
            if (options.OnlyIf is { } c)
            {
                w.WriteStartObject("onlyIf"u8);
                if (c.EtagMatches is not null) w.WriteString("etagMatches"u8, c.EtagMatches);
                if (c.EtagDoesNotMatch is not null) w.WriteString("etagDoesNotMatch"u8, c.EtagDoesNotMatch);
                if (c.UploadedBefore.HasValue) w.WriteString("uploadedBefore"u8, c.UploadedBefore.Value.ToUniversalTime().ToString("O"));
                if (c.UploadedAfter.HasValue) w.WriteString("uploadedAfter"u8, c.UploadedAfter.Value.ToUniversalTime().ToString("O"));
                w.WriteEndObject();
            }
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
