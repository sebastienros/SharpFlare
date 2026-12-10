using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Execution metadata returned alongside a Cloudflare D1 query result (<c>D1Meta</c>).
/// </summary>
public sealed class CfD1Meta
{
    /// <summary>
    /// Gets the duration of the SQL query execution by the database instance, in milliseconds (excluding network time).
    /// </summary>
    public double Duration { get; init; }

    /// <summary>
    /// Gets the size of the D1 database in bytes after the query was successfully applied (<c>size_after</c>).
    /// </summary>
    public long SizeAfter { get; init; }

    /// <summary>
    /// Gets the number of rows read (scanned) by the query (<c>rows_read</c>).
    /// </summary>
    public long RowsRead { get; init; }

    /// <summary>
    /// Gets the number of rows written by the query (<c>rows_written</c>).
    /// </summary>
    public long RowsWritten { get; init; }

    /// <summary>
    /// Gets the last inserted row ID (<c>last_row_id</c>).
    /// </summary>
    /// <remarks>
    /// Only applies when the target table is defined without the SQLite <c>WITHOUT ROWID</c> option.
    /// </remarks>
    public long LastRowId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the query modified the database (<c>changed_db</c>).
    /// </summary>
    public bool ChangedDb { get; init; }

    /// <summary>
    /// Gets the number of rows changed in the database by the query (<c>changes</c>).
    /// </summary>
    public long Changes { get; init; }

    internal static CfD1Meta FromJsonElement(JsonElement el) => el.ValueKind != JsonValueKind.Object ? new CfD1Meta() : new CfD1Meta
    {
        Duration = el.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0,
        SizeAfter = el.TryGetProperty("size_after", out var sa) && sa.ValueKind == JsonValueKind.Number && sa.TryGetInt64(out var saV) ? saV : 0,
        RowsRead = el.TryGetProperty("rows_read", out var rr) && rr.ValueKind == JsonValueKind.Number && rr.TryGetInt64(out var rrV) ? rrV : 0,
        RowsWritten = el.TryGetProperty("rows_written", out var rw) && rw.ValueKind == JsonValueKind.Number && rw.TryGetInt64(out var rwV) ? rwV : 0,
        LastRowId = el.TryGetProperty("last_row_id", out var lr) && lr.ValueKind == JsonValueKind.Number && lr.TryGetInt64(out var lrV) ? lrV : 0,
        ChangedDb = el.TryGetProperty("changed_db", out var cd) && cd.ValueKind == JsonValueKind.True,
        Changes = el.TryGetProperty("changes", out var ch) && ch.ValueKind == JsonValueKind.Number && ch.TryGetInt64(out var chV) ? chV : 0,
    };
}

/// <summary>
/// Represents the result of executing a prepared D1 SQL statement via
/// <see cref="CfD1PreparedStatement.AllAsync"/>, <see cref="CfD1PreparedStatement.RunAsync"/>,
/// or <see cref="CfD1Database.BatchAsync"/> (<c>D1Result</c>).
/// </summary>
public sealed class CfD1Result
{
    /// <summary>
    /// Gets a value indicating whether the D1 operation succeeded (<c>success</c>).
    /// </summary>
    public bool Success { get; init; }

    /// <summary>
    /// Gets the error message returned by D1 if the operation failed, or <see langword="null"/> on success.
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// Gets execution metadata for the query, including timing, row counts, and database size.
    /// </summary>
    public CfD1Meta Meta { get; init; } = new();

    /// <summary>
    /// Gets the result rows returned by the query as JSON objects.
    /// </summary>
    /// <remarks>
    /// This collection is empty for write statements such as <c>INSERT</c>, <c>UPDATE</c>, or <c>DELETE</c>
    /// unless a <c>RETURNING</c> clause is used.
    /// </remarks>
    public IReadOnlyList<JsonElement> Results { get; init; } = [];

