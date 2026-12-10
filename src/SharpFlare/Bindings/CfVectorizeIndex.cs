using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Options controlling a Cloudflare Vectorize similarity query (<c>VectorizeQueryOptions</c>).
/// </summary>
public sealed class CfVectorizeQueryOptions
{
    /// <summary>
    /// Gets or sets the number of nearest vector matches to return (<c>topK</c>).
    /// </summary>
    /// <remarks>
    /// Defaults to <c>5</c> in Vectorize. Supports up to <c>100</c> on Vectorize V2 indexes, or up to
    /// <c>50</c> when <see cref="ReturnValues"/> is <see langword="true"/> or <see cref="ReturnMetadata"/>
    /// is <c>"all"</c> (legacy Vectorize V1 indexes limit <c>topK</c> to <c>20</c>).
    /// </remarks>
    public int? TopK { get; set; }

    /// <summary>
    /// Gets or sets an optional partition key (<c>namespace</c>) restricting the query to vectors
    /// stored within that isolated segment of the index.
    /// </summary>
    public string? Namespace { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to include the stored vector embedding values in each
    /// returned match (<c>returnValues</c>). Defaults to <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// When set to <see langword="true"/>, <see cref="TopK"/> is limited to a maximum of <c>50</c>.
    /// </remarks>
    public bool? ReturnValues { get; set; }

    /// <summary>
    /// Gets or sets how vector metadata is returned for query matches (<c>returnMetadata</c>).
    /// </summary>
    /// <remarks>
    /// Supported values in Vectorize V2 are:
    /// <list type="bullet">
    /// <item><description><c>"none"</c> (default) — Do not fetch metadata.</description></item>
    /// <item><description><c>"indexed"</c> — Fetch only indexed metadata fields with no latency overhead (long text fields may be truncated).</description></item>
    /// <item><description><c>"all"</c> — Fetch all metadata associated with each matched vector (queries may run slower and <see cref="TopK"/> is limited to <c>50</c>).</description></item>
    /// </list>
    /// </remarks>
    public string? ReturnMetadata { get; set; }
}

/// <summary>
/// Represents a vector embedding record (<c>VectorizeVector</c>) stored in or retrieved from a
/// Cloudflare Vectorize index.
/// </summary>
public sealed class CfVectorizeRecord
{
    /// <summary>
    /// Gets the unique string identifying the vector in the index (<c>id</c>).
    /// Typically maps back to the ID of the document, object, or database record from which the
    /// embedding was generated.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the dense numeric array representing the vector embedding (<c>values</c>).
    /// The length of this array must match the dimensions configured on the Vectorize index.
    /// </summary>
    public required double[] Values { get; init; }

    /// <summary>
    /// Gets an optional partition key within the index (<c>namespace</c>).
    /// Operations are scoped per namespace to create isolated segments within a larger index.
    /// </summary>
    public string? Namespace { get; init; }

    /// <summary>
    /// Gets an optional set of key-value pairs (<c>metadata</c>) storing additional attributes
    /// alongside the vector.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}

/// <summary>
/// Represents a single vector match (<c>VectorizeMatch</c>) returned by a Vectorize similarity query.
/// </summary>
public sealed class CfVectorizeMatch
{
    /// <summary>
    /// Gets the unique identifier (<c>id</c>) of the matched vector.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Gets the similarity or distance score (<c>score</c>) computed between the query vector and this
    /// match according to the index's configured distance metric.
    /// </summary>
    public double Score { get; init; }

    /// <summary>
    /// Gets the matched vector's embedding values (<c>values</c>), or <see langword="null"/> unless
    /// <see cref="CfVectorizeQueryOptions.ReturnValues"/> was set to <see langword="true"/>.
    /// </summary>
    public double[]? Values { get; init; }

    /// <summary>
    /// Gets the partition namespace (<c>namespace</c>) of the matched vector, if set.
    /// </summary>
    public string? Namespace { get; init; }

    /// <summary>
    /// Gets the metadata key-value pairs (<c>metadata</c>) associated with the matched vector,
    /// populated according to <see cref="CfVectorizeQueryOptions.ReturnMetadata"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}

/// <summary>
/// Represents the result of a Cloudflare Vectorize similarity query (<c>VectorizeMatches</c>).
/// </summary>
public sealed class CfVectorizeQueryResult
{
    /// <summary>
    /// Gets the number of matching vectors returned (<c>count</c>).
    /// </summary>
    public int Count { get; init; }

