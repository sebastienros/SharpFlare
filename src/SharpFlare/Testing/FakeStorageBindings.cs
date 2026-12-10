#if !NETWASM
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharpFlare.Bindings;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Testing;

/// <summary>
/// In-memory test double for Cloudflare Workers KV (<c>KVNamespace</c> / <see cref="CfKvNamespace"/>).
/// </summary>
/// <remarks>
/// Simulates <see cref="CfKvNamespace.GetTextAsync"/>, <see cref="CfKvNamespace.GetBytesAsync"/>,
/// <see cref="CfKvNamespace.GetWithMetadataAsync"/>, <see cref="CfKvNamespace.PutAsync(string, string, CfKvPutOptions)"/>,
/// <see cref="CfKvNamespace.DeleteAsync"/>, and cursor-paginated <see cref="CfKvNamespace.ListAsync"/> in desktop .NET unit tests.
/// Direct test helpers (<see cref="PutText"/>, <see cref="PutBytes"/>, <see cref="GetTextAsync"/>, <see cref="GetBytesAsync"/>,
/// <see cref="Delete"/>, <see cref="ContainsKey"/>, and <see cref="Count"/>) allow seeding state and asserting outcomes without going through the binding wrapper.
/// </remarks>
public sealed class FakeCfKvNamespace
{
    private sealed record Entry(byte[] Bytes, string? Text, bool IsText, long? Expiration, string? MetadataJson);
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the number of keys currently stored in this in-memory KV namespace.
    /// </summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Determines whether the specified <paramref name="key"/> exists in this in-memory KV namespace.
    /// </summary>
    /// <param name="key">The KV key name to check.</param>
    /// <returns><see langword="true"/> if <paramref name="key"/> is present; otherwise, <see langword="false"/>.</returns>
    public bool ContainsKey(string key) => _entries.ContainsKey(key);

    /// <summary>
    /// Retrieves the UTF-8 text value stored under <paramref name="key"/>, mirroring <see cref="CfKvNamespace.GetTextAsync"/> (<c>kv.get(key, "text")</c>).
    /// </summary>
    /// <param name="key">The KV key name to look up.</param>
    /// <returns>The stored string value (decoded as UTF-8 if written as bytes), or <see langword="null"/> if <paramref name="key"/> does not exist.</returns>
    public Task<string?> GetTextAsync(string key)
    {
        if (!_entries.TryGetValue(key, out var e)) return Task.FromResult<string?>(null);
        return Task.FromResult<string?>(e.IsText ? e.Text : Encoding.UTF8.GetString(e.Bytes));
    }

    /// <summary>
    /// Retrieves the raw byte array stored under <paramref name="key"/>, mirroring <see cref="CfKvNamespace.GetBytesAsync"/> (<c>kv.get(key, "arrayBuffer")</c>).
    /// </summary>
    /// <param name="key">The KV key name to look up.</param>
    /// <returns>The stored byte array, or <see langword="null"/> if <paramref name="key"/> does not exist.</returns>
    public Task<byte[]?> GetBytesAsync(string key)
        => Task.FromResult(_entries.TryGetValue(key, out var e) ? e.Bytes : null);

    internal string GetWithMetadataJson(string key)
    {
        if (!_entries.TryGetValue(key, out var e))
        {
            return "{\"value\":null,\"metadata\":null}";
        }
        var val = e.IsText ? e.Text : Encoding.UTF8.GetString(e.Bytes);
        return $"{{\"value\":{SharpFlareJson.WriteString(val ?? string.Empty)},\"metadata\":{e.MetadataJson ?? "null"}}}";
    }

    /// <summary>
    /// Stores or overwrites a UTF-8 text value under <paramref name="key"/> with optional expiration and JSON metadata.
    /// </summary>
    /// <param name="key">The KV key name.</param>
    /// <param name="value">The text value to store.</param>
    /// <param name="expiration">Optional absolute expiration timestamp in Unix epoch seconds (takes precedence over <paramref name="expirationTtl"/>).</param>
    /// <param name="expirationTtl">Optional relative time-to-live in seconds from <see cref="DateTimeOffset.UtcNow"/>.</param>
    /// <param name="metadataJson">Optional raw JSON string stored as the key's Workers KV metadata.</param>
    public void PutText(string key, string value, int? expiration = null, int? expirationTtl = null, string? metadataJson = null)
    {
        long? exp = expiration.HasValue
            ? expiration.Value
            : (expirationTtl.HasValue ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + expirationTtl.Value : null);
        _entries[key] = new Entry(Encoding.UTF8.GetBytes(value), value, true, exp, metadataJson);
    }

    /// <summary>
    /// Stores or overwrites a raw binary value under <paramref name="key"/> with optional expiration and JSON metadata.
    /// </summary>
    /// <param name="key">The KV key name.</param>
    /// <param name="value">The binary payload to store.</param>
    /// <param name="expiration">Optional absolute expiration timestamp in Unix epoch seconds (takes precedence over <paramref name="expirationTtl"/>).</param>
    /// <param name="expirationTtl">Optional relative time-to-live in seconds from <see cref="DateTimeOffset.UtcNow"/>.</param>
    /// <param name="metadataJson">Optional raw JSON string stored as the key's Workers KV metadata.</param>
    public void PutBytes(string key, byte[] value, int? expiration = null, int? expirationTtl = null, string? metadataJson = null)
    {
        long? exp = expiration.HasValue
            ? expiration.Value
            : (expirationTtl.HasValue ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + expirationTtl.Value : null);
        _entries[key] = new Entry(value, null, false, exp, metadataJson);
    }

