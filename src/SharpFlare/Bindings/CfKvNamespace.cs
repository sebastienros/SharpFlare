using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Options for writing a key-value pair to Cloudflare Workers KV via <see cref="CfKvNamespace"/>.
/// </summary>
public sealed class CfKvPutOptions
{
    /// <summary>
    /// Gets or sets the absolute expiration time for the key, specified as a Unix timestamp in seconds since the epoch.
    /// </summary>
    /// <remarks>
    /// Expiration targets less than 60 seconds into the future are not supported by Cloudflare Workers KV.
    /// Expiration always takes precedence over <c>cacheTtl</c>.
    /// </remarks>
    public int? Expiration { get; set; }

    /// <summary>
    /// Gets or sets the relative expiration time-to-live (TTL) in seconds from the current time (minimum 60 seconds in Cloudflare KV).
    /// </summary>
    /// <remarks>
    /// Once the TTL elapses, the key is automatically deleted and no longer counts against storage usage.
    /// </remarks>
    public int? ExpirationTtl { get; set; }

    /// <summary>
    /// Gets or sets an optional raw JSON string to attach as arbitrary metadata to the key.
    /// </summary>
    /// <remarks>
    /// The serialized JSON representation of key metadata in Cloudflare Workers KV is limited to 1,024 bytes.
    /// </remarks>
    public string? MetadataJson { get; set; }
}

/// <summary>
/// Describes a single key returned by <see cref="CfKvNamespace.ListAsync"/>.
/// </summary>
public sealed class CfKvKeyInfo
{
    /// <summary>
    /// Gets the key name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets the absolute expiration timestamp of the key in seconds since the Unix epoch,
    /// or <see langword="null"/> if the key has no expiration.
    /// </summary>
    /// <remarks>
    /// Even if the key was written using a relative TTL (<see cref="CfKvPutOptions.ExpirationTtl"/>),
    /// Cloudflare KV always reports the expiration in absolute Unix timestamp form.
    /// </remarks>
    public long? Expiration { get; init; }

    /// <summary>
    /// Gets the JSON metadata associated with the key, or <see langword="null"/> if no non-null metadata was stored.
    /// </summary>
    public JsonElement? Metadata { get; init; }
}

/// <summary>
/// Represents the paginated result of listing keys in a Cloudflare Workers KV namespace via <see cref="CfKvNamespace.ListAsync"/>.
/// </summary>
public sealed class CfKvListResult
{
    /// <summary>
    /// Gets the keys returned for the current page, ordered lexicographically by UTF-8 bytes.
    /// </summary>
    public IReadOnlyList<CfKvKeyInfo> Keys { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether all matching keys have been returned (<c>list_complete</c>).
    /// </summary>
    /// <remarks>
    /// If <see langword="false"/>, there are more keys to fetch using <see cref="Cursor"/>,
    /// even if <see cref="Keys"/> is empty (for example, when recently deleted or expired keys are skipped).
    /// </remarks>
    public bool ListComplete { get; init; }

    /// <summary>
    /// Gets the opaque pagination cursor to pass to a subsequent <see cref="CfKvNamespace.ListAsync"/> call
    /// when <see cref="ListComplete"/> is <see langword="false"/>, or <see langword="null"/> when listing is complete.
    /// </summary>
    public string? Cursor { get; init; }
}

/// <summary>
/// Contains a key's value alongside its associated metadata as returned by <see cref="CfKvNamespace.GetWithMetadataAsync"/>.
/// </summary>
public sealed class CfKvValueWithMetadata
{
    /// <summary>
    /// Gets the string value stored under the key, or <see langword="null"/> if the key does not exist.
    /// </summary>
    public string? Value { get; init; }

