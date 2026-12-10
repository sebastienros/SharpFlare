using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Options for storing an object in Cloudflare R2 via <see cref="CfR2Bucket"/> (<c>R2PutOptions</c>),
/// including HTTP metadata (<c>R2HTTPMetadata</c>) and custom user-defined metadata.
/// </summary>
public sealed class CfR2PutOptions
{
    /// <summary>
    /// Gets or sets the <c>Content-Type</c> HTTP metadata header stored with the object.
    /// </summary>
    public string? ContentType { get; set; }

    /// <summary>
    /// Gets or sets the <c>Cache-Control</c> HTTP metadata header stored with the object.
    /// </summary>
    public string? CacheControl { get; set; }

    /// <summary>
    /// Gets or sets the <c>Content-Disposition</c> HTTP metadata header stored with the object.
    /// </summary>
    public string? ContentDisposition { get; set; }

    /// <summary>
    /// Gets or sets the <c>Content-Encoding</c> HTTP metadata header stored with the object.
    /// </summary>
    public string? ContentEncoding { get; set; }

    /// <summary>
    /// Gets or sets the <c>Content-Language</c> HTTP metadata header stored with the object.
    /// </summary>
    public string? ContentLanguage { get; set; }

    /// <summary>
    /// Gets or sets a map of custom, user-defined key-value metadata stored with the object (<c>customMetadata</c>).
    /// </summary>
    public Dictionary<string, string>? CustomMetadata { get; set; }
}

/// <summary>
/// Byte range specification (<c>R2Range</c>) for partial <see cref="CfR2Bucket.GetAsync"/> reads.
/// </summary>
/// <remarks>
/// Cloudflare R2 supports three range variations: <see cref="Offset"/> with an optional <see cref="Length"/>,
/// an optional <see cref="Offset"/> with <see cref="Length"/>, or a <see cref="Suffix"/> alone.
/// </remarks>
public sealed class CfR2Range
{
    /// <summary>
    /// Gets or sets the zero-based byte index to begin returning data from, inclusive.
    /// </summary>
    public long? Offset { get; set; }

    /// <summary>
    /// Gets or sets the number of bytes to return.
    /// If more bytes are requested than exist in the object, fewer bytes may be returned.
    /// </summary>
    public long? Length { get; set; }

    /// <summary>
    /// Gets or sets the number of bytes to return from the end of the object, starting from the last byte.
    /// If more bytes are requested than exist in the object, fewer bytes may be returned.
    /// </summary>
    public long? Suffix { get; set; }
}

/// <summary>
/// Preconditions (<c>R2Conditional</c>) for conditional <see cref="CfR2Bucket.GetAsync"/> reads.
/// </summary>
/// <remarks>
/// If a precondition fails during <see cref="CfR2Bucket.GetAsync"/>, R2 returns an object containing metadata
/// without a body (<see cref="CfR2Object.HasBody"/> is <see langword="false"/>), reducing latency.
/// </remarks>
public sealed class CfR2Conditional
{
    /// <summary>
    /// Gets or sets an ETag value requiring the operation to proceed only if the object's ETag matches this string (<c>etagMatches</c>).
    /// </summary>
    public string? EtagMatches { get; set; }

    /// <summary>
    /// Gets or sets an ETag value requiring the operation to proceed only if the object's ETag does not match this string (<c>etagDoesNotMatch</c>).
    /// </summary>
    public string? EtagDoesNotMatch { get; set; }

    /// <summary>
    /// Gets or sets a timestamp requiring the operation to proceed only if the object was uploaded before this date (<c>uploadedBefore</c>).
    /// </summary>
    public DateTimeOffset? UploadedBefore { get; set; }

    /// <summary>
    /// Gets or sets a timestamp requiring the operation to proceed only if the object was uploaded after this date (<c>uploadedAfter</c>).
    /// </summary>
    public DateTimeOffset? UploadedAfter { get; set; }
}

/// <summary>
/// Options (<c>R2GetOptions</c>) for ranged and conditional R2 object retrieval via <see cref="CfR2Bucket.GetAsync"/>.
/// </summary>
public sealed class CfR2GetOptions
{
    /// <summary>
    /// Gets or sets the byte range specifying a subset of bytes to return from the object.
    /// </summary>
    public CfR2Range? Range { get; set; }

    /// <summary>
    /// Gets or sets preconditions that must be satisfied for the object's body to be returned (<c>onlyIf</c>).
    /// </summary>
    public CfR2Conditional? OnlyIf { get; set; }
}