    /// <summary>
    /// Gets the closest matching vectors (<c>matches</c>) ordered by the index's configured distance metric.
    /// </summary>
    public IReadOnlyList<CfVectorizeMatch> Matches { get; init; } = [];
}

/// <summary>
/// Represents the result of an asynchronous Cloudflare Vectorize mutation (<c>insert</c>,
/// <c>upsert</c>, or <c>deleteByIds</c>).
/// </summary>
public sealed class CfVectorizeMutationResult
{
    /// <summary>
    /// Gets the unique mutation identifier (<c>mutationId</c>) returned by Vectorize V2 for the
    /// asynchronous operation, or <see langword="null"/> if not provided.
    /// </summary>
    /// <remarks>
    /// Vectorize inserts, upserts, and deletes are asynchronous and typically take a few seconds
    /// before changes are reflected in queries.
    /// </remarks>
    public string? MutationId { get; init; }

    /// <summary>
    /// Gets the number of vector IDs affected (<c>count</c>), when reported by the index response
    /// (or the count of <see cref="Ids"/>).
    /// </summary>
    public int Count { get; init; }

    /// <summary>
    /// Gets the list of affected vector IDs (<c>ids</c>) returned by the index, if present.
    /// </summary>
    public IReadOnlyList<string> Ids { get; init; } = [];
}

/// <summary>
/// Wraps a Cloudflare Vectorize index binding (<c>VectorizeIndex</c>) for semantic and vector
/// similarity search.
/// </summary>
/// <remarks>
/// Obtain an instance via <see cref="CfEnv.GetVectorize"/>. Vectorize mutations
/// (<see cref="InsertAsync"/>, <see cref="UpsertAsync"/>, and <see cref="DeleteByIdsAsync"/>) are
/// asynchronous and return a mutation identifier; changes typically become queryable within a few seconds.
/// </remarks>
public sealed class CfVectorizeIndex : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>VectorizeIndex</c> binding handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfVectorizeIndex(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>VectorizeIndex</c> binding handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly (<c>NETWASM</c>) runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfVectorizeIndex(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Queries the index with the provided embedding vector (<c>index.query(vector, options)</c>),
    /// returning the closest matching vectors based on the index's configured distance metric.
    /// </summary>
    /// <param name="vector">
    /// The query vector embedding. Its length must match the dimensions configured on the index.
    /// </param>
    /// <param name="options">
    /// Optional <see cref="CfVectorizeQueryOptions"/> controlling <c>topK</c>, <c>namespace</c>,
    /// <c>returnValues</c>, and <c>returnMetadata</c>.
    /// </param>
    /// <returns>
    /// A task that resolves to a <see cref="CfVectorizeQueryResult"/> containing the closest matches
    /// and their similarity scores.
    /// </returns>
    public async Task<CfVectorizeQueryResult> QueryAsync(double[] vector, CfVectorizeQueryOptions? options = null)
    {
        var json = await QueryJsonAsync(vector, options).ConfigureAwait(false);
        return ParseQueryResult(json);
    }

    /// <summary>
    /// Asynchronously inserts new vectors into the index (<c>index.insert(vectors)</c>).
    /// </summary>
    /// <param name="vectors">The sequence of <see cref="CfVectorizeRecord"/> items to insert.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfVectorizeMutationResult"/> containing the mutation identifier.
    /// </returns>
    /// <remarks>
    /// If vectors with the same ID already exist in the index, only vectors with new IDs are inserted.
    /// Use <see cref="UpsertAsync"/> to overwrite existing vectors. Inserted vectors typically take a
    /// few seconds to become available for querying.
    /// </remarks>
    public async Task<CfVectorizeMutationResult> InsertAsync(IEnumerable<CfVectorizeRecord> vectors)
    {
        var json = await InsertJsonAsync(SerializeRecords(vectors)).ConfigureAwait(false);
        return ParseMutationResult(json);
    }

    /// <summary>
    /// Asynchronously inserts new vectors into the index or overwrites existing vectors with matching
    /// IDs (<c>index.upsert(vectors)</c>).
    /// </summary>
    /// <param name="vectors">The sequence of <see cref="CfVectorizeRecord"/> items to upsert.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfVectorizeMutationResult"/> containing the mutation identifier.
    /// </returns>
    /// <remarks>
    /// Upserting does not merge values or metadata with an existing vector: the upserted vector replaces
    /// the existing vector in full. Upserted vectors typically take a few seconds to become available
    /// for querying.
    /// </remarks>
    public async Task<CfVectorizeMutationResult> UpsertAsync(IEnumerable<CfVectorizeRecord> vectors)
    {
        var json = await UpsertJsonAsync(SerializeRecords(vectors)).ConfigureAwait(false);
        return ParseMutationResult(json);
    }

    /// <summary>
    /// Retrieves the specified vectors from the index by their unique IDs (<c>index.getByIds(ids)</c>),
    /// including their values and metadata.
    /// </summary>
    /// <param name="ids">The vector IDs to retrieve.</param>
    /// <returns>
    /// A task that resolves to the list of found <see cref="CfVectorizeRecord"/> entries.
    /// </returns>
    public async Task<IReadOnlyList<CfVectorizeRecord>> GetByIdsAsync(params string[] ids)
    {
        var json = await GetByIdsJsonAsync(ids).ConfigureAwait(false);
        return ParseRecords(json);
    }

    /// <summary>
    /// Asynchronously deletes the specified vectors from the index by their IDs (<c>index.deleteByIds(ids)</c>).
    /// </summary>
    /// <param name="ids">The vector IDs to delete from the index.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfVectorizeMutationResult"/> containing the mutation identifier.
    /// </returns>
    /// <remarks>
    /// Vectorize deletes are asynchronous and typically take a few seconds before the deleted vectors
    /// are no longer returned by queries.
    /// </remarks>
    public async Task<CfVectorizeMutationResult> DeleteByIdsAsync(params string[] ids)
    {
        var json = await DeleteByIdsJsonAsync(ids).ConfigureAwait(false);
        return ParseMutationResult(json);
    }

    /// <summary>
    /// Queries the index with the provided embedding vector (<c>index.query(vector, options)</c>) and
    /// returns the raw JSON response string.
    /// </summary>
    /// <param name="vector">
    /// The query vector embedding. Its length must match the dimensions configured on the index.
    /// </param>
    /// <param name="options">
    /// Optional <see cref="CfVectorizeQueryOptions"/> controlling <c>topK</c>, <c>namespace</c>,
    /// <c>returnValues</c>, and <c>returnMetadata</c>.
    /// </param>
    /// <returns>A task that resolves to the JSON-serialized <c>VectorizeMatches</c> object.</returns>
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

    /// <summary>
    /// Asynchronously inserts vectors supplied as a raw JSON array (<c>index.insert(vectors)</c>) and
    /// returns the raw JSON mutation response.
    /// </summary>
    /// <param name="vectorsJson">A JSON array of <c>VectorizeVector</c> objects to insert.</param>
    /// <returns>A task that resolves to the JSON-serialized mutation response.</returns>
    public Task<string> InsertJsonAsync(string vectorsJson) => CfInterop.VectorizeInsertJsonAsync(NativeHandle, vectorsJson);

    /// <summary>
    /// Asynchronously upserts vectors supplied as a raw JSON array (<c>index.upsert(vectors)</c>) and
    /// returns the raw JSON mutation response.
    /// </summary>
    /// <param name="vectorsJson">A JSON array of <c>VectorizeVector</c> objects to upsert.</param>
    /// <returns>A task that resolves to the JSON-serialized mutation response.</returns>
    public Task<string> UpsertJsonAsync(string vectorsJson) => CfInterop.VectorizeUpsertJsonAsync(NativeHandle, vectorsJson);

    /// <summary>
    /// Retrieves the specified vectors by their IDs (<c>index.getByIds(ids)</c>) and returns the raw
    /// JSON array response string.
    /// </summary>
    /// <param name="ids">The vector IDs to retrieve.</param>
    /// <returns>A task that resolves to the JSON-serialized array of <c>VectorizeVector</c> objects.</returns>
    public Task<string> GetByIdsJsonAsync(params string[] ids) => CfInterop.VectorizeGetByIdsJsonAsync(NativeHandle, ids);

    /// <summary>
    /// Asynchronously deletes the specified vectors by their IDs (<c>index.deleteByIds(ids)</c>) and
    /// returns the raw JSON mutation response.
    /// </summary>
    /// <param name="ids">The vector IDs to delete from the index.</param>
    /// <returns>A task that resolves to the JSON-serialized mutation response.</returns>
    public Task<string> DeleteByIdsJsonAsync(params string[] ids) => CfInterop.VectorizeDeleteByIdsJsonAsync(NativeHandle, ids);

    /// <summary>
    /// Releases the underlying JavaScript <c>VectorizeIndex</c> binding handle.
    /// </summary>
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
