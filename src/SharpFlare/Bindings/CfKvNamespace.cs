using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

public sealed class CfKvPutOptions
{
    /// <summary>Unix timestamp (seconds) when the key expires.</summary>
    public int? Expiration { get; set; }

    /// <summary>Relative TTL in seconds (minimum 60 seconds in Cloudflare KV).</summary>
    public int? ExpirationTtl { get; set; }

    /// <summary>Optional raw JSON string attached as key metadata.</summary>
    public string? MetadataJson { get; set; }
}

public sealed class CfKvKeyInfo
{
    public string Name { get; init; } = string.Empty;
    public long? Expiration { get; init; }
    public JsonElement? Metadata { get; init; }
}

public sealed class CfKvListResult
{
    public IReadOnlyList<CfKvKeyInfo> Keys { get; init; } = [];
    public bool ListComplete { get; init; }
    public string? Cursor { get; init; }
}

public sealed class CfKvValueWithMetadata
{
    public string? Value { get; init; }
    public JsonElement? Metadata { get; init; }
}

/// <summary>
/// Wraps a Cloudflare Workers KV namespace binding (<c>KVNamespace</c>).
/// </summary>
public sealed class CfKvNamespace : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfKvNamespace(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfKvNamespace(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public Task<string?> GetTextAsync(string key, int? cacheTtl = null)
        => CfInterop.KvGetTextAsync(NativeHandle, key, cacheTtl);

    public Task<byte[]?> GetBytesAsync(string key, int? cacheTtl = null)
        => CfInterop.KvGetBytesAsync(NativeHandle, key, cacheTtl);

    public async Task<T?> GetJsonAsync<T>(string key, JsonTypeInfo<T> jsonTypeInfo, int? cacheTtl = null)
    {
        var text = await GetTextAsync(key, cacheTtl).ConfigureAwait(false);
        return text is null ? default : JsonSerializer.Deserialize(text, jsonTypeInfo);
    }

    public Task<T?> GetJsonAsync<T>(string key, int? cacheTtl = null)
        => GetJsonAsync(key, CfJson.GetRequiredTypeInfo<T>(), cacheTtl);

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

    public Task PutAsync(string key, string value, CfKvPutOptions? options = null)
        => CfInterop.KvPutTextAsync(NativeHandle, key, value, options?.Expiration, options?.ExpirationTtl, options?.MetadataJson);

    public Task PutAsync(string key, byte[] value, CfKvPutOptions? options = null)
        => CfInterop.KvPutBytesAsync(NativeHandle, key, value, options?.Expiration, options?.ExpirationTtl, options?.MetadataJson);

    public Task PutJsonAsync<T>(string key, T value, JsonTypeInfo<T> jsonTypeInfo, CfKvPutOptions? options = null)
    {
        var json = JsonSerializer.Serialize(value, jsonTypeInfo);
        return PutAsync(key, json, options);
    }

    public Task PutJsonAsync<T>(string key, T value, CfKvPutOptions? options = null)
        => PutJsonAsync(key, value, CfJson.GetRequiredTypeInfo<T>(), options);

    public Task DeleteAsync(string key) => CfInterop.KvDeleteAsync(NativeHandle, key);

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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