/// <summary>
/// Represents the metadata of an object stored in a Cloudflare R2 bucket (<c>R2Object</c>).
/// </summary>
public sealed class CfR2ObjectInfo
{
    /// <summary>
    /// Gets the object's key within the bucket.
    /// </summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>
    /// Gets the random unique string associated with a specific upload of the key.
    /// </summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>
    /// Gets the size of the object in bytes.
    /// </summary>
    public long Size { get; init; }

    /// <summary>
    /// Gets the unquoted ETag associated with the object upload.
    /// </summary>
    /// <remarks>
    /// Cloudflare recommends using <see cref="HttpETag"/> when returning an ETag in an HTTP response header
    /// so that it is quoted in accordance with RFC 9110.
    /// </remarks>
    public string ETag { get; init; } = string.Empty;

    /// <summary>
    /// Gets the object's ETag formatted in quotes so it can be returned directly in an HTTP <c>ETag</c> response header.
    /// </summary>
    public string HttpETag { get; init; } = string.Empty;

    /// <summary>
    /// Gets the timestamp indicating when the object was uploaded, or <see langword="null"/> if unavailable.
    /// </summary>
    public DateTimeOffset? Uploaded { get; init; }

    /// <summary>
    /// Gets the <c>Content-Type</c> HTTP metadata header stored on the object, if any.
    /// </summary>
    public string? ContentType { get; init; }

    /// <summary>
    /// Gets a value indicating whether the associated <see cref="CfR2Object"/> includes a readable body stream.
    /// </summary>
    /// <remarks>
    /// This is <see langword="false"/> for metadata-only responses such as <see cref="CfR2Bucket.HeadAsync"/>
    /// or when a conditional <see cref="CfR2GetOptions.OnlyIf"/> check fails on <see cref="CfR2Bucket.GetAsync"/>.
    /// </remarks>
    public bool HasBody { get; init; }

    /// <summary>
    /// Gets the map of custom, user-defined metadata associated with the object.
    /// </summary>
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

/// <summary>
/// Wraps a Cloudflare R2 object returned by <see cref="CfR2Bucket.GetAsync"/> (<c>R2ObjectBody</c> or <c>R2Object</c>),
/// combining object metadata with streaming and buffered access to the object's body.
/// </summary>
public sealed class CfR2Object : IDisposable
{
    private CfBodyStream? _bodyStream;
    private bool _bodyStreamLoaded;
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>R2Object</c> / <c>R2ObjectBody</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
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

    /// <summary>
    /// Gets the underlying JavaScript <c>R2Object</c> / <c>R2ObjectBody</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfR2Object(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
        var metaJson = CfInterop.R2ObjectMetadataJson(nativeHandle);
        Info = CfR2ObjectInfo.FromJson(metaJson);
    }
#endif

    /// <summary>
    /// Gets the parsed metadata for this R2 object.
    /// </summary>
    public CfR2ObjectInfo Info { get; }

    /// <summary>
    /// Gets the object's key within the bucket.
    /// </summary>
    public string Key => Info.Key;

    /// <summary>
    /// Gets the size of the object in bytes.
    /// </summary>
    public long Size => Info.Size;

    /// <summary>
    /// Gets the unquoted ETag associated with the object upload.
    /// </summary>
    public string ETag => Info.ETag;

    /// <summary>
    /// Gets the object's ETag formatted in quotes for use in an HTTP <c>ETag</c> response header.
    /// </summary>
    public string HttpETag => Info.HttpETag;

    /// <summary>
    /// Gets the <c>Content-Type</c> HTTP metadata header stored on the object, if any.
    /// </summary>
    public string? ContentType => Info.ContentType;

    /// <summary>
    /// Gets a value indicating whether the object contains a readable body.
    /// </summary>
    /// <remarks>
    /// When a precondition in <see cref="CfR2GetOptions.OnlyIf"/> fails, R2 returns an object whose
    /// <see cref="HasBody"/> is <see langword="false"/> and <see cref="BodyStream"/> is <see langword="null"/>.
    /// </remarks>
    public bool HasBody => Info.HasBody;

    /// <summary>
    /// Gets the map of custom, user-defined metadata associated with the object.
    /// </summary>
    public IReadOnlyDictionary<string, string> CustomMetadata => Info.CustomMetadata;

    /// <summary>
    /// Gets a lazy streaming handle to the R2 object body (<c>r2Object.body</c>), or <see langword="null"/> if
    /// <see cref="HasBody"/> is <see langword="false"/> (for example, on a failed conditional <see cref="CfR2GetOptions.OnlyIf"/> check).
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