    /// <summary>
    /// Deserializes all rows in <see cref="Results"/> into instances of <typeparamref name="T"/>
    /// using the specified <paramref name="jsonTypeInfo"/>.
    /// </summary>
    /// <typeparam name="T">The target row type.</typeparam>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to deserialize each row.</param>
    /// <returns>A list of non-null deserialized row instances.</returns>
    public List<T> DeserializeResults<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var list = new List<T>(Results.Count);
        foreach (var el in Results)
        {
            var item = el.Deserialize(jsonTypeInfo);
            if (item is not null) list.Add(item);
        }
        return list;
    }

    /// <summary>
    /// Deserializes all rows in <see cref="Results"/> into instances of <typeparamref name="T"/>
    /// using the registered <see cref="CfJson"/> serializer context.
    /// </summary>
    /// <typeparam name="T">The target row type.</typeparam>
    /// <returns>A list of non-null deserialized row instances.</returns>
    public List<T> DeserializeResults<T>()
        => DeserializeResults(CfJson.GetRequiredTypeInfo<T>());

    internal static CfD1Result FromJsonElement(JsonElement el)
    {
        var results = new List<JsonElement>();
        if (el.TryGetProperty("results", out var resEl) && resEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in resEl.EnumerateArray())
            {
                results.Add(row.Clone());
            }
        }

        return new CfD1Result
        {
            Success = el.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True,
            Error = el.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null,
            Meta = el.TryGetProperty("meta", out var m) ? CfD1Meta.FromJsonElement(m) : new CfD1Meta(),
            Results = results,
        };
    }

    internal static CfD1Result FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return FromJsonElement(doc.RootElement);
    }
}

/// <summary>
/// Represents the result of executing one or more raw SQL statements directly via <see cref="CfD1Database.ExecAsync"/> (<c>D1ExecResult</c>).
/// </summary>
public sealed class CfD1ExecResult
{
    /// <summary>
    /// Gets the number of SQL queries executed (<c>count</c>).
    /// </summary>
    public int Count { get; init; }

    /// <summary>
    /// Gets the total duration of the operation in milliseconds (<c>duration</c>).
    /// </summary>
    public double Duration { get; init; }
}

/// <summary>
/// Wraps a prepared SQL statement bound to a Cloudflare D1 database (<c>D1PreparedStatement</c>).
/// </summary>
/// <remarks>
/// Prepared statements allow parameter binding via <see cref="Bind"/> to prevent SQL injection
/// and can be reused or executed atomically in a batch with <see cref="CfD1Database.BatchAsync"/>.
/// </remarks>
public sealed class CfD1PreparedStatement : IDisposable
{
    private bool _disposed;

    internal HostHandle NativeHandle { get; }

#if NETWASM
    internal JSObject Handle => NativeHandle;
#else
    internal JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
#endif