    /// <summary>
    /// Removes <paramref name="key"/> from the in-memory KV namespace if present, mirroring <see cref="CfKvNamespace.DeleteAsync"/> (<c>kv.delete(key)</c>).
    /// </summary>
    /// <param name="key">The KV key name to delete.</param>
    public void Delete(string key) => _entries.TryRemove(key, out _);

    internal string ListJson(string? prefix, int? limit, string? cursor)
    {
        var all = _entries
            .Where(kv => prefix is null || kv.Key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .ToList();

        var offset = int.TryParse(cursor, out var c) && c >= 0 ? c : 0;
        var pageSize = limit ?? 1000;
        var page = all.Skip(offset).Take(pageSize).ToList();
        var complete = offset + page.Count >= all.Count;

        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            w.WriteStartArray("keys"u8);
            foreach (var kv in page)
            {
                w.WriteStartObject();
                w.WriteString("name"u8, kv.Key);
                if (kv.Value.Expiration.HasValue) w.WriteNumber("expiration"u8, kv.Value.Expiration.Value);
                else w.WriteNull("expiration"u8);
                if (kv.Value.MetadataJson is not null)
                {
                    w.WritePropertyName("metadata"u8);
                    w.WriteRawValue(kv.Value.MetadataJson);
                }
                else
                {
                    w.WriteNull("metadata"u8);
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteBoolean("list_complete"u8, complete);
            if (!complete) w.WriteString("cursor"u8, (offset + page.Count).ToString());
            else w.WriteNull("cursor"u8);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    /// <summary>
    /// Creates a <see cref="CfKvNamespace"/> runtime wrapper backed by this in-memory KV store.
    /// </summary>
    /// <returns>A <see cref="CfKvNamespace"/> backed by this <see cref="FakeCfKvNamespace"/>.</returns>
    public CfKvNamespace Build() => new(new DesktopJsHandle(this));
}

/// <summary>
/// In-memory test double for Cloudflare R2 Object Storage (<c>R2Bucket</c> / <see cref="CfR2Bucket"/>).
/// </summary>
/// <remarks>
/// Simulates <see cref="CfR2Bucket.GetAsync"/>, <see cref="CfR2Bucket.HeadAsync"/>,
/// <see cref="CfR2Bucket.PutAsync(string, byte[], CfR2PutOptions)"/>, <see cref="CfR2Bucket.DeleteAsync"/>,
/// and <see cref="CfR2Bucket.ListAsync"/> in desktop .NET unit tests, including byte range slicing
/// (<c>offset</c>, <c>length</c>, <c>suffix</c>), conditional <c>onlyIf</c> checks (<c>etagMatches</c>, <c>etagDoesNotMatch</c>,
/// <c>uploadedBefore</c>, <c>uploadedAfter</c>), SHA-256-derived ETags, HTTP <c>Content-Type</c> and custom metadata,
/// and cursor/delimiter-based listing.
/// </remarks>
public sealed class FakeCfR2Bucket
{
    internal sealed class StoredObject
    {
        public required string Key { get; init; }
        public required byte[] Bytes { get; init; }
        public required string Version { get; init; }
        public required string ETag { get; init; }
        public required DateTimeOffset Uploaded { get; init; }
        public string? ContentType { get; init; }
        public Dictionary<string, string>? CustomMetadata { get; init; }
    }

    internal sealed class ObjectView
    {
        public StoredObject Stored { get; }
        public byte[]? Slice { get; }
        public bool HasBody => Slice is not null;

        public ObjectView(StoredObject stored, byte[]? slice)
        {
            Stored = stored;
            Slice = slice;
        }
    }

    private readonly ConcurrentDictionary<string, StoredObject> _objects = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the number of objects currently stored in this in-memory R2 bucket.
    /// </summary>
    public int Count => _objects.Count;

    /// <summary>
    /// Determines whether an object with the specified <paramref name="key"/> exists in this bucket.
    /// </summary>
    /// <param name="key">The object key to check.</param>
    /// <returns><see langword="true"/> if an object with <paramref name="key"/> is stored; otherwise, <see langword="false"/>.</returns>
    public bool ContainsKey(string key) => _objects.ContainsKey(key);

    internal ObjectView? Get(string key, string? optionsJson)
    {
        if (!_objects.TryGetValue(key, out var obj)) return null;

        var slice = obj.Bytes;
        if (!string.IsNullOrEmpty(optionsJson))
        {
            using var doc = JsonDocument.Parse(optionsJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("onlyIf", out var onlyIf) && !MatchesConditional(obj, onlyIf))
            {
                return new ObjectView(obj, null);
            }
            if (root.TryGetProperty("range", out var rangeEl))
            {
                slice = ApplyRange(obj.Bytes, rangeEl);
            }
        }
        return new ObjectView(obj, slice);
    }

    internal ObjectView? Head(string key)
        => _objects.TryGetValue(key, out var obj) ? new ObjectView(obj, null) : null;

    internal ObjectView Put(string key, byte[] bytes, string? optionsJson)
    {
        string? contentType = null;
        Dictionary<string, string>? customMeta = null;
        if (!string.IsNullOrEmpty(optionsJson))
        {
            using var doc = JsonDocument.Parse(optionsJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("contentType", out var ct) && ct.ValueKind == JsonValueKind.String)
                contentType = ct.GetString();
            if (root.TryGetProperty("customMetadata", out var cm) && cm.ValueKind == JsonValueKind.Object)
            {
                customMeta = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var prop in cm.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.String)
                        customMeta[prop.Name] = prop.Value.GetString() ?? string.Empty;
                }
            }
        }

        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()[..16];
        var stored = new StoredObject
        {
            Key = key,
            Bytes = bytes,
            Version = Guid.NewGuid().ToString("N"),
            ETag = hash,
            Uploaded = DateTimeOffset.UtcNow,
            ContentType = contentType,
            CustomMetadata = customMeta,
        };
        _objects[key] = stored;
        return new ObjectView(stored, null);
    }

    /// <summary>
    /// Removes one or more objects by key from the in-memory R2 bucket, mirroring <see cref="CfR2Bucket.DeleteAsync"/> (<c>bucket.delete()</c>).
    /// </summary>
    /// <param name="keys">The object keys to delete. Missing keys are silently ignored.</param>
    public void Delete(params string[] keys)
    {
        foreach (var k in keys) _objects.TryRemove(k, out _);
    }

    internal string ListJson(string? prefix, int? limit, string? cursor, string? delimiter)
    {
        var matching = _objects.Values
            .Where(o => prefix is null || o.Key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(o => o.Key, StringComparer.Ordinal)
            .ToList();

        var objects = new List<StoredObject>();
        var prefixes = new SortedSet<string>(StringComparer.Ordinal);
        var prefixLen = prefix?.Length ?? 0;

        foreach (var o in matching)
        {
            if (!string.IsNullOrEmpty(delimiter))
            {
                var idx = o.Key.IndexOf(delimiter, prefixLen, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    prefixes.Add(o.Key[..(idx + delimiter.Length)]);
                    continue;
                }
            }
            objects.Add(o);
        }

        var offset = int.TryParse(cursor, out var c) && c >= 0 ? c : 0;
        var pageSize = limit ?? 1000;
        var page = objects.Skip(offset).Take(pageSize).ToList();
        var truncated = offset + page.Count < objects.Count;

        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            w.WriteStartArray("objects"u8);
            foreach (var o in page)
            {
                WriteObjectMeta(w, o, hasBody: false);
            }
            w.WriteEndArray();
            w.WriteBoolean("truncated"u8, truncated);
            if (truncated) w.WriteString("cursor"u8, (offset + page.Count).ToString());
            else w.WriteNull("cursor"u8);
            w.WriteStartArray("delimitedPrefixes"u8);
            foreach (var p in prefixes) w.WriteStringValue(p);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal static string SerializeObjectMeta(ObjectView view)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            WriteObjectMeta(w, view.Stored, view.HasBody);
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    private static void WriteObjectMeta(Utf8JsonWriter w, StoredObject o, bool hasBody)
    {
        w.WriteStartObject();
        w.WriteString("key"u8, o.Key);
        w.WriteString("version"u8, o.Version);
        w.WriteNumber("size"u8, o.Bytes.LongLength);
        w.WriteString("etag"u8, o.ETag);
        w.WriteString("httpEtag"u8, $"\"{o.ETag}\"");
        w.WriteString("uploaded"u8, o.Uploaded.ToString("O"));
        if (o.ContentType is not null) w.WriteString("contentType"u8, o.ContentType);
        else w.WriteNull("contentType"u8);
        w.WriteBoolean("hasBody"u8, hasBody);
        if (o.CustomMetadata is not null)
        {
            w.WriteStartObject("customMetadata"u8);
            foreach (var kv in o.CustomMetadata) w.WriteString(kv.Key, kv.Value);
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("customMetadata"u8);
        }
        w.WriteEndObject();
    }

    private static bool MatchesConditional(StoredObject obj, JsonElement onlyIf)
    {
        if (onlyIf.TryGetProperty("etagMatches", out var em) && em.ValueKind == JsonValueKind.String)
        {
            var expected = em.GetString()!.Trim('"');
            if (!string.Equals(obj.ETag, expected, StringComparison.Ordinal)) return false;
        }
        if (onlyIf.TryGetProperty("etagDoesNotMatch", out var ednm) && ednm.ValueKind == JsonValueKind.String)
        {
            var forbidden = ednm.GetString()!.Trim('"');
            if (string.Equals(obj.ETag, forbidden, StringComparison.Ordinal)) return false;
        }
        if (onlyIf.TryGetProperty("uploadedBefore", out var ub) && ub.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(ub.GetString(), out var ubDt) && obj.Uploaded >= ubDt)
        {
            return false;
        }
        if (onlyIf.TryGetProperty("uploadedAfter", out var ua) && ua.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(ua.GetString(), out var uaDt) && obj.Uploaded <= uaDt)
        {
            return false;
        }
        return true;
    }

    private static byte[] ApplyRange(byte[] bytes, JsonElement rangeEl)
    {
        if (rangeEl.TryGetProperty("suffix", out var sufEl) && sufEl.TryGetInt64(out var suffix) && suffix >= 0)
        {
            var start = Math.Max(0, bytes.Length - (int)Math.Min(suffix, bytes.Length));
            return bytes.AsSpan(start).ToArray();
        }

        var offset = rangeEl.TryGetProperty("offset", out var offEl) && offEl.TryGetInt64(out var off) ? (int)Math.Max(0, off) : 0;
        if (offset >= bytes.Length) return Array.Empty<byte>();
        var remaining = bytes.Length - offset;
        var length = rangeEl.TryGetProperty("length", out var lenEl) && lenEl.TryGetInt64(out var len)
            ? (int)Math.Clamp(len, 0, remaining)
            : remaining;
        return bytes.AsSpan(offset, length).ToArray();
    }

    /// <summary>
    /// Creates a <see cref="CfR2Bucket"/> runtime wrapper backed by this in-memory test bucket.
    /// </summary>
    /// <returns>A <see cref="CfR2Bucket"/> backed by this <see cref="FakeCfR2Bucket"/>.</returns>
    public CfR2Bucket Build() => new(new DesktopJsHandle(this));
}

/// <summary>
/// Represents a SQL statement and its bound parameters recorded during execution against <see cref="FakeCfD1Database"/>
/// or <see cref="FakeCfDurableObjectState"/>.
/// </summary>
/// <param name="Sql">The SQL query or DDL text that was executed.</param>
/// <param name="ParametersJson">The raw JSON array representation of the bound parameters passed across the interop boundary.</param>
/// <param name="Parameters">The decoded CLR parameter values (strings, booleans, <see cref="long"/> / <see cref="double"/> numbers, <see cref="byte"/> arrays, or <see langword="null"/>).</param>
public sealed record FakeD1ExecutedStatement(string Sql, string ParametersJson, IReadOnlyList<object?> Parameters);

/// <summary>
/// Represents a synthetic SQL execution response returned by query handlers registered on <see cref="FakeCfD1Database"/>
/// or <see cref="FakeCfDurableObjectState"/>.
/// </summary>
/// <remarks>
/// Maps to the Cloudflare D1 <c>D1Result</c> / <c>D1Meta</c> structure (<see cref="CfD1Result"/> and <see cref="CfD1Meta"/>)
/// and to Durable Object SQLite <see cref="CfDurableObjectSqlResult"/> metadata (<c>rowsRead</c> and <c>rowsWritten</c>).
/// </remarks>
public sealed class FakeD1Response
{
    /// <summary>
    /// Gets or initializes a value indicating whether the statement succeeded, corresponding to <see cref="CfD1Result.Success"/> (<c>result.success</c>).
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool Success { get; init; } = true;

    /// <summary>
    /// Gets or initializes an optional error message when <see cref="Success"/> is <see langword="false"/>, corresponding to <see cref="CfD1Result.Error"/> (<c>result.error</c>).
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// Gets or initializes the last inserted SQLite row ID, corresponding to <see cref="CfD1Meta.LastRowId"/> (<c>result.meta.last_row_id</c>).
    /// </summary>
    public long LastRowId { get; init; }

    /// <summary>
    /// Gets or initializes the number of rows modified by the statement, corresponding to <see cref="CfD1Meta.Changes"/> (<c>result.meta.changes</c>),
    /// <see cref="CfD1Meta.RowsWritten"/> (<c>result.meta.rows_written</c>), and <see cref="CfDurableObjectSqlResult.RowsWritten"/>.
    /// </summary>
    public long Changes { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the statement altered the database, corresponding to <see cref="CfD1Meta.ChangedDb"/> (<c>result.meta.changed_db</c>).
    /// </summary>
    public bool ChangedDb { get; init; }

    /// <summary>
    /// Gets or initializes the result rows returned by the query, where each dictionary maps column names to cell values.
    /// Exposed through <see cref="CfD1Result.Results"/> (or <see cref="CfDurableObjectSqlResult.Rows"/>).
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows { get; init; } = [];
}

/// <summary>
/// Programmable in-memory test double for Cloudflare D1 (<c>D1Database</c> / <see cref="CfD1Database"/> and <see cref="CfD1PreparedStatement"/>).
/// </summary>
/// <remarks>
/// Captures all SQL statements executed through <see cref="CfD1Database.Prepare"/>, <see cref="CfD1Database.BatchAsync"/>,
/// and <see cref="CfD1Database.ExecAsync"/> in <see cref="ExecutedStatements"/>, and matches queries against programmable
/// <see cref="OnQuery(Func{string, IReadOnlyList{object}, bool}, Func{string, IReadOnlyList{object}, FakeD1Response})"/>
/// and <see cref="OnRows"/> rules evaluated in reverse registration order (most recently registered matching rule wins).
/// </remarks>
public sealed class FakeCfD1Database
{
    internal sealed class StatementState
    {
        public FakeCfD1Database Db { get; }
        public string Sql { get; }
        public string ParametersJson { get; }
        public IReadOnlyList<object?> Parameters { get; }

        public StatementState(FakeCfD1Database db, string sql, string parametersJson = "[]", IReadOnlyList<object?>? parameters = null)
        {
            Db = db;
            Sql = sql;
            ParametersJson = parametersJson;
            Parameters = parameters ?? Array.Empty<object?>();
        }
    }

    private sealed record QueryRule(Func<string, IReadOnlyList<object?>, bool> Predicate, Func<string, IReadOnlyList<object?>, FakeD1Response> Handler);

    private readonly List<FakeD1ExecutedStatement> _executed = [];
    private readonly List<QueryRule> _rules = [];

    /// <summary>
    /// Gets a thread-safe snapshot of all SQL statements and bound parameters executed against this database.
    /// </summary>
    public IReadOnlyList<FakeD1ExecutedStatement> ExecutedStatements
    {
        get { lock (_executed) { return [.. _executed]; } }
    }

    /// <summary>
    /// Registers a programmable query rule evaluated whenever a prepared statement is executed via <see cref="CfD1PreparedStatement"/>.
    /// </summary>
    /// <param name="predicate">A predicate receiving the SQL text and decoded bound parameters that returns <see langword="true"/> when this rule matches.</param>
    /// <param name="handler">A callback producing the <see cref="FakeD1Response"/> returned for matching statements.</param>
    /// <returns>This <see cref="FakeCfD1Database"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// Rules are evaluated in reverse registration order so later rules can override earlier defaults.
    /// If no rule matches, an empty successful <see cref="FakeD1Response"/> is returned.
    /// </remarks>
    public FakeCfD1Database OnQuery(
        Func<string, IReadOnlyList<object?>, bool> predicate,
        Func<string, IReadOnlyList<object?>, FakeD1Response> handler)
    {
        _rules.Add(new QueryRule(predicate, handler));
        return this;
    }

    /// <summary>
    /// Registers a programmable query rule that matches when the executed SQL contains <paramref name="sqlContains"/> (case-insensitive).
    /// </summary>
    /// <param name="sqlContains">A substring matched case-insensitively against the executed SQL text.</param>
    /// <param name="handler">A callback receiving the SQL text and decoded bound parameters and returning a <see cref="FakeD1Response"/>.</param>
    /// <returns>This <see cref="FakeCfD1Database"/> instance for fluent chaining.</returns>
    public FakeCfD1Database OnQuery(string sqlContains, Func<string, IReadOnlyList<object?>, FakeD1Response> handler)
        => OnQuery((sql, _) => sql.Contains(sqlContains, StringComparison.OrdinalIgnoreCase), handler);

    /// <summary>
    /// Registers a convenience rule that returns the specified <paramref name="rows"/> whenever the executed SQL contains <paramref name="sqlContains"/> (case-insensitive).
    /// </summary>
    /// <param name="sqlContains">A substring matched case-insensitively against the executed SQL text.</param>
    /// <param name="rows">The rows to return in the <see cref="FakeD1Response"/>.</param>
    /// <returns>This <see cref="FakeCfD1Database"/> instance for fluent chaining.</returns>
    public FakeCfD1Database OnRows(string sqlContains, params IReadOnlyDictionary<string, object?>[] rows)
        => OnQuery(sqlContains, (_, _) => new FakeD1Response { Rows = rows });

    internal string ExecuteAll(StatementState stmt)
    {
        var resp = Evaluate(stmt);
        return SerializeD1Result(resp);
    }

    internal string ExecuteRun(StatementState stmt)
    {
        var resp = Evaluate(stmt);
        return SerializeD1Result(resp);
    }

    internal string? ExecuteFirst(StatementState stmt, string? columnName)
    {
        var resp = Evaluate(stmt);
        if (resp.Rows.Count == 0) return null;
        var row = resp.Rows[0];
        if (columnName is not null)
        {
            return row.TryGetValue(columnName, out var val) ? SerializeArbitraryValue(val) : null;
        }
        return SerializeArbitraryValue(row);
    }

    internal string ExecuteRaw(StatementState stmt, bool includeColumnNames)
    {
        var resp = Evaluate(stmt);
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartArray();
            if (resp.Rows.Count > 0)
            {
                var cols = resp.Rows[0].Keys.ToList();
                if (includeColumnNames)
                {
                    w.WriteStartArray();
                    foreach (var c in cols) w.WriteStringValue(c);
                    w.WriteEndArray();
                }
                foreach (var r in resp.Rows)
                {
                    w.WriteStartArray();
                    foreach (var c in cols) WriteDynamicValue(w, r.TryGetValue(c, out var v) ? v : null);
                    w.WriteEndArray();
                }
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal string ExecuteDdl(string sql)
    {
        lock (_executed)
        {
            _executed.Add(new FakeD1ExecutedStatement(sql, "[]", Array.Empty<object?>()));
        }
        return "{\"count\":1,\"duration\":0.1}";
    }

    private FakeD1Response Evaluate(StatementState stmt)
    {
        lock (_executed)
        {
            _executed.Add(new FakeD1ExecutedStatement(stmt.Sql, stmt.ParametersJson, stmt.Parameters));
        }

        for (var i = _rules.Count - 1; i >= 0; i--)
        {
            if (_rules[i].Predicate(stmt.Sql, stmt.Parameters))
            {
                return _rules[i].Handler(stmt.Sql, stmt.Parameters);
            }
        }
        return new FakeD1Response();
    }

    internal static IReadOnlyList<object?> DecodeParamsJson(string paramsJson)
    {
        using var doc = JsonDocument.Parse(paramsJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return Array.Empty<object?>();
        var list = new List<object?>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            list.Add(el.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => el.GetString(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number => el.TryGetInt64(out var l) ? (object)l : el.GetDouble(),
                JsonValueKind.Object when el.TryGetProperty("__sharpflare_bytes", out var b) && b.ValueKind == JsonValueKind.String
                    => Convert.FromBase64String(b.GetString()!),
                _ => el.GetRawText(),
            });
        }
        return list;
    }

    internal static string SerializeD1Result(FakeD1Response resp)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            w.WriteBoolean("success"u8, resp.Success);
            if (resp.Error is not null) w.WriteString("error"u8, resp.Error);
            w.WriteStartObject("meta"u8);
            w.WriteNumber("duration"u8, 0.1);
            w.WriteNumber("size_after"u8, 4096);
            w.WriteNumber("rows_read"u8, resp.Rows.Count);
            w.WriteNumber("rows_written"u8, resp.Changes);
            w.WriteNumber("last_row_id"u8, resp.LastRowId);
            w.WriteBoolean("changed_db"u8, resp.ChangedDb);
            w.WriteNumber("changes"u8, resp.Changes);
            w.WriteEndObject();
            w.WriteStartArray("results"u8);
            foreach (var row in resp.Rows)
            {
                WriteRowObject(w, row);
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal static string SerializeArbitraryValue(object? val)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            WriteDynamicValue(w, val);
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal static void WriteRowObject(Utf8JsonWriter w, IReadOnlyDictionary<string, object?> row)
    {
        w.WriteStartObject();
        foreach (var kv in row)
        {
            w.WritePropertyName(kv.Key);
            WriteDynamicValue(w, kv.Value);
        }
        w.WriteEndObject();
    }

    internal static void WriteDynamicValue(Utf8JsonWriter w, object? val)
    {
        switch (val)
        {
            case null: w.WriteNullValue(); break;
            case string s: w.WriteStringValue(s); break;
            case bool b: w.WriteBooleanValue(b); break;
            case int i: w.WriteNumberValue(i); break;
            case long l: w.WriteNumberValue(l); break;
            case float f: w.WriteNumberValue(f); break;
            case double d: w.WriteNumberValue(d); break;
            case decimal m: w.WriteNumberValue(m); break;
            case byte[] bytes: w.WriteStringValue(Convert.ToBase64String(bytes)); break;
            case IReadOnlyDictionary<string, object?> dict: WriteRowObject(w, dict); break;
            default: w.WriteStringValue(val.ToString()); break;
        }
    }

    /// <summary>
    /// Creates a <see cref="CfD1Database"/> runtime wrapper backed by this in-memory test database.
    /// </summary>
    /// <returns>A <see cref="CfD1Database"/> backed by this <see cref="FakeCfD1Database"/>.</returns>
    public CfD1Database Build() => new(new DesktopJsHandle(this));
}

/// <summary>
/// Represents a message captured by <see cref="FakeCfQueue"/> when sent through a Cloudflare Queues producer binding (<see cref="CfQueue"/>).
/// </summary>
/// <param name="BodyText">The text or serialized JSON payload of the message, or <see langword="null"/> if sent as raw bytes.</param>
/// <param name="BodyBytes">The raw binary payload of the message, or <see langword="null"/> if sent as text or JSON.</param>
/// <param name="ContentType">The Cloudflare Queues content type (for example, <c>text</c>, <c>json</c>, or <c>bytes</c>).</param>
/// <param name="DelaySeconds">The optional delivery delay in seconds specified via <c>delaySeconds</c>, or <see langword="null"/> for immediate delivery.</param>
/// <remarks>
/// Corresponds to a message enqueued via <see cref="CfQueue.SendTextAsync"/>, <see cref="CfQueue.SendJsonAsync(string, int?)"/>,
/// <see cref="CfQueue.SendBytesAsync"/>, or <see cref="CfQueue.SendBatchAsync"/> (<c>queue.send()</c> / <c>queue.sendBatch()</c>).
/// </remarks>
public sealed record FakeQueueSentMessage(string? BodyText, byte[]? BodyBytes, string ContentType, int? DelaySeconds);

/// <summary>
/// Represents a synthetic incoming message in a Cloudflare Queues consumer batch (<see cref="CfMessageBatch"/>),
/// backing <see cref="CfQueueMessage"/> in desktop unit tests.
/// </summary>
/// <remarks>
/// Pass instances to <see cref="FakeCfQueue.CreateBatch"/> when testing <see cref="WorkerEntrypoint.QueueAsync"/> handlers,
/// then inspect <see cref="Acked"/>, <see cref="Retried"/>, and <see cref="RetryDelaySeconds"/> after execution.
/// </remarks>
public sealed class FakeQueueIncomingMessage
{
    /// <summary>
    /// Gets or initializes the unique message identifier exposed by <see cref="CfQueueMessage.Id"/> (<c>message.id</c>).
    /// Defaults to a new 32-character hexadecimal GUID string.
    /// </summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Gets or initializes the timestamp when the message was enqueued, exposed by <see cref="CfQueueMessage.Timestamp"/> (<c>message.timestamp</c>).
    /// Defaults to <see cref="DateTimeOffset.UtcNow"/>.
    /// </summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Gets or initializes the 1-based delivery attempt count exposed by <see cref="CfQueueMessage.Attempts"/> (<c>message.attempts</c>).
    /// Defaults to <c>1</c>.
    /// </summary>
    public int Attempts { get; init; } = 1;

    /// <summary>
    /// Gets or initializes the optional text or JSON message body exposed by <see cref="CfQueueMessage.BodyText"/> (<c>message.body</c>).
    /// </summary>
    public string? TextBody { get; init; }

    /// <summary>
    /// Gets or initializes the optional binary message body exposed by <see cref="CfQueueMessage.BodyBytes"/> (<c>message.body</c>).
    /// </summary>
    public byte[]? BytesBody { get; init; }

    /// <summary>
    /// Gets a value indicating whether the message was acknowledged via <see cref="CfQueueMessage.Ack"/> (<c>message.ack()</c>)
    /// or <see cref="CfMessageBatch.AckAll"/> (<c>batch.ackAll()</c>).
    /// </summary>
    public bool Acked { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the message was marked for retry via <see cref="CfQueueMessage.Retry"/> (<c>message.retry()</c>)
    /// or <see cref="CfMessageBatch.RetryAll"/> (<c>batch.retryAll()</c>).
    /// </summary>
    public bool Retried { get; internal set; }

    /// <summary>
    /// Gets the optional retry delay in seconds passed to <see cref="CfQueueMessage.Retry"/> or <see cref="CfMessageBatch.RetryAll"/>,
    /// or <see langword="null"/> if no delay was specified.
    /// </summary>
    public int? RetryDelaySeconds { get; internal set; }
}

/// <summary>
/// In-memory test double for Cloudflare Queues producers (<c>Queue</c> / <see cref="CfQueue"/>)
/// and consumer message batches (<c>MessageBatch</c> / <see cref="CfMessageBatch"/>).
/// </summary>
/// <remarks>
/// Captures all messages sent through <see cref="CfQueue"/> in <see cref="SentMessages"/> for verification,
/// and provides <see cref="CreateBatch"/> to construct <see cref="CfMessageBatch"/> inputs for testing
/// <see cref="WorkerEntrypoint.QueueAsync"/> consumers on desktop .NET.
/// </remarks>
public sealed class FakeCfQueue
{
    internal sealed class BatchState
    {
        public string QueueName { get; }
        public List<FakeQueueIncomingMessage> Messages { get; }
        public bool AckAllCalled { get; set; }
        public bool RetryAllCalled { get; set; }
        public int? RetryAllDelaySeconds { get; set; }

        public BatchState(string queueName, IEnumerable<FakeQueueIncomingMessage> messages)
        {
            QueueName = queueName;
            Messages = [.. messages];
        }
    }

    private readonly List<FakeQueueSentMessage> _sent = [];

    /// <summary>
    /// Gets a thread-safe snapshot of all messages enqueued through <see cref="CfQueue"/>.
    /// </summary>
    public IReadOnlyList<FakeQueueSentMessage> SentMessages
    {
        get { lock (_sent) { return [.. _sent]; } }
    }

    internal void Record(string? text, byte[]? bytes, string contentType, int? delaySeconds)
    {
        lock (_sent)
        {
            _sent.Add(new FakeQueueSentMessage(text, bytes, contentType, delaySeconds));
        }
    }

    /// <summary>
    /// Creates an in-memory <see cref="CfMessageBatch"/> mirroring a Cloudflare Queues consumer <c>MessageBatch</c>.
    /// </summary>
    /// <param name="queueName">The name of the Cloudflare Queue exposed by <see cref="CfMessageBatch.Queue"/> (<c>batch.queue</c>).</param>
    /// <param name="messages">The synthetic incoming messages included in the batch.</param>
    /// <returns>A <see cref="CfMessageBatch"/> backed by the supplied <see cref="FakeQueueIncomingMessage"/> instances.</returns>
    public static CfMessageBatch CreateBatch(string queueName, params FakeQueueIncomingMessage[] messages)
        => new(new DesktopJsHandle(new BatchState(queueName, messages)));

    /// <summary>
    /// Creates a <see cref="CfQueue"/> producer binding wrapper backed by this in-memory test queue.
    /// </summary>
    /// <returns>A <see cref="CfQueue"/> backed by this <see cref="FakeCfQueue"/>.</returns>
    public CfQueue Build() => new(new DesktopJsHandle(this));
}

/// <summary>
/// In-memory cosine-similarity test double for Cloudflare Vectorize (<c>VectorizeIndex</c> / <see cref="CfVectorizeIndex"/>).
/// </summary>
/// <remarks>
/// Supports vector <see cref="CfVectorizeIndex.InsertAsync"/> (non-overwriting), <see cref="CfVectorizeIndex.UpsertAsync"/> (overwriting),
/// <see cref="CfVectorizeIndex.GetByIdsAsync"/>, <see cref="CfVectorizeIndex.DeleteByIdsAsync"/>,
/// and exact cosine-similarity <see cref="CfVectorizeIndex.QueryAsync"/> with namespace filtering, <c>topK</c>,
/// <c>returnValues</c>, and <c>returnMetadata</c> options in desktop .NET unit tests.
/// </remarks>
public sealed class FakeCfVectorizeIndex
{
    private readonly ConcurrentDictionary<string, CfVectorizeRecord> _vectors = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the number of vector records currently stored in this in-memory index.
    /// </summary>
    public int Count => _vectors.Count;

    internal string Upsert(string vectorsJson, bool overwrite)
    {
        using var doc = JsonDocument.Parse(vectorsJson);
        var ids = new List<string>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var id = item.GetProperty("id").GetString()!;
                var ns = item.TryGetProperty("namespace", out var nsEl) && nsEl.ValueKind == JsonValueKind.String ? nsEl.GetString() : null;
                var vals = item.GetProperty("values").EnumerateArray().Select(v => v.GetDouble()).ToArray();
                Dictionary<string, string>? meta = null;
                if (item.TryGetProperty("metadata", out var metaEl) && metaEl.ValueKind == JsonValueKind.Object)
                {
                    meta = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var prop in metaEl.EnumerateObject())
                    {
                        meta[prop.Name] = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString()! : prop.Value.GetRawText();
                    }
                }
                var rec = new CfVectorizeRecord { Id = id, Values = vals, Namespace = ns, Metadata = meta };
                if (overwrite) _vectors[id] = rec;
                else _vectors.TryAdd(id, rec);
                ids.Add(id);
            }
        }
        return JsonSerializer.Serialize(new MutationDto(Guid.NewGuid().ToString("N"), ids.Count, ids));
    }

    internal string Query(double[] query, string? optionsJson)
    {
        var topK = 5;
        string? ns = null;
        var returnValues = false;
        var returnMetadata = false;
        if (!string.IsNullOrEmpty(optionsJson))
        {
            using var doc = JsonDocument.Parse(optionsJson);
            if (doc.RootElement.TryGetProperty("topK", out var k) && k.TryGetInt32(out var kv)) topK = kv;
            if (doc.RootElement.TryGetProperty("namespace", out var n) && n.ValueKind == JsonValueKind.String) ns = n.GetString();
            if (doc.RootElement.TryGetProperty("returnValues", out var rv)) returnValues = rv.ValueKind == JsonValueKind.True;
            if (doc.RootElement.TryGetProperty("returnMetadata", out var rm) && rm.ValueKind == JsonValueKind.String)
                returnMetadata = !string.Equals(rm.GetString(), "none", StringComparison.OrdinalIgnoreCase);
        }

        var scored = _vectors.Values
            .Where(v => ns is null || string.Equals(v.Namespace, ns, StringComparison.Ordinal))
            .Select(v => (Record: v, Score: CosineSimilarity(query, v.Values)))
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .ToList();

        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            w.WriteNumber("count"u8, scored.Count);
            w.WriteStartArray("matches"u8);
            foreach (var (rec, score) in scored)
            {
                w.WriteStartObject();
                w.WriteString("id"u8, rec.Id);
                w.WriteNumber("score"u8, score);
                if (rec.Namespace is not null) w.WriteString("namespace"u8, rec.Namespace);
                if (returnValues)
                {
                    w.WriteStartArray("values"u8);
                    foreach (var d in rec.Values) w.WriteNumberValue(d);
                    w.WriteEndArray();
                }
                if (returnMetadata && rec.Metadata is not null)
                {
                    w.WriteStartObject("metadata"u8);
                    foreach (var kv in rec.Metadata) w.WriteString(kv.Key, kv.Value);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal string GetByIds(string[] ids)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartArray();
            foreach (var id in ids)
            {
                if (_vectors.TryGetValue(id, out var rec))
                {
                    w.WriteStartObject();
                    w.WriteString("id"u8, rec.Id);
                    w.WriteStartArray("values"u8);
                    foreach (var d in rec.Values) w.WriteNumberValue(d);
                    w.WriteEndArray();
                    if (rec.Namespace is not null) w.WriteString("namespace"u8, rec.Namespace);
                    if (rec.Metadata is not null)
                    {
                        w.WriteStartObject("metadata"u8);
                        foreach (var kv in rec.Metadata) w.WriteString(kv.Key, kv.Value);
                        w.WriteEndObject();
                    }
                    w.WriteEndObject();
                }
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal string DeleteByIds(string[] ids)
    {
        var deleted = new List<string>();
        foreach (var id in ids)
        {
            if (_vectors.TryRemove(id, out _)) deleted.Add(id);
        }
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            w.WriteString("mutationId"u8, Guid.NewGuid().ToString("N"));
            w.WriteNumber("count"u8, deleted.Count);
            w.WriteStartArray("ids"u8);
            foreach (var id in deleted) w.WriteStringValue(id);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    private static double CosineSimilarity(double[] a, double[] b)
    {
        var len = Math.Min(a.Length, b.Length);
        if (len == 0) return 0;
        double dot = 0, magA = 0, magB = 0;
        for (var i = 0; i < len; i++)
        {
            dot += a[i] * b[i];
            magA += a[i] * a[i];
            magB += b[i] * b[i];
        }
        var denom = Math.Sqrt(magA) * Math.Sqrt(magB);
        return denom == 0 ? 0 : dot / denom;
    }

    private sealed record MutationDto(string mutationId, int count, List<string> ids);

    /// <summary>
    /// Creates a <see cref="CfVectorizeIndex"/> runtime wrapper backed by this in-memory test index.
    /// </summary>
    /// <returns>A <see cref="CfVectorizeIndex"/> backed by this <see cref="FakeCfVectorizeIndex"/>.</returns>
    public CfVectorizeIndex Build() => new(new DesktopJsHandle(this));
}
#endif
