using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

public sealed class CfVectorizeQueryOptions
{
    public int? TopK { get; set; }
    public string? Namespace { get; set; }
    public bool? ReturnValues { get; set; }
    public string? ReturnMetadata { get; set; }
}

public sealed class CfVectorizeRecord
{
    public required string Id { get; init; }
    public required double[] Values { get; init; }
    public string? Namespace { get; init; }
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}

public sealed class CfVectorizeMatch
{
    public string Id { get; init; } = string.Empty;
    public double Score { get; init; }
    public double[]? Values { get; init; }
    public string? Namespace { get; init; }
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}

public sealed class CfVectorizeQueryResult
{
    public int Count { get; init; }
    public IReadOnlyList<CfVectorizeMatch> Matches { get; init; } = [];
}

public sealed class CfVectorizeMutationResult
{
    public string? MutationId { get; init; }
    public int Count { get; init; }
    public IReadOnlyList<string> Ids { get; init; } = [];
}

/// <summary>
/// Wraps a Cloudflare Vectorize index binding (<c>VectorizeIndex</c>) for semantic/vector similarity search.
/// </summary>
public sealed class CfVectorizeIndex : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfVectorizeIndex(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfVectorizeIndex(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public async Task<CfVectorizeQueryResult> QueryAsync(double[] vector, CfVectorizeQueryOptions? options = null)
    {
        var json = await QueryJsonAsync(vector, options).ConfigureAwait(false);
        return ParseQueryResult(json);
    }

    public async Task<CfVectorizeMutationResult> InsertAsync(IEnumerable<CfVectorizeRecord> vectors)
    {
        var json = await InsertJsonAsync(SerializeRecords(vectors)).ConfigureAwait(false);
        return ParseMutationResult(json);
    }

    public async Task<CfVectorizeMutationResult> UpsertAsync(IEnumerable<CfVectorizeRecord> vectors)
    {
        var json = await UpsertJsonAsync(SerializeRecords(vectors)).ConfigureAwait(false);
        return ParseMutationResult(json);
    }

    public async Task<IReadOnlyList<CfVectorizeRecord>> GetByIdsAsync(params string[] ids)
    {
        var json = await GetByIdsJsonAsync(ids).ConfigureAwait(false);
        return ParseRecords(json);
    }

    public async Task<CfVectorizeMutationResult> DeleteByIdsAsync(params string[] ids)
    {
        var json = await DeleteByIdsJsonAsync(ids).ConfigureAwait(false);
        return ParseMutationResult(json);
    }

    public Task<string> QueryJsonAsync(double[] vector, CfVectorizeQueryOptions? options = null)
    {
        string? optionsJson = null;
        if (options is not null && (options.TopK.HasValue || options.Namespace is not null || options.ReturnValues.HasValue || options.ReturnMetadata is not null))
        {
            optionsJson = SharpFlareJson.WriteObject(w =>
            {
                if (options.TopK.HasValue) w.WriteNumber("topK"u8, options.TopK.Value);
                if (options.Namespace is not null) w.WriteString("namespace"u8, options.Namespace);
                if (options.ReturnValues.HasValue) w.WriteBoolean("returnValues"u8, options.ReturnValues.Value);
                if (options.ReturnMetadata is not null) w.WriteString("returnMetadata"u8, options.ReturnMetadata);
            });
        }
        return CfInterop.VectorizeQueryJsonAsync(NativeHandle, vector, optionsJson);
    }

    public Task<string> InsertJsonAsync(string vectorsJson) => CfInterop.VectorizeInsertJsonAsync(NativeHandle, vectorsJson);

    public Task<string> UpsertJsonAsync(string vectorsJson) => CfInterop.VectorizeUpsertJsonAsync(NativeHandle, vectorsJson);

    public Task<string> GetByIdsJsonAsync(params string[] ids) => CfInterop.VectorizeGetByIdsJsonAsync(NativeHandle, ids);

    public Task<string> DeleteByIdsJsonAsync(params string[] ids) => CfInterop.VectorizeDeleteByIdsJsonAsync(NativeHandle, ids);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }

    private static string SerializeRecords(IEnumerable<CfVectorizeRecord> vectors)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var vec in vectors)
            {
                writer.WriteStartObject();
                writer.WriteString("id"u8, vec.Id);
                writer.WriteStartArray("values"u8);
                foreach (var v in vec.Values)
                {
                    writer.WriteNumberValue(v);
                }
                writer.WriteEndArray();
                if (vec.Namespace is not null)
                {
                    writer.WriteString("namespace"u8, vec.Namespace);
                }
                if (vec.Metadata is not null)
                {
                    writer.WriteStartObject("metadata"u8);
                    foreach (var kv in vec.Metadata)
                    {
                        writer.WriteString(kv.Key, kv.Value);
                    }
                    writer.WriteEndObject();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static CfVectorizeQueryResult ParseQueryResult(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var matches = new List<CfVectorizeMatch>();
        if (root.TryGetProperty("matches", out var matchesEl) && matchesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in matchesEl.EnumerateArray())
            {
                matches.Add(new CfVectorizeMatch
                {
                    Id = m.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() ?? string.Empty : string.Empty,
                    Score = m.TryGetProperty("score", out var sc) && sc.ValueKind == JsonValueKind.Number ? sc.GetDouble() : 0,
                    Namespace = m.TryGetProperty("namespace", out var ns) && ns.ValueKind == JsonValueKind.String ? ns.GetString() : null,
                    Values = ReadDoubleArray(m),
                    Metadata = ReadMetadataDictionary(m),
                });
            }
        }
        var count = root.TryGetProperty("count", out var c) && c.TryGetInt32(out var cv) ? cv : matches.Count;
        return new CfVectorizeQueryResult { Count = count, Matches = matches };
    }

    private static CfVectorizeMutationResult ParseMutationResult(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var ids = new List<string>();
        if (root.TryGetProperty("ids", out var idsEl) && idsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in idsEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { } id)
                {
                    ids.Add(id);
                }
            }
        }
        return new CfVectorizeMutationResult
        {
            MutationId = root.TryGetProperty("mutationId", out var mid) && mid.ValueKind == JsonValueKind.String ? mid.GetString() : null,
            Count = root.TryGetProperty("count", out var c) && c.TryGetInt32(out var cv) ? cv : ids.Count,
            Ids = ids,
        };
    }

    private static List<CfVectorizeRecord> ParseRecords(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<CfVectorizeRecord>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString() ?? string.Empty : string.Empty;
            list.Add(new CfVectorizeRecord
            {
                Id = id,
                Values = ReadDoubleArray(item) ?? [],
                Namespace = item.TryGetProperty("namespace", out var ns) && ns.ValueKind == JsonValueKind.String ? ns.GetString() : null,
                Metadata = ReadMetadataDictionary(item),
            });
        }
        return list;
    }

    private static double[]? ReadDoubleArray(JsonElement obj)
    {
        if (!obj.TryGetProperty("values", out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        var list = new List<double>();
        foreach (var v in arr.EnumerateArray())
        {
            if (v.ValueKind == JsonValueKind.Number) list.Add(v.GetDouble());
        }
        return [.. list];
    }

    private static Dictionary<string, string>? ReadMetadataDictionary(JsonElement obj)
    {
        if (!obj.TryGetProperty("metadata", out var meta) || meta.ValueKind != JsonValueKind.Object) return null;
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in meta.EnumerateObject())
        {
            dict[prop.Name] = prop.Value.ValueKind == JsonValueKind.String ? (prop.Value.GetString() ?? string.Empty) : prop.Value.GetRawText();
        }
        return dict;
    }
}