    internal CfD1PreparedStatement(HostHandle handle)
    {
        NativeHandle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    /// <summary>
    /// Binds positional (<c>?</c>) or ordered (<c>?NNN</c>) parameters to the prepared statement (<c>D1PreparedStatement.bind</c>)
    /// and returns a new bound statement instance.
    /// </summary>
    /// <param name="values">
    /// The parameter values to bind. Supports <see langword="null"/>, <see cref="string"/>, <see cref="bool"/>,
    /// integral types (preserving full 64-bit <see cref="long"/>/<see cref="ulong"/> precision),
    /// <see cref="float"/>, <see cref="double"/>, <see cref="decimal"/>, <c>byte[]</c>, <see cref="ReadOnlyMemory{T}"/> of <see cref="byte"/>,
    /// <see cref="Guid"/>, <see cref="DateTime"/>, <see cref="DateTimeOffset"/>, and <see cref="Uri"/>.
    /// Cloudflare D1 allows up to 100 bound parameters per query.
    /// </param>
    /// <returns>A new <see cref="CfD1PreparedStatement"/> with the specified parameter values bound.</returns>
    public CfD1PreparedStatement Bind(params object?[] values)
    {
        var paramsJson = SqlParameterSerializer.SerializeParameters(values);
        return new CfD1PreparedStatement(CfInterop.D1BindJson(NativeHandle, paramsJson));
    }

    /// <summary>
    /// Executes the prepared query and returns all matching rows along with execution metadata (<c>D1PreparedStatement.all</c>).
    /// </summary>
    /// <returns>A task that resolves to a <see cref="CfD1Result"/> containing the result rows and metadata.</returns>
    public async Task<CfD1Result> AllAsync()
    {
        var json = await CfInterop.D1AllJsonAsync(NativeHandle).ConfigureAwait(false);
        return CfD1Result.FromJson(json);
    }

    /// <summary>
    /// Executes the prepared query and returns the first row—or a single column from the first row—without metadata (<c>D1PreparedStatement.first</c>).
    /// </summary>
    /// <param name="columnName">
    /// Optional column name to extract from the first row. Omit or pass <see langword="null"/> to return the entire first row as a JSON object.
    /// If rows are returned and <paramref name="columnName"/> does not exist, D1 throws an error.
    /// </param>
    /// <returns>
    /// A task that resolves to the first row (or column value) as a <see cref="JsonElement"/>,
    /// or <see langword="null"/> if the query returned no rows.
    /// </returns>
    /// <remarks>
    /// This method does not alter the SQL query; consider appending <c>LIMIT 1</c> to improve performance.
    /// </remarks>
    public async Task<JsonElement?> FirstAsync(string? columnName = null)
    {
        var json = await CfInterop.D1FirstJsonAsync(NativeHandle, columnName).ConfigureAwait(false);
        if (json is null) return null;
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    /// <summary>
    /// Executes the prepared query and deserializes the first row (or a single column value) using <paramref name="jsonTypeInfo"/> (<c>D1PreparedStatement.first</c>).
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the first row or column value into.</typeparam>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used for deserialization.</param>
    /// <param name="columnName">
    /// Optional column name to extract from the first row. Omit or pass <see langword="null"/> to deserialize the entire first row.
    /// </param>
    /// <returns>
    /// A task that resolves to the deserialized value, or <see langword="default"/> if the query returned no rows.
    /// </returns>
    public async Task<T?> FirstAsync<T>(JsonTypeInfo<T> jsonTypeInfo, string? columnName = null)
    {
        var json = await CfInterop.D1FirstJsonAsync(NativeHandle, columnName).ConfigureAwait(false);
        return json is null ? default : JsonSerializer.Deserialize(json, jsonTypeInfo);
    }

    /// <summary>
    /// Executes the prepared query and deserializes the first row (or a single column value) using the registered <see cref="CfJson"/> serializer context (<c>D1PreparedStatement.first</c>).
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the first row or column value into.</typeparam>
    /// <param name="columnName">
    /// Optional column name to extract from the first row. Omit or pass <see langword="null"/> to deserialize the entire first row.
    /// </param>
    /// <returns>
    /// A task that resolves to the deserialized value, or <see langword="default"/> if the query returned no rows.
    /// </returns>
    public Task<T?> FirstAsync<T>(string? columnName = null)
        => FirstAsync(CfJson.GetRequiredTypeInfo<T>(), columnName);

    /// <summary>
    /// Executes the prepared query and returns the result and execution metadata (<c>D1PreparedStatement.run</c>).
    /// </summary>
    /// <returns>A task that resolves to a <see cref="CfD1Result"/> containing success status, metadata, and any returned rows.</returns>
    /// <remarks>
    /// In Cloudflare D1, <c>run()</c> is functionally equivalent to <c>all()</c> and is commonly used for write statements
    /// such as <c>INSERT</c>, <c>UPDATE</c>, and <c>DELETE</c>, where <see cref="CfD1Result.Results"/> is empty.
    /// </remarks>
    public async Task<CfD1Result> RunAsync()
    {
        var json = await CfInterop.D1RunJsonAsync(NativeHandle).ConfigureAwait(false);
        return CfD1Result.FromJson(json);
    }

    /// <summary>
    /// Executes the prepared query and returns the raw JSON array of row value arrays without metadata (<c>D1PreparedStatement.raw</c>).
    /// </summary>
    /// <param name="includeColumnNames">
    /// When <see langword="true"/>, includes an array of column names as the first element of the returned JSON array (<c>{ columnNames: true }</c>).
    /// Defaults to <see langword="false"/>.
    /// </param>
    /// <returns>A task that resolves to a JSON string representing an array of arrays of column values.</returns>
    public Task<string> RawJsonAsync(bool includeColumnNames = false)
        => CfInterop.D1RawJsonAsync(NativeHandle, includeColumnNames);

    /// <summary>
    /// Releases the underlying native prepared statement handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Wraps a Cloudflare D1 serverless SQLite database binding (<c>D1Database</c>).
/// </summary>
public sealed class CfD1Database : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>D1Database</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfD1Database(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>D1Database</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfD1Database(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Creates a prepared SQL statement without executing it (<c>D1Database.prepare</c>).
    /// </summary>
    /// <param name="sql">The SQL query string to prepare, optionally containing <c>?</c> or <c>?NNN</c> parameter placeholders.</param>
    /// <returns>A <see cref="CfD1PreparedStatement"/> that can be bound with parameters and executed.</returns>
    /// <remarks>
    /// D1 rejects SQL transaction control statements (such as <c>BEGIN</c> or <c>COMMIT</c>) at execution time;
    /// use <see cref="BatchAsync"/> for atomic multi-statement execution.
    /// </remarks>
    public CfD1PreparedStatement Prepare(string sql)
        => new(CfInterop.D1Prepare(NativeHandle, sql));

    /// <summary>
    /// Executes one or more SQL statements directly without prepared statements or parameter bindings (<c>D1Database.exec</c>).
    /// </summary>
    /// <param name="sql">One or more SQL statements separated by newline (<c>\n</c>) characters.</param>
    /// <returns>
    /// A task that resolves to a <see cref="CfD1ExecResult"/> reporting the number of executed queries and total duration in milliseconds.
    /// </returns>
    /// <remarks>
    /// Intended only for maintenance and one-shot tasks such as schema migrations.
    /// If an error occurs, execution stops immediately and subsequent statements are not executed.
    /// Do not include SQL transaction control statements.
    /// </remarks>
    public async Task<CfD1ExecResult> ExecAsync(string sql)
    {
        var json = await CfInterop.D1ExecJsonAsync(NativeHandle, sql).ConfigureAwait(false);
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        var count = 0;
        var duration = 0.0;
        if (reader.Read() && reader.TokenType == JsonTokenType.StartObject)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.ValueTextEquals("count"u8)) { reader.Read(); count = SharpFlareJson.GetNullableInt32(ref reader) ?? 0; }
                else if (reader.ValueTextEquals("duration"u8)) { reader.Read(); duration = SharpFlareJson.GetNullableDouble(ref reader) ?? 0; }
                else { reader.Read(); reader.Skip(); }
            }
        }
        return new CfD1ExecResult
        {
            Count = count,
            Duration = duration,
        };
    }

    /// <summary>
    /// Sends multiple prepared SQL statements to D1 in a single network round trip and executes them sequentially
    /// inside a single atomic SQLite transaction (<c>D1Database.batch</c>).
    /// </summary>
    /// <param name="statements">The ordered prepared statements to execute in the transaction.</param>
    /// <returns>
    /// A task that resolves to a list of <see cref="CfD1Result"/> objects in the same order as <paramref name="statements"/>.
    /// </returns>
    /// <remarks>
    /// D1 manages the transaction automatically: if any statement fails or the transaction cannot commit,
    /// none of the changes in the batch take effect. Do not include explicit SQL transaction control statements in a batch.
    /// </remarks>
    public async Task<IReadOnlyList<CfD1Result>> BatchAsync(params CfD1PreparedStatement[] statements)
    {
        var handles = new HostHandle[statements.Length];
        for (var i = 0; i < statements.Length; i++)
        {
            handles[i] = statements[i].NativeHandle;
        }
        var json = await CfInterop.D1BatchJsonAsync(NativeHandle, handles).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var list = new List<CfD1Result>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                list.Add(CfD1Result.FromJsonElement(item));
            }
        }
        return list;
    }

    /// <summary>
    /// Releases the underlying native binding handle associated with this D1 database.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
