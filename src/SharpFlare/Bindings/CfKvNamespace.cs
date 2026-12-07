using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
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
public sealed class CfKvNamespace
{
    public JSObject Handle { get; }

    internal CfKvNamespace(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public Task<string?> GetTextAsync(string key, int? cacheTtl = null)
        => CfInterop.KvGetTextAsync(Handle, key, cacheTtl);

    public Task<byte[]?> GetBytesAsync(string key, int? cacheTtl = null)
        => CfInterop.KvGetBytesAsync(Handle, key, cacheTtl);

    public async Task<T?> GetJsonAsync<T>(string key, JsonTypeInfo<T> jsonTypeInfo, int? cacheTtl = null)
    {
        var text = await GetTextAsync(key, cacheTtl);
        return text is null ? default : JsonSerializer.Deserialize(text, jsonTypeInfo);
    }

    public async Task<CfKvValueWithMetadata> GetWithMetadataAsync(string key, int? cacheTtl = null)
    {
        var json = await CfInterop.KvGetWithMetadataJsonAsync(Handle, key, cacheTtl);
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
        => CfInterop.KvPutTextAsync(Handle, key, value, options?.Expiration, options?.ExpirationTtl, options?.MetadataJson);

    public Task PutAsync(string key, byte[] value, CfKvPutOptions? options = null)
        => CfInterop.KvPutBytesAsync(Handle, key, value, options?.Expiration, options?.ExpirationTtl, options?.MetadataJson);

    public Task PutJsonAsync<T>(string key, T value, JsonTypeInfo<T> jsonTypeInfo, CfKvPutOptions? options = null)
    {
        var json = JsonSerializer.Serialize(value, jsonTypeInfo);
        return PutAsync(key, json, options);
    }

    public Task DeleteAsync(string key) => CfInterop.KvDeleteAsync(Handle, key);

    public async Task<CfKvListResult> ListAsync(string? prefix = null, int? limit = null, string? cursor = null)
    {
        var json = await CfInterop.KvListJsonAsync(Handle, prefix, limit, cursor);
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
}
