using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharpFlare.Internal;

internal sealed class KvWithMetadataDto
{
    [JsonPropertyName("value")]
    public string? Value { get; set; }

    [JsonPropertyName("metadata")]
    public JsonElement? Metadata { get; set; }
}

internal sealed class KvListKeyDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("expiration")]
    public long? Expiration { get; set; }

    [JsonPropertyName("metadata")]
    public JsonElement? Metadata { get; set; }
}

internal sealed class KvListResultDto
{
    [JsonPropertyName("keys")]
    public List<KvListKeyDto> Keys { get; set; } = [];

    [JsonPropertyName("list_complete")]
    public bool ListComplete { get; set; }

    [JsonPropertyName("cursor")]
    public string? Cursor { get; set; }
}

internal sealed class R2ObjectMetaDto
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("etag")]
    public string ETag { get; set; } = string.Empty;

    [JsonPropertyName("httpEtag")]
    public string HttpETag { get; set; } = string.Empty;

    [JsonPropertyName("uploaded")]
    public string? Uploaded { get; set; }

    [JsonPropertyName("contentType")]
    public string? ContentType { get; set; }

    [JsonPropertyName("customMetadata")]
    public Dictionary<string, string>? CustomMetadata { get; set; }
}

internal sealed class R2ListResultDto
{
    [JsonPropertyName("objects")]
    public List<R2ObjectMetaDto> Objects { get; set; } = [];

    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }

    [JsonPropertyName("cursor")]
    public string? Cursor { get; set; }

    [JsonPropertyName("delimitedPrefixes")]
    public List<string> DelimitedPrefixes { get; set; } = [];
}

internal sealed class R2PutOptionsDto
{
    [JsonPropertyName("contentType")]
    public string? ContentType { get; set; }

    [JsonPropertyName("cacheControl")]
    public string? CacheControl { get; set; }

    [JsonPropertyName("contentDisposition")]
    public string? ContentDisposition { get; set; }

    [JsonPropertyName("contentEncoding")]
    public string? ContentEncoding { get; set; }

    [JsonPropertyName("contentLanguage")]
    public string? ContentLanguage { get; set; }

    [JsonPropertyName("customMetadata")]
    public Dictionary<string, string>? CustomMetadata { get; set; }
}

internal sealed class D1MetaDto
{
    [JsonPropertyName("duration")]
    public double Duration { get; set; }

    [JsonPropertyName("size_after")]
    public long SizeAfter { get; set; }

    [JsonPropertyName("rows_read")]
    public long RowsRead { get; set; }

    [JsonPropertyName("rows_written")]
    public long RowsWritten { get; set; }

    [JsonPropertyName("last_row_id")]
    public long LastRowId { get; set; }

    [JsonPropertyName("changed_db")]
    public bool ChangedDb { get; set; }

    [JsonPropertyName("changes")]
    public long Changes { get; set; }
}

internal sealed class D1ResultDto
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("meta")]
    public D1MetaDto? Meta { get; set; }

    [JsonPropertyName("results")]
    public List<JsonElement>? Results { get; set; }
}

internal sealed class D1ExecResultDto
{
    [JsonPropertyName("count")]
    public int Count { get; set; }

    [JsonPropertyName("duration")]
    public double Duration { get; set; }
}

internal sealed class QueueMessageMetaDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("timestampMs")]
    public double TimestampMs { get; set; }

    [JsonPropertyName("attempts")]
    public int Attempts { get; set; }
}

internal sealed class QueueBatchItemDto
{
    [JsonPropertyName("body")]
    public JsonElement Body { get; set; }

    [JsonPropertyName("contentType")]
    public string ContentType { get; set; } = "json";

    [JsonPropertyName("delaySeconds")]
    public int? DelaySeconds { get; set; }
}

internal sealed class HyperdriveInfoDto
{
    [JsonPropertyName("connectionString")]
    public string ConnectionString { get; set; } = string.Empty;

    [JsonPropertyName("host")]
    public string Host { get; set; } = string.Empty;

    [JsonPropertyName("port")]
    public int Port { get; set; }

    [JsonPropertyName("user")]
    public string User { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;

    [JsonPropertyName("database")]
    public string Database { get; set; } = string.Empty;
}

internal sealed class CfRequestPropertiesDto
{
    [JsonPropertyName("asn")]
    public long? Asn { get; set; }

    [JsonPropertyName("asOrganization")]
    public string? AsOrganization { get; set; }

    [JsonPropertyName("colo")]
    public string? Colo { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("city")]
    public string? City { get; set; }

    [JsonPropertyName("continent")]
    public string? Continent { get; set; }

    [JsonPropertyName("latitude")]
    public string? Latitude { get; set; }

    [JsonPropertyName("longitude")]
    public string? Longitude { get; set; }

    [JsonPropertyName("postalCode")]
    public string? PostalCode { get; set; }

    [JsonPropertyName("region")]
    public string? Region { get; set; }

    [JsonPropertyName("regionCode")]
    public string? RegionCode { get; set; }

    [JsonPropertyName("timezone")]
    public string? Timezone { get; set; }

    [JsonPropertyName("httpProtocol")]
    public string? HttpProtocol { get; set; }

    [JsonPropertyName("tlsVersion")]
    public string? TlsVersion { get; set; }

    [JsonPropertyName("tlsCipher")]
    public string? TlsCipher { get; set; }
}

internal sealed class TailItemDto
{
    [JsonPropertyName("scriptName")]
    public string? ScriptName { get; set; }

    [JsonPropertyName("outcome")]
    public string? Outcome { get; set; }

    [JsonPropertyName("eventTimestamp")]
    public double? EventTimestamp { get; set; }

    [JsonPropertyName("logsJson")]
    public string? LogsJson { get; set; }

    [JsonPropertyName("exceptionsJson")]
    public string? ExceptionsJson { get; set; }
}

internal sealed class FetchCfOptionsDto
{
    [JsonPropertyName("cacheTtl")]
    public int? CacheTtl { get; set; }

    [JsonPropertyName("cacheEverything")]
    public bool? CacheEverything { get; set; }

    [JsonPropertyName("cacheKey")]
    public string? CacheKey { get; set; }
}

internal sealed class VectorizeQueryOptionsDto
{
    [JsonPropertyName("topK")]
    public int? TopK { get; set; }

    [JsonPropertyName("namespace")]
    public string? Namespace { get; set; }

    [JsonPropertyName("returnValues")]
    public bool? ReturnValues { get; set; }

    [JsonPropertyName("returnMetadata")]
    public string? ReturnMetadata { get; set; }
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(string[][]))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
[JsonSerializable(typeof(KvWithMetadataDto))]
[JsonSerializable(typeof(KvListResultDto))]
[JsonSerializable(typeof(R2ObjectMetaDto))]
[JsonSerializable(typeof(R2ListResultDto))]
[JsonSerializable(typeof(R2PutOptionsDto))]
[JsonSerializable(typeof(D1ResultDto))]
[JsonSerializable(typeof(List<D1ResultDto>))]
[JsonSerializable(typeof(D1ExecResultDto))]
[JsonSerializable(typeof(QueueMessageMetaDto))]
[JsonSerializable(typeof(List<QueueBatchItemDto>))]
[JsonSerializable(typeof(HyperdriveInfoDto))]
[JsonSerializable(typeof(CfRequestPropertiesDto))]
[JsonSerializable(typeof(List<TailItemDto>))]
[JsonSerializable(typeof(FetchCfOptionsDto))]
[JsonSerializable(typeof(VectorizeQueryOptionsDto))]
internal partial class SharpFlareJsonContext : JsonSerializerContext;
