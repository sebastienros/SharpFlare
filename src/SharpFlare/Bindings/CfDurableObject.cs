using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Durable Object namespace binding (<c>DurableObjectNamespace</c>) used to derive
/// Durable Object IDs and obtain stubs for communicating with individual Durable Object instances.
/// </summary>
public sealed class CfDurableObjectNamespace : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectNamespace</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfDurableObjectNamespace(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectNamespace</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfDurableObjectNamespace(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Derives a unique <see cref="CfDurableObjectId"/> deterministically from an arbitrary string <paramref name="name"/> (<c>DurableObjectNamespace.idFromName</c>).
    /// </summary>
    /// <param name="name">The application-defined name identifying a specific Durable Object instance within this namespace.</param>
    /// <returns>A <see cref="CfDurableObjectId"/> referring to the named Durable Object instance.</returns>
    /// <remarks>
    /// Calling this method does not instantiate the Durable Object; it is created lazily when accessed through a stub.
    /// </remarks>
    public CfDurableObjectId IdFromName(string name) => new(CfInterop.DoIdFromName(NativeHandle, name));

    /// <summary>
    /// Reconstructs a <see cref="CfDurableObjectId"/> from a 64-digit hexadecimal string previously produced by
    /// <see cref="CfDurableObjectId.ToString"/> (<c>DurableObjectNamespace.idFromString</c>).
    /// </summary>
    /// <param name="hexId">A 64-character hexadecimal Durable Object ID string originating from this same namespace.</param>
    /// <returns>The reconstructed <see cref="CfDurableObjectId"/>.</returns>
    /// <remarks>
    /// Throws an exception if the ID string is invalid or was not created from this <c>DurableObjectNamespace</c>.
    /// </remarks>
    public CfDurableObjectId IdFromString(string hexId) => new(CfInterop.DoIdFromString(NativeHandle, hexId));

    /// <summary>
    /// Creates a new randomly generated, globally unique <see cref="CfDurableObjectId"/> (<c>DurableObjectNamespace.newUniqueId</c>).
    /// </summary>
    /// <param name="jurisdiction">
    /// Optional data-locality jurisdiction restriction (for example, <c>"eu"</c> or <c>"fedramp"</c>)
    /// constraining where the Durable Object may run and store data.
    /// </param>
    /// <returns>A newly generated <see cref="CfDurableObjectId"/>.</returns>
    /// <remarks>
    /// Unlike <see cref="IdFromName"/>, IDs created with <see cref="NewUniqueId"/> avoid a global uniqueness check on first access,
    /// reducing initial request latency. Persist <see cref="CfDurableObjectId.ToString"/> externally to address the same object again later.
    /// </remarks>
    public CfDurableObjectId NewUniqueId(string? jurisdiction = null) => new(CfInterop.DoNewUniqueId(NativeHandle, jurisdiction));

    /// <summary>
    /// Obtains a <see cref="CfDurableObjectStub"/> for sending requests to the Durable Object identified by <paramref name="id"/> (<c>DurableObjectNamespace.get</c>).
    /// </summary>
    /// <param name="id">The Durable Object identifier obtained from <see cref="IdFromName"/>, <see cref="IdFromString"/>, or <see cref="NewUniqueId"/>.</param>
    /// <returns>A <see cref="CfDurableObjectStub"/> client bound to the target Durable Object instance.</returns>
    public CfDurableObjectStub Get(CfDurableObjectId id) => new(CfInterop.DoGetStub(NativeHandle, id.NativeHandle));

    /// <summary>
    /// Obtains a <see cref="CfDurableObjectStub"/> directly from an application-defined <paramref name="name"/> (<c>DurableObjectNamespace.getByName</c>).
    /// </summary>
    /// <param name="name">The name identifying the Durable Object instance within this namespace.</param>
    /// <returns>A <see cref="CfDurableObjectStub"/> client bound to the named Durable Object instance.</returns>
    /// <remarks>
    /// Equivalent to calling <see cref="IdFromName"/> followed by <see cref="Get"/>, returning the stub immediately
    /// without waiting for a network round trip.
    /// </remarks>
    public CfDurableObjectStub GetByName(string name)
    {
        using var id = IdFromName(name);
        return Get(id);
    }

    /// <summary>
    /// Releases the underlying native binding handle associated with this Durable Object namespace.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Wraps a Cloudflare <c>DurableObjectId</c>, a 64-digit hexadecimal identifier referring to a new or existing Durable Object instance.
/// </summary>
public sealed class CfDurableObjectId : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectId</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new instance of <see cref="CfDurableObjectId"/> wrapping an existing JavaScript <c>DurableObjectId</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <c>DurableObjectId</c> object from the Cloudflare Workers runtime.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfDurableObjectId(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectId</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new instance of <see cref="CfDurableObjectId"/> wrapping an existing JavaScript <c>DurableObjectId</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <c>DurableObjectId</c> object from the Cloudflare Workers runtime.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public CfDurableObjectId(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfDurableObjectId(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Gets the name that was used to create this ID via <see cref="CfDurableObjectNamespace.IdFromName"/> or
    /// <see cref="CfDurableObjectNamespace.GetByName"/>, or <see langword="null"/> if the ID has no associated name.
    /// </summary>
    /// <remarks>
    /// Returns <see langword="null"/> when the ID was created with <see cref="CfDurableObjectNamespace.NewUniqueId"/>,
    /// reconstructed with <see cref="CfDurableObjectNamespace.IdFromString"/>, or had a name longer than 1,024 bytes.
    /// </remarks>
    public string? Name => CfInterop.DoIdGetName(NativeHandle);

    /// <summary>
    /// Converts this <see cref="CfDurableObjectId"/> to its 64-digit hexadecimal string representation (<c>DurableObjectId.toString</c>).
    /// </summary>
    /// <returns>
    /// A 64-character hexadecimal string that can be logged, stored externally, or passed back to
    /// <see cref="CfDurableObjectNamespace.IdFromString"/>.
    /// </returns>
    public override string ToString() => CfInterop.DoIdToString(NativeHandle);

    /// <summary>
    /// Releases the underlying native handle associated with this Durable Object ID.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Wraps a Cloudflare <c>DurableObjectStub</c> client used to send HTTP requests to a specific Durable Object instance.
/// </summary>
/// <remarks>
/// Requests sent through a single stub follow E-order semantics. If an exception breaks a stub,
/// create a new stub from <see cref="CfDurableObjectNamespace"/> to continue communicating with the Durable Object.
/// </remarks>
public sealed class CfDurableObjectStub : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectStub</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfDurableObjectStub(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectStub</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfDurableObjectStub(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Forwards an HTTP <paramref name="request"/> to the Durable Object's <c>fetch</c> handler (<c>DurableObjectStub.fetch</c>).
    /// </summary>
    /// <param name="request">The request to dispatch to the Durable Object.</param>
    /// <returns>A task that resolves to the <see cref="CfResponse"/> returned by the Durable Object.</returns>
    public async Task<CfResponse> FetchAsync(CfRequest request)
        => new(await CfInterop.ServiceFetchRequestAsync(NativeHandle, request.NativeHandle).ConfigureAwait(false));

    /// <summary>
    /// Sends an HTTP request to the Durable Object's <c>fetch</c> handler using the specified URL and optional request initialization (<c>DurableObjectStub.fetch</c>).
    /// </summary>
    /// <param name="url">The request URL passed to the Durable Object (the hostname is ignored for routing but visible to the object).</param>
    /// <param name="init">Optional HTTP method, headers, and body configuration. Defaults to <c>GET</c> when omitted.</param>
    /// <returns>A task that resolves to the <see cref="CfResponse"/> returned by the Durable Object.</returns>
    public async Task<CfResponse> FetchAsync(string url, CfFetchInit? init = null)
        => new(await CfInterop.ServiceFetchUrlAsync(
            NativeHandle,
            url,
            init?.Method ?? "GET",
            init?.Headers?.NativeHandle,
            init?.TextBody,
            init?.BytesBody).ConfigureAwait(false));

    /// <summary>
    /// Releases the underlying native handle associated with this Durable Object stub.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Wraps a Durable Object's runtime context (<c>DurableObjectState</c>, commonly named <c>ctx</c>),
/// providing access to the object's identity, transactional storage, concurrency control, background work,
/// and WebSocket Hibernation APIs.
/// </summary>
public sealed class CfDurableObjectState : IDisposable
{
    private CfDurableObjectId? _id;
    private CfDurableObjectStorage? _storage;
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectState</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new instance of <see cref="CfDurableObjectState"/> wrapping an existing JavaScript <c>DurableObjectState</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <c>DurableObjectState</c> object provided by the Cloudflare Workers runtime.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfDurableObjectState(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectState</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new instance of <see cref="CfDurableObjectState"/> wrapping an existing JavaScript <c>DurableObjectState</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <c>DurableObjectState</c> object provided by the Cloudflare Workers runtime.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public CfDurableObjectState(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfDurableObjectState(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Gets the unique <see cref="CfDurableObjectId"/> of this Durable Object instance (<c>DurableObjectState.id</c>).
    /// </summary>
    public CfDurableObjectId Id => _id ??= new CfDurableObjectId(CfInterop.DoStateGetId(NativeHandle));

    /// <summary>
    /// Gets the persistent transactional storage interface for this Durable Object instance (<c>DurableObjectState.storage</c>).
    /// </summary>
    public CfDurableObjectStorage Storage => _storage ??= new CfDurableObjectStorage(CfInterop.DoStateGetStorage(NativeHandle));

    /// <summary>
    /// Registers a background <paramref name="task"/> with the runtime to keep the Durable Object alive
    /// until the task settles or up to 15 minutes, whichever comes first (<c>DurableObjectState.waitUntil</c>).
    /// </summary>
    /// <param name="task">The asynchronous work to run without delaying the current request or RPC response.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="task"/> is <see langword="null"/>.</exception>
    public void WaitUntil(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var deferred = CfInterop.DoStateWaitUntilDeferred(NativeHandle);
        _ = CfExecutionContext.SettleDeferredAsync(task, deferred);
    }

    /// <summary>
    /// Executes an asynchronous <paramref name="callback"/> while blocking any other events from being delivered
    /// to this Durable Object until the callback completes (<c>DurableObjectState.blockConcurrencyWhile</c>).
    /// </summary>
    /// <param name="callback">The asynchronous initialization or critical-section delegate to execute exclusively.</param>
    /// <returns>A task that completes when <paramref name="callback"/> finishes and event delivery resumes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="callback"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Commonly used during Durable Object construction to initialize state or run schema migrations before any requests are processed.
    /// A 30-second timeout applies to mitigate deadlocks; if the callback throws an unhandled exception or exceeds the timeout,
    /// the Durable Object is terminated and reset.
    /// </remarks>
    public Task BlockConcurrencyWhileAsync(Func<Task> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return CfInterop.DoStateBlockConcurrencyWhileAsync(NativeHandle, deferred =>
        {
            _ = CfExecutionContext.SettleDeferredAsync(callback(), deferred);
        });
    }

    /// <summary>
    /// Accepts a server-side WebSocket under the WebSocket Hibernation API and attaches it to this Durable Object (<c>DurableObjectState.acceptWebSocket</c>).
    /// </summary>
    /// <param name="webSocket">The server-side <see cref="CfWebSocket"/> to accept and manage for hibernation.</param>
    /// <param name="tags">
    /// Optional tags used to filter attached sockets via <see cref="GetWebSockets"/>.
    /// At most 10 tags may be associated with a WebSocket, each up to 256 characters long.
    /// </param>
    /// <remarks>
    /// The WebSocket Hibernation API allows the Durable Object to be evicted from memory while keeping WebSockets connected.
    /// Incoming messages and close events are delivered to the Durable Object's <c>webSocketMessage</c> and <c>webSocketClose</c> handlers;
    /// do not call the standard <c>webSocket.accept()</c> separately. Up to 32,768 WebSocket connections are permitted per Durable Object.
    /// </remarks>
    public void AcceptWebSocket(CfWebSocket webSocket, params string[] tags)
        => CfInterop.DoStateAcceptWebSocket(NativeHandle, webSocket.NativeHandle, tags.Length == 0 ? null : tags);

    /// <summary>
    /// Returns the list of connected WebSockets currently attached to this Durable Object via <see cref="AcceptWebSocket"/> (<c>DurableObjectState.getWebSockets</c>).
    /// </summary>
    /// <param name="tag">
    /// Optional tag filter; when specified, only WebSockets accepted with this tag are returned.
    /// </param>
    /// <returns>A read-only list of attached <see cref="CfWebSocket"/> instances.</returns>
    /// <remarks>
    /// Disconnected WebSockets are excluded, though sockets in the <c>CLOSING</c> ready state may still be returned
    /// until the close handshake completes or disconnect is detected.
    /// </remarks>
    public IReadOnlyList<CfWebSocket> GetWebSockets(string? tag = null)
    {
        var raw = CfInterop.DoStateGetWebSockets(NativeHandle, tag);
        var list = new List<CfWebSocket>(raw.Length);
        foreach (var item in raw)
        {
            list.Add(new CfWebSocket(item));
        }
        return list;
    }

    /// <summary>
    /// Releases the underlying native handles associated with this state, its <see cref="Id"/>, and its <see cref="Storage"/>.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _id?.Dispose();
        _storage?.Dispose();
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Materialized query result returned by <see cref="CfDurableObjectSqlStorage.Exec"/>,
/// corresponding to the consumed output and metrics of a Cloudflare <c>SqlStorageCursor</c>.
/// </summary>
public sealed class CfDurableObjectSqlResult
{
    /// <summary>
    /// Gets the column names of the query result in the order they appear in each row (<c>SqlStorageCursor.columnNames</c>).
    /// </summary>
    public IReadOnlyList<string> ColumnNames { get; init; } = [];

    /// <summary>
    /// Gets the number of rows read as part of executing the SQL query (<c>SqlStorageCursor.rowsRead</c>).
    /// </summary>
    public long RowsRead { get; init; }

    /// <summary>
    /// Gets the number of rows written as part of executing the SQL query (<c>SqlStorageCursor.rowsWritten</c>).
    /// </summary>
    public long RowsWritten { get; init; }

    /// <summary>
    /// Gets all rows returned by the SQL query as JSON objects (<c>SqlStorageCursor.toArray()</c>).
    /// </summary>
    public IReadOnlyList<JsonElement> Rows { get; init; } = [];

    /// <summary>
    /// Deserializes all rows in <see cref="Rows"/> into instances of <typeparamref name="T"/>
    /// using the specified <paramref name="jsonTypeInfo"/>.
    /// </summary>
    /// <typeparam name="T">The target row type.</typeparam>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to deserialize each row.</param>
    /// <returns>A list of non-null deserialized row instances.</returns>
    public List<T> DeserializeRows<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var list = new List<T>(Rows.Count);
        foreach (var row in Rows)
        {
            var item = row.Deserialize(jsonTypeInfo);
            if (item is not null) list.Add(item);
        }
        return list;
    }

    /// <summary>
    /// Deserializes all rows in <see cref="Rows"/> into instances of <typeparamref name="T"/>
    /// using the registered <see cref="CfJson"/> serializer context.
    /// </summary>
    /// <typeparam name="T">The target row type.</typeparam>
    /// <returns>A list of non-null deserialized row instances.</returns>
    public List<T> DeserializeRows<T>()
        => DeserializeRows(CfJson.GetRequiredTypeInfo<T>());

    internal static CfDurableObjectSqlResult FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var columnNames = new List<string>();
        if (root.TryGetProperty("columnNames", out var colsEl) && colsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in colsEl.EnumerateArray())
            {
                if (c.ValueKind == JsonValueKind.String)
                {
                    columnNames.Add(c.GetString() ?? string.Empty);
                }
            }
        }

        var rows = new List<JsonElement>();
        if (root.TryGetProperty("rows", out var rowsEl) && rowsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in rowsEl.EnumerateArray())
            {
                rows.Add(row.Clone());
            }
        }

        return new CfDurableObjectSqlResult
        {
            ColumnNames = columnNames,
            RowsRead = root.TryGetProperty("rowsRead", out var rr) && rr.TryGetInt64(out var rrV) ? rrV : 0,
            RowsWritten = root.TryGetProperty("rowsWritten", out var rw) && rw.TryGetInt64(out var rwV) ? rwV : 0,
            Rows = rows,
        };
    }
}

/// <summary>
/// Embedded synchronous SQLite storage (<c>SqlStorage</c>, accessed via <c>state.storage.sql</c>) for SQLite-backed Durable Objects.
/// </summary>
/// <remarks>
/// SQL API methods are only supported on Durable Object classes configured with the SQLite storage backend
/// and will throw an error if invoked on a legacy KV-backed Durable Object class.
/// </remarks>
public sealed class CfDurableObjectSqlStorage
{
    private readonly HostHandle _storageHandle;

    internal CfDurableObjectSqlStorage(HostHandle storageHandle)
    {
        _storageHandle = storageHandle;
    }

    /// <summary>
    /// Gets the current size of the embedded SQLite database in bytes (<c>SqlStorage.databaseSize</c>).
    /// </summary>
    public long DatabaseSize => (long)CfInterop.DoSqlGetDatabaseSize(_storageHandle);

    /// <summary>
    /// Synchronously executes one or more SQL statements against the Durable Object's embedded SQLite database (<c>SqlStorage.exec</c>).
    /// </summary>
    /// <param name="sql">
    /// The SQL query string to execute, optionally containing <c>?</c> parameter placeholders.
    /// Multiple statements may be separated by semicolons; bindings and the returned rows apply to the last statement.
    /// </param>
    /// <param name="bindings">Optional positional parameter values corresponding to <c>?</c> placeholders in <paramref name="sql"/>.</param>
    /// <returns>
    /// A <see cref="CfDurableObjectSqlResult"/> containing the materialized rows, column names, and read/write row counts.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="sql"/> is <see langword="null"/>, empty, or whitespace.</exception>
    /// <remarks>
    /// Transaction control statements such as <c>BEGIN TRANSACTION</c> or <c>SAVEPOINT</c> cannot be executed via <c>sql.exec()</c>.
    /// </remarks>
    public CfDurableObjectSqlResult Exec(string sql, params object?[] bindings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        var paramsJson = SqlParameterSerializer.SerializeParameters(bindings);
        var json = CfInterop.DoSqlExecJson(_storageHandle, sql, paramsJson);
        return CfDurableObjectSqlResult.FromJson(json);
    }

    /// <summary>
    /// Executes a SQL query and returns the first row as a <see cref="JsonElement"/>, or <see langword="null"/> if no rows are returned.
    /// </summary>
    /// <param name="sql">The SQL query string to execute.</param>
    /// <param name="bindings">Optional positional parameter values corresponding to <c>?</c> placeholders in <paramref name="sql"/>.</param>
    /// <returns>The first returned row, or <see langword="null"/> if the query produced zero rows.</returns>
    public JsonElement? FirstOrDefault(string sql, params object?[] bindings)
    {
        var result = Exec(sql, bindings);
        return result.Rows.Count > 0 ? result.Rows[0] : null;
    }

    /// <summary>
    /// Executes a SQL query and deserializes the first returned row using <paramref name="jsonTypeInfo"/>,
    /// throwing <see cref="SharpFlareException"/> if zero rows are returned.
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the row into.</typeparam>
    /// <param name="sql">The SQL query string to execute.</param>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to deserialize the row.</param>
    /// <param name="bindings">Optional positional parameter values corresponding to <c>?</c> placeholders in <paramref name="sql"/>.</param>
    /// <returns>The deserialized row instance.</returns>
    /// <exception cref="SharpFlareException">Thrown when the query returns zero rows.</exception>
    public T? One<T>(string sql, JsonTypeInfo<T> jsonTypeInfo, params object?[] bindings)
    {
        var result = Exec(sql, bindings);
        if (result.Rows.Count == 0)
        {
            throw new SharpFlareException("Durable Object SQL query returned zero rows.");
        }
        return result.Rows[0].Deserialize(jsonTypeInfo);
    }

    /// <summary>
    /// Executes a SQL query and deserializes the first returned row using the registered <see cref="CfJson"/> serializer context,
    /// throwing <see cref="SharpFlareException"/> if zero rows are returned.
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the row into.</typeparam>
    /// <param name="sql">The SQL query string to execute.</param>
    /// <param name="bindings">Optional positional parameter values corresponding to <c>?</c> placeholders in <paramref name="sql"/>.</param>
    /// <returns>The deserialized row instance.</returns>
    /// <exception cref="SharpFlareException">Thrown when the query returns zero rows.</exception>
    public T? One<T>(string sql, params object?[] bindings)
        => One(sql, CfJson.GetRequiredTypeInfo<T>(), bindings);
}

/// <summary>
/// Wraps a Durable Object's persistent transactional storage (<c>DurableObjectStorage</c>),
/// including key-value operations, embedded SQLite (<see cref="Sql"/>), and the Alarms API.
/// </summary>
public sealed class CfDurableObjectStorage : IDisposable
{
    private CfDurableObjectSqlStorage? _sql;
    private bool _disposed;

    internal HostHandle NativeHandle { get; }

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectStorage</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle => NativeHandle;
#else
    /// <summary>
    /// Gets the underlying JavaScript <c>DurableObjectStorage</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
#endif

    internal CfDurableObjectStorage(HostHandle handle)
    {
        NativeHandle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    /// <summary>
    /// Gets the embedded synchronous SQLite database API (<c>state.storage.sql</c>) for SQLite-backed Durable Objects.
    /// </summary>
    public CfDurableObjectSqlStorage Sql => _sql ??= new CfDurableObjectSqlStorage(NativeHandle);

    /// <summary>
    /// Retrieves the stored value for <paramref name="key"/> as a raw JSON string (<c>DurableObjectStorage.get</c>).
    /// </summary>
    /// <param name="key">The key to look up in Durable Object storage.</param>
    /// <returns>
    /// A task that resolves to the JSON-serialized value, or <see langword="null"/> if the key does not exist.
    /// </returns>
    public Task<string?> GetRawJsonAsync(string key) => CfInterop.DoStorageGetJsonAsync(NativeHandle, key);

    /// <summary>
    /// Retrieves the stored string value for <paramref name="key"/> (<c>DurableObjectStorage.get</c>).
    /// </summary>
    /// <param name="key">The key to look up in Durable Object storage.</param>
    /// <returns>
    /// A task that resolves to the stored string value, or <see langword="null"/> if the key does not exist.
    /// </returns>
    public async Task<string?> GetStringAsync(string key)
    {
        var json = await GetRawJsonAsync(key).ConfigureAwait(false);
        return json is null ? null : SharpFlareJson.ReadStringValue(json);
    }

    /// <summary>
    /// Retrieves and deserializes the stored value for <paramref name="key"/> using <paramref name="jsonTypeInfo"/> (<c>DurableObjectStorage.get</c>).
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the stored value into.</typeparam>
    /// <param name="key">The key to look up in Durable Object storage.</param>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to deserialize the value.</param>
    /// <returns>
    /// A task that resolves to the deserialized value, or <see langword="default"/> if the key does not exist.
    /// </returns>
    public async Task<T?> GetAsync<T>(string key, JsonTypeInfo<T> jsonTypeInfo)
    {
        var json = await GetRawJsonAsync(key).ConfigureAwait(false);
        return json is null ? default : JsonSerializer.Deserialize(json, jsonTypeInfo);
    }

    /// <summary>
    /// Retrieves and deserializes the stored value for <paramref name="key"/> using the registered <see cref="CfJson"/> serializer context (<c>DurableObjectStorage.get</c>).
    /// </summary>
    /// <typeparam name="T">The target type to deserialize the stored value into.</typeparam>
    /// <param name="key">The key to look up in Durable Object storage.</param>
    /// <returns>
    /// A task that resolves to the deserialized value, or <see langword="default"/> if the key does not exist.
    /// </returns>
    public Task<T?> GetAsync<T>(string key)
        => GetAsync(key, CfJson.GetRequiredTypeInfo<T>());

    /// <summary>
    /// Retrieves multiple keys in a single storage operation (<c>DurableObjectStorage.get(keys)</c>).
    /// </summary>
    /// <param name="keys">The keys to fetch. Cloudflare Durable Object storage supports up to 128 keys per batch call.</param>
    /// <returns>
    /// A task that resolves to a dictionary mapping each found key to its JSON value; missing keys are omitted.
    /// </returns>
    public async Task<IReadOnlyDictionary<string, JsonElement>> GetManyAsync(params string[] keys)
    {
        if (keys.Length == 0) return new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var json = await CfInterop.DoStorageGetManyJsonAsync(NativeHandle, keys).ConfigureAwait(false);
        return ParseJsonObjectMap(json);
    }

    /// <summary>
    /// Stores a pre-serialized JSON value under <paramref name="key"/> (<c>DurableObjectStorage.put</c>).
    /// </summary>
    /// <param name="key">The key under which to store the value.</param>
    /// <param name="rawJson">The raw JSON representation of the value to persist.</param>
    /// <returns>A task that completes when the write is accepted by Durable Object storage.</returns>
    public Task PutRawJsonAsync(string key, string rawJson) => CfInterop.DoStoragePutJsonAsync(NativeHandle, key, rawJson);

    /// <summary>
    /// Stores a string value under <paramref name="key"/> (<c>DurableObjectStorage.put</c>).
    /// </summary>
    /// <param name="key">The key under which to store the string.</param>
    /// <param name="value">The string value to persist.</param>
    /// <returns>A task that completes when the write is accepted by Durable Object storage.</returns>
    public Task PutStringAsync(string key, string value)
        => PutRawJsonAsync(key, SharpFlareJson.WriteString(value));

    /// <summary>
    /// Serializes <paramref name="value"/> using <paramref name="jsonTypeInfo"/> and stores it under <paramref name="key"/> (<c>DurableObjectStorage.put</c>).
    /// </summary>
    /// <typeparam name="T">The type of value to serialize and store.</typeparam>
    /// <param name="key">The key under which to store the value.</param>
    /// <param name="value">The value to serialize and persist.</param>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to serialize <paramref name="value"/>.</param>
    /// <returns>A task that completes when the write is accepted by Durable Object storage.</returns>
    public Task PutAsync<T>(string key, T value, JsonTypeInfo<T> jsonTypeInfo)
        => PutRawJsonAsync(key, JsonSerializer.Serialize(value, jsonTypeInfo));

    /// <summary>
    /// Serializes <paramref name="value"/> using the registered <see cref="CfJson"/> serializer context and stores it under <paramref name="key"/> (<c>DurableObjectStorage.put</c>).
    /// </summary>
    /// <typeparam name="T">The type of value to serialize and store.</typeparam>
    /// <param name="key">The key under which to store the value.</param>
    /// <param name="value">The value to serialize and persist.</param>
    /// <returns>A task that completes when the write is accepted by Durable Object storage.</returns>
    public Task PutAsync<T>(string key, T value)
        => PutAsync(key, value, CfJson.GetRequiredTypeInfo<T>());

    /// <summary>
    /// Atomically stores multiple key-value entries whose values are pre-serialized JSON strings (<c>DurableObjectStorage.put(entries)</c>).
    /// </summary>
    /// <param name="entries">
    /// A dictionary mapping storage keys to raw JSON value strings. Supports up to 128 key-value pairs per call.
    /// </param>
    /// <returns>A task that completes when all entries are accepted by Durable Object storage.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is <see langword="null"/>.</exception>
    public Task PutManyRawJsonAsync(IReadOnlyDictionary<string, string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0) return Task.CompletedTask;

        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var kv in entries)
            {
                writer.WritePropertyName(kv.Key);
                writer.WriteRawValue(kv.Value);
            }
            writer.WriteEndObject();
        }
        return CfInterop.DoStoragePutManyJsonAsync(NativeHandle, Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>
    /// Deletes a single key and its associated value from Durable Object storage (<c>DurableObjectStorage.delete(key)</c>).
    /// </summary>
    /// <param name="key">The key to delete.</param>
    /// <returns>
    /// A task that resolves to <see langword="true"/> if the key existed and was deleted, or <see langword="false"/> if it did not exist.
    /// </returns>
    public Task<bool> DeleteAsync(string key) => CfInterop.DoStorageDeleteAsync(NativeHandle, key);

    /// <summary>
    /// Deletes multiple keys and their associated values from Durable Object storage (<c>DurableObjectStorage.delete(keys)</c>).
    /// </summary>
    /// <param name="keys">The keys to delete. Supports up to 128 keys per call.</param>
    /// <returns>A task that resolves to the count of key-value pairs that existed and were deleted.</returns>
    public Task<int> DeleteManyAsync(params string[] keys)
        => keys.Length == 0 ? Task.FromResult(0) : CfInterop.DoStorageDeleteManyAsync(NativeHandle, keys);

    /// <summary>
    /// Deletes all stored data for this Durable Object, effectively deallocating its storage (<c>DurableObjectStorage.deleteAll</c>).
    /// </summary>
    /// <returns>A task that completes when all data has been deleted.</returns>
    /// <remarks>
    /// For SQLite-backed Durable Objects, this atomically deletes the entire embedded SQLite database (both SQL tables and key-value data).
    /// On Workers with compatibility dates prior to <c>2026-02-24</c> (without the <c>delete_all_deletes_alarm</c> flag),
    /// active alarms are not deleted and must be cleared separately via <see cref="DeleteAlarmAsync"/>.
    /// </remarks>
    public Task DeleteAllAsync() => CfInterop.DoStorageDeleteAllAsync(NativeHandle);

    /// <summary>
    /// Lists key-value pairs stored in this Durable Object in UTF-8 lexicographical order (<c>DurableObjectStorage.list</c>).
    /// </summary>
    /// <param name="prefix">Optional prefix restricting results to keys beginning with this string.</param>
    /// <param name="limit">Optional maximum number of key-value pairs to return.</param>
    /// <param name="reverse">
    /// When <see langword="true"/>, returns results in descending order instead of the default ascending order.
    /// </param>
    /// <returns>A task that resolves to a dictionary of matching keys and their JSON values.</returns>
    /// <remarks>
    /// Calling <see cref="ListAsync"/> without <paramref name="limit"/> or <paramref name="prefix"/> loads all key-value data
    /// into the Durable Object's memory; use <paramref name="limit"/> when storage may be large.
    /// </remarks>
    public async Task<IReadOnlyDictionary<string, JsonElement>> ListAsync(string? prefix = null, int? limit = null, bool reverse = false)
    {
        var json = await CfInterop.DoStorageListJsonAsync(NativeHandle, prefix, limit, reverse).ConfigureAwait(false);
        return ParseJsonObjectMap(json);
    }

    /// <summary>
    /// Gets the currently scheduled alarm time for this Durable Object, if one is set (<c>DurableObjectStorage.getAlarm</c>).
    /// </summary>
    /// <returns>
    /// A task that resolves to the scheduled alarm <see cref="DateTimeOffset"/> (UTC),
    /// or <see langword="null"/> if no alarm is currently scheduled.
    /// </returns>
    /// <remarks>
    /// If called while an alarm handler is already executing, returns <see langword="null"/> unless
    /// <see cref="SetAlarmAsync"/> or <see cref="SetAlarmAfterAsync"/> has been called since the handler started.
    /// </remarks>
    public async Task<DateTimeOffset?> GetAlarmAsync()
    {
        var ms = await CfInterop.DoStorageGetAlarmAsync(NativeHandle).ConfigureAwait(false);
        return ms.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms.Value) : null;
    }

    /// <summary>
    /// Schedules the Durable Object's alarm to wake up and invoke its <c>alarm()</c> handler at <paramref name="scheduledTime"/> (<c>DurableObjectStorage.setAlarm</c>).
    /// </summary>
    /// <param name="scheduledTime">The absolute time at which the alarm should fire (converted to milliseconds since the Unix epoch).</param>
    /// <returns>A task that completes when the alarm has been scheduled.</returns>
    /// <remarks>
    /// Each Durable Object can have only one scheduled alarm at a time; calling this method overrides any previously scheduled alarm.
    /// Alarms guarantee at-least-once execution and are automatically retried with exponential backoff if the handler throws.
    /// </remarks>
    public Task SetAlarmAsync(DateTimeOffset scheduledTime)
        => CfInterop.DoStorageSetAlarmAsync(NativeHandle, scheduledTime.ToUnixTimeMilliseconds());

    /// <summary>
    /// Schedules the Durable Object's alarm to fire after the specified relative <paramref name="delay"/> from <see cref="DateTimeOffset.UtcNow"/> (<c>DurableObjectStorage.setAlarm</c>).
    /// </summary>
    /// <param name="delay">The relative duration to wait before firing the alarm.</param>
    /// <returns>A task that completes when the alarm has been scheduled.</returns>
    /// <remarks>
    /// Overrides any previously scheduled alarm on this Durable Object.
    /// </remarks>
    public Task SetAlarmAfterAsync(TimeSpan delay)
        => SetAlarmAsync(DateTimeOffset.UtcNow + delay);

    /// <summary>
    /// Cancels the currently scheduled alarm for this Durable Object, if one exists (<c>DurableObjectStorage.deleteAlarm</c>).
    /// </summary>
    /// <returns>A task that completes when the alarm has been unset.</returns>
    /// <remarks>
    /// Does not stop an <c>alarm()</c> handler that is already executing, though calling it inside the handler may prevent retries on a best-effort basis.
    /// </remarks>
    public Task DeleteAlarmAsync() => CfInterop.DoStorageDeleteAlarmAsync(NativeHandle);

    /// <summary>
    /// Releases the underlying native handle associated with this Durable Object storage instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }

    private static Dictionary<string, JsonElement> ParseJsonObjectMap(string json)
    {
        var dict = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                dict[prop.Name] = prop.Value.Clone();
            }
        }
        return dict;
    }
}