    /// <summary>
    /// Consumes the object's body and returns its contents as a UTF-8 string (<c>R2ObjectBody.text()</c>).
    /// </summary>
    /// <returns>A task that resolves to the object's value as a string.</returns>
    public Task<string> TextAsync() => CfInterop.R2ObjectTextAsync(NativeHandle);

    /// <summary>
    /// Consumes the object's body and returns its raw contents as a byte array (<c>R2ObjectBody.arrayBuffer()</c>).
    /// </summary>
    /// <returns>A task that resolves to the object's raw bytes.</returns>
    public Task<byte[]> BytesAsync() => CfInterop.R2ObjectBytesAsync(NativeHandle);

    /// <summary>
    /// Consumes the object's body and deserializes it from JSON using the specified <paramref name="jsonTypeInfo"/>.
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the JSON payload into.</typeparam>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to deserialize the payload.</param>
    /// <returns>
    /// A task that resolves to the deserialized object, or <see langword="default"/> if the body is empty.
    /// </returns>
    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var bytes = await BytesAsync().ConfigureAwait(false);
        return bytes.Length == 0 ? default : JsonSerializer.Deserialize(bytes, jsonTypeInfo);
    }

    /// <summary>
    /// Consumes the object's body and deserializes it from JSON using the registered <see cref="CfJson"/> serializer context.
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the JSON payload into.</typeparam>
    /// <returns>
    /// A task that resolves to the deserialized object, or <see langword="default"/> if the body is empty.
    /// </returns>
    public Task<T?> JsonAsync<T>()
        => JsonAsync(CfJson.GetRequiredTypeInfo<T>());

    /// <summary>
    /// Releases the underlying R2 object handle and any lazily created <see cref="BodyStream"/>.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bodyStream?.Dispose();
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Represents the paginated result of listing objects in a Cloudflare R2 bucket via <see cref="CfR2Bucket.ListAsync"/> (<c>R2Objects</c>).
/// </summary>
public sealed class CfR2ListResult
{
    /// <summary>
    /// Gets the list of objects matching the list request, ordered lexicographically by key.
    /// </summary>
    public IReadOnlyList<CfR2ObjectInfo> Objects { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether there are more results to be retrieved for the list request (<c>truncated</c>).
    /// </summary>
    /// <remarks>
    /// Always check <see cref="Truncated"/> rather than comparing <see cref="Objects"/> count against <c>limit</c>,
    /// because R2 may return fewer entries per response to minimize memory pressure.
    /// </remarks>
    public bool Truncated { get; init; }

    /// <summary>
    /// Gets an opaque pagination token that can be passed to a subsequent <see cref="CfR2Bucket.ListAsync"/> call
    /// to resume listing, or <see langword="null"/> when <see cref="Truncated"/> is <see langword="false"/>.
    /// </summary>
    public string? Cursor { get; init; }

    /// <summary>
    /// Gets the common key prefixes grouped up to the specified delimiter (<c>delimitedPrefixes</c>).
    /// </summary>
    /// <remarks>
    /// When a delimiter such as <c>"/"</c> is provided, this contains all prefixes between the requested prefix
    /// and the next occurrence of the delimiter.
    /// </remarks>
    public IReadOnlyList<string> DelimitedPrefixes { get; init; } = [];
}

/// <summary>
/// Wraps a Cloudflare R2 Object Storage bucket binding (<c>R2Bucket</c>) providing strongly consistent object operations.
/// </summary>
public sealed class CfR2Bucket : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>R2Bucket</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfR2Bucket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>R2Bucket</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfR2Bucket(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Retrieves the object metadata and body for <paramref name="key"/> (<c>R2Bucket.get</c>).
    /// </summary>
    /// <param name="key">The key of the object to retrieve.</param>
    /// <param name="options">Optional byte range and conditional preconditions for the read.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfR2Object"/> if the key exists, or <see langword="null"/> if the key does not exist.
    /// If a precondition in <see cref="CfR2GetOptions.OnlyIf"/> fails, the returned object has <see cref="CfR2Object.HasBody"/> set to <see langword="false"/>.
    /// </returns>
    public async Task<CfR2Object?> GetAsync(string key, CfR2GetOptions? options = null)
    {
        var obj = await CfInterop.R2GetAsync(NativeHandle, key, SerializeGetOptions(options)).ConfigureAwait(false);
        return obj is null ? null : new CfR2Object(obj);
    }

    /// <summary>
    /// Retrieves only the metadata for <paramref name="key"/> without fetching the object body (<c>R2Bucket.head</c>).
    /// </summary>
    /// <param name="key">The key of the object to inspect.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfR2ObjectInfo"/> containing the object's metadata,
    /// or <see langword="null"/> if the key does not exist.
    /// </returns>
    public async Task<CfR2ObjectInfo?> HeadAsync(string key)
    {
        using var obj = await CfInterop.R2HeadAsync(NativeHandle, key).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    /// <summary>
    /// Stores a UTF-8 string value and optional metadata under <paramref name="key"/> (<c>R2Bucket.put</c>).
    /// </summary>
    /// <param name="key">The key under which to store the object.</param>
    /// <param name="value">The string payload to store.</param>
    /// <param name="options">Optional HTTP metadata and custom metadata to attach to the object.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfR2ObjectInfo"/> describing the stored object,
    /// or <see langword="null"/> if the write did not store an object (for example, due to a failed precondition).
    /// </returns>
    /// <remarks>
    /// R2 writes are strongly consistent; once the returned task completes, subsequent reads globally observe the stored object.
    /// </remarks>
    public async Task<CfR2ObjectInfo?> PutAsync(string key, string value, CfR2PutOptions? options = null)
    {
        using var obj = await CfInterop.R2PutTextAsync(NativeHandle, key, value, SerializePutOptions(options)).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    /// <summary>
    /// Stores a raw byte array and optional metadata under <paramref name="key"/> (<c>R2Bucket.put</c>).
    /// </summary>
    /// <param name="key">The key under which to store the object.</param>
    /// <param name="value">The binary payload to store.</param>
    /// <param name="options">Optional HTTP metadata and custom metadata to attach to the object.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfR2ObjectInfo"/> describing the stored object,
    /// or <see langword="null"/> if the write did not store an object.
    /// </returns>
    /// <remarks>
    /// R2 writes are strongly consistent; once the returned task completes, subsequent reads globally observe the stored object.
    /// </remarks>
    public async Task<CfR2ObjectInfo?> PutAsync(string key, byte[] value, CfR2PutOptions? options = null)
    {
        using var obj = await CfInterop.R2PutBytesAsync(NativeHandle, key, value, SerializePutOptions(options)).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    /// <summary>
    /// Uploads a <see cref="CfBodyStream"/> directly to R2 without buffering the payload into Wasm memory (<c>R2Bucket.put</c>).
    /// </summary>
    /// <param name="key">The key under which to store the object.</param>
    /// <param name="stream">
    /// The readable stream to upload. In Cloudflare R2, a <c>ReadableStream</c> passed to <c>put()</c>
    /// must have a known length (such as a request body with a <c>Content-Length</c> header or a <c>FixedLengthStream</c>).
    /// </param>
    /// <param name="options">Optional HTTP metadata and custom metadata to attach to the object.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfR2ObjectInfo"/> describing the stored object,
    /// or <see langword="null"/> if the write did not store an object.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
    public async Task<CfR2ObjectInfo?> PutAsync(string key, CfBodyStream stream, CfR2PutOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var obj = await CfInterop.R2PutStreamAsync(NativeHandle, key, stream.NativeHandle, SerializePutOptions(options)).ConfigureAwait(false);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    /// <summary>
    /// Deletes one or more objects and their metadata from the bucket (<c>R2Bucket.delete</c>).
    /// </summary>
    /// <param name="keys">The key or keys to delete. Up to 1,000 keys may be deleted in a single call.</param>
    /// <returns>A task that completes when the deletion succeeds.</returns>
    /// <remarks>
    /// R2 deletes are strongly consistent; once the returned task completes, subsequent reads globally no longer observe the deleted keys.
    /// </remarks>
    public Task DeleteAsync(params string[] keys)
        => CfInterop.R2DeleteAsync(NativeHandle, keys);

    /// <summary>
    /// Lists objects stored in the bucket in lexicographical order (<c>R2Bucket.list</c>).
    /// </summary>
    /// <param name="prefix">Optional key prefix; only keys beginning with this prefix are returned.</param>
    /// <param name="limit">
    /// Optional maximum number of results to return. Defaults to 1,000, with a maximum of 1,000.
    /// R2 may return fewer entries than requested to minimize Worker memory pressure.
    /// </param>
    /// <param name="cursor">
    /// Optional opaque pagination token from a previous <see cref="CfR2ListResult.Cursor"/> to continue listing from that point.
    /// </param>
    /// <param name="delimiter">
    /// Optional character (commonly <c>"/"</c>) used to group keys into <see cref="CfR2ListResult.DelimitedPrefixes"/>.
    /// </param>
    /// <returns>
    /// A task that resolves to a <see cref="CfR2ListResult"/> containing matching objects, pagination state, and delimited prefixes.
    /// </returns>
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

    /// <summary>
    /// Releases the underlying native binding handle associated with this R2 bucket.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
