using System.Runtime.InteropServices.JavaScript;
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

    internal static CfR2ObjectInfo FromDto(R2ObjectMetaDto dto) => new()
    {
        Key = dto.Key,
        Version = dto.Version,
        Size = dto.Size,
        ETag = dto.ETag,
        HttpETag = dto.HttpETag,
        Uploaded = dto.Uploaded is not null && DateTimeOffset.TryParse(dto.Uploaded, out var dt) ? dt : null,
        ContentType = dto.ContentType,
        CustomMetadata = dto.CustomMetadata ?? new Dictionary<string, string>(),
    };
}

public sealed class CfR2Object
{
    public JSObject Handle { get; }
    public CfR2ObjectInfo Info { get; }

    internal CfR2Object(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
        var metaJson = CfInterop.R2ObjectMetadataJson(handle);
        var dto = JsonSerializer.Deserialize(metaJson, SharpFlareJsonContext.Default.R2ObjectMetaDto)
            ?? new R2ObjectMetaDto();
        Info = CfR2ObjectInfo.FromDto(dto);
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
        var metaJson = CfInterop.R2ObjectMetadataJson(obj);
        var dto = JsonSerializer.Deserialize(metaJson, SharpFlareJsonContext.Default.R2ObjectMetaDto);
        return dto is null ? null : CfR2ObjectInfo.FromDto(dto);
    }

    public async Task<CfR2ObjectInfo?> PutAsync(string key, string value, CfR2PutOptions? options = null)
    {
        var obj = await CfInterop.R2PutTextAsync(Handle, key, value, SerializeOptions(options));
        if (obj is null) return null;
        var metaJson = CfInterop.R2ObjectMetadataJson(obj);
        var dto = JsonSerializer.Deserialize(metaJson, SharpFlareJsonContext.Default.R2ObjectMetaDto);
        return dto is null ? null : CfR2ObjectInfo.FromDto(dto);
    }

    public async Task<CfR2ObjectInfo?> PutAsync(string key, byte[] value, CfR2PutOptions? options = null)
    {
        var obj = await CfInterop.R2PutBytesAsync(Handle, key, value, SerializeOptions(options));
        if (obj is null) return null;
        var metaJson = CfInterop.R2ObjectMetadataJson(obj);
        var dto = JsonSerializer.Deserialize(metaJson, SharpFlareJsonContext.Default.R2ObjectMetaDto);
        return dto is null ? null : CfR2ObjectInfo.FromDto(dto);
    }

    public Task DeleteAsync(params string[] keys)
        => CfInterop.R2DeleteAsync(Handle, keys);

    public async Task<CfR2ListResult> ListAsync(string? prefix = null, int? limit = null, string? cursor = null, string? delimiter = null)
    {
        var json = await CfInterop.R2ListJsonAsync(Handle, prefix, limit, cursor, delimiter);
        var dto = JsonSerializer.Deserialize(json, SharpFlareJsonContext.Default.R2ListResultDto);
        if (dto is null) return new CfR2ListResult();

        var objects = new List<CfR2ObjectInfo>(dto.Objects.Count);
        foreach (var item in dto.Objects)
        {
            objects.Add(CfR2ObjectInfo.FromDto(item));
        }

        return new CfR2ListResult
        {
            Objects = objects,
            Truncated = dto.Truncated,
            Cursor = dto.Cursor,
            DelimitedPrefixes = dto.DelimitedPrefixes,
        };
    }

    private static string? SerializeOptions(CfR2PutOptions? options)
    {
        if (options is null) return null;
        var dto = new R2PutOptionsDto
        {
            ContentType = options.ContentType,
            CacheControl = options.CacheControl,
            ContentDisposition = options.ContentDisposition,
            ContentEncoding = options.ContentEncoding,
            ContentLanguage = options.ContentLanguage,
            CustomMetadata = options.CustomMetadata,
        };
        return JsonSerializer.Serialize(dto, SharpFlareJsonContext.Default.R2PutOptionsDto);
    }
}