    /// <summary>
    /// Gets the JSON metadata stored with the key, or <see langword="null"/> if the key does not exist or has no metadata.
    /// </summary>
    public JsonElement? Metadata { get; init; }
}

/// <summary>
/// Wraps a Cloudflare Workers KV namespace binding (<c>KVNamespace</c>) for eventually consistent, globally distributed key-value storage.
/// </summary>
public sealed class CfKvNamespace : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>KVNamespace</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfKvNamespace(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>KVNamespace</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfKvNamespace(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Reads the value associated with <paramref name="key"/> as a UTF-8 string (<c>KVNamespace.get(key, { type: "text" })</c>).
    /// </summary>
    /// <param name="key">The key to look up in the KV namespace.</param>
    /// <param name="cacheTtl">
    /// Optional duration in seconds to cache the read result (including negative lookups) at the Cloudflare edge location
    /// where it is accessed. Defaults to 60 seconds; minimum is 30 seconds.
    /// </param>
    /// <returns>
    /// A task that resolves to the string value, or <see langword="null"/> if the key does not exist.
    /// </returns>
    public Task<string?> GetTextAsync(string key, int? cacheTtl = null)
        => CfInterop.KvGetTextAsync(NativeHandle, key, cacheTtl);

    /// <summary>
    /// Reads the value associated with <paramref name="key"/> as a raw byte array (<c>KVNamespace.get(key, { type: "arrayBuffer" })</c>).
    /// </summary>
    /// <param name="key">The key to look up in the KV namespace.</param>
    /// <param name="cacheTtl">
    /// Optional duration in seconds to cache the read result (including negative lookups) at the Cloudflare edge location
    /// where it is accessed. Defaults to 60 seconds; minimum is 30 seconds.
    /// </param>
    /// <returns>
    /// A task that resolves to the raw bytes, or <see langword="null"/> if the key does not exist.
    /// </returns>
    public Task<byte[]?> GetBytesAsync(string key, int? cacheTtl = null)
        => CfInterop.KvGetBytesAsync(NativeHandle, key, cacheTtl);

    /// <summary>
    /// Reads the JSON value associated with <paramref name="key"/> and deserializes it using the specified <paramref name="jsonTypeInfo"/>.
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the JSON value into.</typeparam>
    /// <param name="key">The key to look up in the KV namespace.</param>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to deserialize the value.</param>
    /// <param name="cacheTtl">
    /// Optional duration in seconds to cache the read result at the Cloudflare edge location
    /// where it is accessed. Defaults to 60 seconds; minimum is 30 seconds.
    /// </param>
    /// <returns>
    /// A task that resolves to the deserialized value, or <see langword="default"/> if the key does not exist.
    /// </returns>
    public async Task<T?> GetJsonAsync<T>(string key, JsonTypeInfo<T> jsonTypeInfo, int? cacheTtl = null)
    {
        var text = await GetTextAsync(key, cacheTtl).ConfigureAwait(false);
        return text is null ? default : JsonSerializer.Deserialize(text, jsonTypeInfo);
    }

    /// <summary>
    /// Reads the JSON value associated with <paramref name="key"/> and deserializes it using the registered <see cref="CfJson"/> serializer context.
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the JSON value into.</typeparam>
    /// <param name="key">The key to look up in the KV namespace.</param>
    /// <param name="cacheTtl">
    /// Optional duration in seconds to cache the read result at the Cloudflare edge location
    /// where it is accessed. Defaults to 60 seconds; minimum is 30 seconds.
    /// </param>
    /// <returns>
    /// A task that resolves to the deserialized value, or <see langword="default"/> if the key does not exist.
    /// </returns>
    public Task<T?> GetJsonAsync<T>(string key, int? cacheTtl = null)
        => GetJsonAsync(key, CfJson.GetRequiredTypeInfo<T>(), cacheTtl);

    /// <summary>
    /// Reads both the string value and the associated metadata for <paramref name="key"/> (<c>KVNamespace.getWithMetadata</c>).
    /// </summary>
    /// <param name="key">The key to look up in the KV namespace.</param>
    /// <param name="cacheTtl">
    /// Optional duration in seconds to cache the read result at the Cloudflare edge location
    /// where it is accessed. Defaults to 60 seconds; minimum is 30 seconds.
    /// </param>
    /// <returns>
    /// A task that resolves to a <see cref="CfKvValueWithMetadata"/> containing the value and metadata
    /// (both <see langword="null"/> if the key does not exist).
    /// </returns>
    public async Task<CfKvValueWithMetadata> GetWithMetadataAsync(string key, int? cacheTtl = null)
    {
        var json = await CfInterop.KvGetWithMetadataJsonAsync(NativeHandle, key, cacheTtl).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string? value = root.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        JsonElement? metadata = root.TryGetProperty("metadata", out var m) && m.ValueKind != JsonValueKind.Null ? m.Clone() : null;
        return new CfKvValueWithMetadata
        {
            Value = value,
            Metadata = metadata,
        };
    }

    /// <summary>
    /// Creates a new key-value pair or updates an existing one with a string value (<c>KVNamespace.put</c>).
    /// </summary>
    /// <param name="key">
    /// The key to associate with the value. Must not be empty, <c>.</c>, or <c>..</c>, and has a maximum length of 512 bytes.
    /// </param>
    /// <param name="value">The string value to store (maximum size 25 MiB).</param>
    /// <param name="options">Optional expiration and metadata settings for the key.</param>
    /// <returns>A task that completes when the write has been accepted by Cloudflare KV.</returns>
    /// <remarks>
    /// Writes are immediately visible in the same global network location and eventually consistent globally
    /// (typically within 60 seconds, or up to the <c>cacheTtl</c> used by readers). Workers KV allows at most 1 write per second to the same key.
    /// </remarks>
    public Task PutAsync(string key, string value, CfKvPutOptions? options = null)
        => CfInterop.KvPutTextAsync(NativeHandle, key, value, options?.Expiration, options?.ExpirationTtl, options?.MetadataJson);

    /// <summary>
    /// Creates a new key-value pair or updates an existing one with a binary value (<c>KVNamespace.put</c>).
    /// </summary>
    /// <param name="key">
    /// The key to associate with the value. Must not be empty, <c>.</c>, or <c>..</c>, and has a maximum length of 512 bytes.
    /// </param>
    /// <param name="value">The raw byte array to store (maximum size 25 MiB).</param>
    /// <param name="options">Optional expiration and metadata settings for the key.</param>
    /// <returns>A task that completes when the write has been accepted by Cloudflare KV.</returns>
    public Task PutAsync(string key, byte[] value, CfKvPutOptions? options = null)
        => CfInterop.KvPutBytesAsync(NativeHandle, key, value, options?.Expiration, options?.ExpirationTtl, options?.MetadataJson);

    /// <summary>
    /// Serializes <paramref name="value"/> to JSON using <paramref name="jsonTypeInfo"/> and writes it to the KV namespace.
    /// </summary>
    /// <typeparam name="T">The type of value to serialize.</typeparam>
    /// <param name="key">
    /// The key to associate with the serialized JSON value. Must not be empty, <c>.</c>, or <c>..</c>, and has a maximum length of 512 bytes.
    /// </param>
    /// <param name="value">The value to serialize and store.</param>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to serialize <paramref name="value"/>.</param>
    /// <param name="options">Optional expiration and metadata settings for the key.</param>
    /// <returns>A task that completes when the write has been accepted by Cloudflare KV.</returns>
    public Task PutJsonAsync<T>(string key, T value, JsonTypeInfo<T> jsonTypeInfo, CfKvPutOptions? options = null)
    {
        var json = JsonSerializer.Serialize(value, jsonTypeInfo);
        return PutAsync(key, json, options);
    }

    /// <summary>
    /// Serializes <paramref name="value"/> to JSON using the registered <see cref="CfJson"/> serializer context and writes it to the KV namespace.
    /// </summary>
    /// <typeparam name="T">The type of value to serialize.</typeparam>
    /// <param name="key">
    /// The key to associate with the serialized JSON value. Must not be empty, <c>.</c>, or <c>..</c>, and has a maximum length of 512 bytes.
    /// </param>
    /// <param name="value">The value to serialize and store.</param>
    /// <param name="options">Optional expiration and metadata settings for the key.</param>
    /// <returns>A task that completes when the write has been accepted by Cloudflare KV.</returns>
    public Task PutJsonAsync<T>(string key, T value, CfKvPutOptions? options = null)
        => PutJsonAsync(key, value, CfJson.GetRequiredTypeInfo<T>(), options);

    /// <summary>
    /// Deletes the key-value pair for <paramref name="key"/> from the KV namespace (<c>KVNamespace.delete</c>).
    /// </summary>
    /// <param name="key">The key to delete.</param>
    /// <returns>A task that completes when the deletion succeeds.</returns>
    /// <remarks>
    /// Calling this method on a non-existent key succeeds without error.
    /// Deletions are eventually consistent and may take up to 60 seconds (or the reader's <c>cacheTtl</c>) to propagate globally.
    /// </remarks>
    public Task DeleteAsync(string key) => CfInterop.KvDeleteAsync(NativeHandle, key);

    /// <summary>
    /// Lists keys in the KV namespace with optional prefix filtering and cursor-based pagination (<c>KVNamespace.list</c>).
    /// </summary>
    /// <param name="prefix">
    /// Optional prefix to filter returned keys. When paginating a filtered result set,
    /// pass the same <paramref name="prefix"/> on every subsequent call.
    /// </param>
    /// <param name="limit">
    /// Optional maximum number of keys to return. Defaults to and cannot exceed 1,000.
    /// </param>
    /// <param name="cursor">
    /// Optional opaque pagination cursor obtained from <see cref="CfKvListResult.Cursor"/> on a previous call.
    /// </param>
    /// <returns>
    /// A task that resolves to a <see cref="CfKvListResult"/> containing the listed keys, completion flag, and next cursor.
    /// </returns>
    public async Task<CfKvListResult> ListAsync(string? prefix = null, int? limit = null, string? cursor = null)
    {
        var json = await CfInterop.KvListJsonAsync(NativeHandle, prefix, limit, cursor).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var keys = new List<CfKvKeyInfo>();
        if (root.TryGetProperty("keys", out var keysEl) && keysEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var k in keysEl.EnumerateArray())
            {
                keys.Add(new CfKvKeyInfo
                {
                    Name = k.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? string.Empty : string.Empty,
                    Expiration = k.TryGetProperty("expiration", out var exp) && exp.ValueKind == JsonValueKind.Number && exp.TryGetInt64(out var expVal) ? expVal : null,
                    Metadata = k.TryGetProperty("metadata", out var meta) && meta.ValueKind != JsonValueKind.Null ? meta.Clone() : null,
                });
            }
        }

        return new CfKvListResult
        {
            Keys = keys,
            ListComplete = root.TryGetProperty("list_complete", out var lc) && lc.ValueKind == JsonValueKind.True,
            Cursor = root.TryGetProperty("cursor", out var cur) && cur.ValueKind == JsonValueKind.String ? cur.GetString() : null,
        };
    }

    /// <summary>
    /// Releases the underlying native binding handle associated with this KV namespace.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
