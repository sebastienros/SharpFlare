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
        var dto = JsonSerializer.Deserialize(json, SharpFlareJsonContext.Default.KvWithMetadataDto);
        return new CfKvValueWithMetadata
        {
            Value = dto?.Value,
            Metadata = dto?.Metadata,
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
        var dto = JsonSerializer.Deserialize(json, SharpFlareJsonContext.Default.KvListResultDto);
        if (dto is null)
        {
            return new CfKvListResult { ListComplete = true };
        }

        var keys = new List<CfKvKeyInfo>(dto.Keys.Count);
        foreach (var k in dto.Keys)
        {
            keys.Add(new CfKvKeyInfo
            {
                Name = k.Name,
                Expiration = k.Expiration,
                Metadata = k.Metadata,
            });
        }

        return new CfKvListResult
        {
            Keys = keys,
            ListComplete = dto.ListComplete,
            Cursor = dto.Cursor,
        };
    }
}
