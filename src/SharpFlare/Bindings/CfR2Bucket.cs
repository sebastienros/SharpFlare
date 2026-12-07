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

public sealed class CfR2ObjectInfo
{
    public string Key { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public long Size { get; init; }
    public string ETag { get; init; } = string.Empty;
    public string HttpETag { get; init; } = string.Empty;
    public DateTimeOffset? Uploaded { get; init; }
    public string? ContentType { get; init; }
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
            CustomMetadata = customMeta ?? new Dictionary<string, string>(),
        };
    }
}

public sealed class CfR2Object
{
    public JSObject Handle { get; }
    public CfR2ObjectInfo Info { get; }

    internal CfR2Object(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
        var metaJson = CfInterop.R2ObjectMetadataJson(handle);
        Info = CfR2ObjectInfo.FromJson(metaJson);
    }

    public string Key => Info.Key;
    public long Size => Info.Size;
    public string ETag => Info.ETag;
    public string? ContentType => Info.ContentType;
    public IReadOnlyDictionary<string, string> CustomMetadata => Info.CustomMetadata;

    public Task<string> TextAsync() => CfInterop.R2ObjectTextAsync(Handle);

    public Task<byte[]> BytesAsync() => CfInterop.R2ObjectBytesAsync(Handle);

    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var text = await TextAsync();
        return JsonSerializer.Deserialize(text, jsonTypeInfo);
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
public sealed class CfR2Bucket
{
    public JSObject Handle { get; }

    internal CfR2Bucket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public async Task<CfR2Object?> GetAsync(string key)
    {
        var obj = await CfInterop.R2GetAsync(Handle, key);
        return obj is null ? null : new CfR2Object(obj);
    }

    public async Task<CfR2ObjectInfo?> HeadAsync(string key)
    {
        var obj = await CfInterop.R2HeadAsync(Handle, key);
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    public async Task<CfR2ObjectInfo?> PutAsync(string key, string value, CfR2PutOptions? options = null)
    {
        var obj = await CfInterop.R2PutTextAsync(Handle, key, value, SerializeOptions(options));
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    public async Task<CfR2ObjectInfo?> PutAsync(string key, byte[] value, CfR2PutOptions? options = null)
    {
        var obj = await CfInterop.R2PutBytesAsync(Handle, key, value, SerializeOptions(options));
        if (obj is null) return null;
        return CfR2ObjectInfo.FromJson(CfInterop.R2ObjectMetadataJson(obj));
    }

    public Task DeleteAsync(params string[] keys)
        => CfInterop.R2DeleteAsync(Handle, keys);

    public async Task<CfR2ListResult> ListAsync(string? prefix = null, int? limit = null, string? cursor = null, string? delimiter = null)
    {
        var json = await CfInterop.R2ListJsonAsync(Handle, prefix, limit, cursor, delimiter);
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

    private static string? SerializeOptions(CfR2PutOptions? options)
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
}
