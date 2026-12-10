#if !NETWASM
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare.Testing;

/// <summary>
/// In-memory test double for Cloudflare Durable Objects <c>DurableObjectState</c> (<see cref="CfDurableObjectState"/>),
/// <c>DurableObjectStorage</c> (<see cref="CfDurableObjectStorage"/>), and SQLite-backed <c>SqlStorage</c> (<see cref="CfDurableObjectSqlStorage"/>).
/// </summary>
/// <remarks>
/// Simulates per-object key-value storage, alarm scheduling (<see cref="ScheduledAlarm"/>),
/// Hibernatable WebSocket tracking (<see cref="CfDurableObjectState.AcceptWebSocket"/> / <see cref="CfDurableObjectState.GetWebSockets"/>),
/// <see cref="CfDurableObjectState.WaitUntil"/> task recording, and programmable SQLite <c>storage.sql.exec()</c> rules
/// for desktop .NET unit tests.
/// </remarks>
public sealed class FakeCfDurableObjectState
{
    private sealed record SqlRule(Func<string, IReadOnlyList<object?>, bool> Predicate, Func<string, IReadOnlyList<object?>, FakeD1Response> Handler);

    private readonly ConcurrentDictionary<string, string> _kvJson = new(StringComparer.Ordinal);
    private readonly List<FakeD1ExecutedStatement> _executedSql = [];
    private readonly List<SqlRule> _sqlRules = [];
    private readonly List<Task> _waitUntilTasks = [];
    private readonly List<(CfWebSocket Socket, string[] Tags)> _webSockets = [];

    /// <summary>
    /// Gets the 64-character hexadecimal Durable Object identifier exposed by <see cref="CfDurableObjectId.ToString"/> (<c>state.id.toString()</c>).
    /// </summary>
    public string HexId { get; }

    /// <summary>
    /// Gets the optional name used to derive this Durable Object's ID via <see cref="CfDurableObjectNamespace.IdFromName"/>,
    /// exposed by <see cref="CfDurableObjectId.Name"/> (<c>state.id.name</c>).
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// Gets the currently scheduled alarm timestamp for this Durable Object, or <see langword="null"/> if no alarm is set.
    /// </summary>
    /// <remarks>
    /// Updated by <see cref="CfDurableObjectStorage.SetAlarmAsync"/>, <see cref="CfDurableObjectStorage.SetAlarmAfterAsync"/>,
    /// and <see cref="CfDurableObjectStorage.DeleteAlarmAsync"/>, and read by <see cref="CfDurableObjectStorage.GetAlarmAsync"/>.
    /// </remarks>
    public DateTimeOffset? ScheduledAlarm { get; private set; }

    /// <summary>
    /// Gets or sets the synthetic SQLite database size in bytes returned by <see cref="CfDurableObjectSqlStorage.DatabaseSize"/> (<c>storage.sql.databaseSize</c>).
    /// </summary>
    public long DatabaseSize { get; set; }

    /// <summary>
    /// Gets a thread-safe snapshot of all SQL statements and bound parameters executed through <see cref="CfDurableObjectSqlStorage"/> (<c>storage.sql.exec()</c>).
    /// </summary>
    public IReadOnlyList<FakeD1ExecutedStatement> ExecutedSql
    {
        get { lock (_executedSql) { return [.. _executedSql]; } }
    }

    /// <summary>
    /// Initializes a new instance of <see cref="FakeCfDurableObjectState"/>.
    /// </summary>
    /// <param name="hexId">The hexadecimal Durable Object identifier (typically 64 lowercase hex characters).</param>
    /// <param name="name">The optional name used when the Durable Object was addressed via <c>idFromName()</c>.</param>
    public FakeCfDurableObjectState(string hexId, string? name = null)
    {
        HexId = hexId;
        Name = name;
    }

    /// <summary>
    /// Registers a programmable response rule for SQL statements executed via <see cref="CfDurableObjectSqlStorage.Exec"/> (<c>storage.sql.exec()</c>).
    /// </summary>
    /// <param name="predicate">A predicate receiving the SQL text and decoded bound parameters that returns <see langword="true"/> when this rule should handle the query.</param>
    /// <param name="handler">A callback producing the <see cref="FakeD1Response"/> (rows and change counts) returned as a <see cref="CfDurableObjectSqlResult"/>.</param>
    /// <returns>This <see cref="FakeCfDurableObjectState"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// Rules are evaluated in reverse registration order so that more recently registered rules override earlier ones.
    /// If no rule matches, an empty <see cref="FakeD1Response"/> is returned.
    /// </remarks>
    public FakeCfDurableObjectState OnSqlExec(
        Func<string, IReadOnlyList<object?>, bool> predicate,
        Func<string, IReadOnlyList<object?>, FakeD1Response> handler)
    {
        _sqlRules.Add(new SqlRule(predicate, handler));
        return this;
    }

    /// <summary>
    /// Registers a programmable response rule for <see cref="CfDurableObjectSqlStorage.Exec"/> statements whose SQL text contains <paramref name="sqlContains"/> (case-insensitive).
    /// </summary>
    /// <param name="sqlContains">A substring matched case-insensitively against the executed SQL statement.</param>
    /// <param name="handler">A callback receiving the SQL text and decoded bound parameters and returning a <see cref="FakeD1Response"/>.</param>
    /// <returns>This <see cref="FakeCfDurableObjectState"/> instance for fluent chaining.</returns>
    public FakeCfDurableObjectState OnSqlExec(string sqlContains, Func<string, IReadOnlyList<object?>, FakeD1Response> handler)
        => OnSqlExec((sql, _) => sql.Contains(sqlContains, StringComparison.OrdinalIgnoreCase), handler);

    internal string? StorageGetJson(string key) => _kvJson.TryGetValue(key, out var json) ? json : null;

    internal string StorageGetManyJson(string[] keys)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            foreach (var key in keys)
            {
                if (_kvJson.TryGetValue(key, out var raw))
                {
                    w.WritePropertyName(key);
                    w.WriteRawValue(raw);
                }
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal void StoragePutJson(string key, string jsonValue) => _kvJson[key] = jsonValue;

    internal void StoragePutManyJson(string entriesJson)
    {
        using var doc = JsonDocument.Parse(entriesJson);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                _kvJson[prop.Name] = prop.Value.GetRawText();
            }
        }
    }

    internal bool StorageDelete(string key) => _kvJson.TryRemove(key, out _);

    internal int StorageDeleteMany(string[] keys)
    {
        var count = 0;
        foreach (var k in keys)
        {
            if (_kvJson.TryRemove(k, out _)) count++;
        }
        return count;
    }

    internal void StorageDeleteAll() => _kvJson.Clear();

    internal string StorageListJson(string? prefix, int? limit, bool reverse)
    {
        IEnumerable<KeyValuePair<string, string>> query = _kvJson
            .Where(kv => prefix is null || kv.Key.StartsWith(prefix, StringComparison.Ordinal));

        query = reverse
            ? query.OrderByDescending(kv => kv.Key, StringComparer.Ordinal)
            : query.OrderBy(kv => kv.Key, StringComparer.Ordinal);

        if (limit.HasValue) query = query.Take(limit.Value);

        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            foreach (var kv in query)
            {
                w.WritePropertyName(kv.Key);
                w.WriteRawValue(kv.Value);
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal double? GetAlarmMs() => ScheduledAlarm?.ToUnixTimeMilliseconds();
    internal void SetAlarmMs(double ms) => ScheduledAlarm = DateTimeOffset.FromUnixTimeMilliseconds((long)ms);
    internal void DeleteAlarm() => ScheduledAlarm = null;

    internal void TrackWaitUntil(Task task)
    {
        lock (_waitUntilTasks) { _waitUntilTasks.Add(task); }
    }

    internal void AcceptWebSocket(DesktopJsHandle wsHandle, string[]? tags)
    {
        _webSockets.Add((new CfWebSocket(wsHandle), tags ?? Array.Empty<string>()));
    }

    internal DesktopJsHandle[] GetWebSockets(string? tag)
    {
        return _webSockets
            .Where(item => tag is null || item.Tags.Contains(tag, StringComparer.Ordinal))
            .Select(item => item.Socket.NativeHandle)
            .ToArray();
    }

    internal string SqlExecJson(string sql, string paramsJson)
    {
        var parameters = FakeCfD1Database.DecodeParamsJson(paramsJson);
        lock (_executedSql)
        {
            _executedSql.Add(new FakeD1ExecutedStatement(sql, paramsJson, parameters));
        }

        FakeD1Response? resp = null;
        for (var i = _sqlRules.Count - 1; i >= 0; i--)
        {
            if (_sqlRules[i].Predicate(sql, parameters))
            {
                resp = _sqlRules[i].Handler(sql, parameters);
                break;
            }
        }
        resp ??= new FakeD1Response();

        var cols = resp.Rows.Count > 0 ? resp.Rows[0].Keys.ToList() : [];
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            w.WriteStartArray("columnNames"u8);
            foreach (var c in cols) w.WriteStringValue(c);
            w.WriteEndArray();
            w.WriteNumber("rowsRead"u8, resp.Rows.Count);
            w.WriteNumber("rowsWritten"u8, resp.Changes);
            w.WriteStartArray("rows"u8);
            foreach (var r in resp.Rows)
            {
                FakeCfD1Database.WriteRowObject(w, r);
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    /// <summary>
    /// Creates a <see cref="CfDurableObjectState"/> runtime wrapper backed by this in-memory test state.
    /// </summary>
    /// <returns>A <see cref="CfDurableObjectState"/> backed by this <see cref="FakeCfDurableObjectState"/>.</returns>
    public CfDurableObjectState Build() => new(new DesktopJsHandle(this));
}

internal sealed class DesktopDoIdState
{
    public string HexId { get; }
    public string? Name { get; }

    public DesktopDoIdState(string hexId, string? name)
    {
        HexId = hexId;
        Name = name;
    }
}

internal sealed class DesktopDoStubState
{
    public FakeCfDurableObjectNamespace Namespace { get; }
    public DesktopDoIdState Id { get; }

    public DesktopDoStubState(FakeCfDurableObjectNamespace ns, DesktopDoIdState id)
    {
        Namespace = ns;
        Id = id;
    }
}

/// <summary>
/// In-memory test double for Cloudflare Workers <c>DurableObjectNamespace</c> (<see cref="CfDurableObjectNamespace"/>)
/// that instantiates and dispatches to real C# <see cref="DurableObjectBase"/> subclasses in desktop .NET unit tests.
/// </summary>
/// <remarks>
/// Mirrors <see cref="CfDurableObjectNamespace.IdFromName"/> (using a deterministic SHA-256 hex ID),
/// <see cref="CfDurableObjectNamespace.IdFromString"/>, <see cref="CfDurableObjectNamespace.NewUniqueId"/>,
/// stub <c>fetch()</c> dispatch (<see cref="CfDurableObjectStub.FetchAsync(CfRequest)"/>), and alarm invocation (<see cref="TriggerAlarmAsync"/>).
/// Each unique hex ID maps to a single cached <see cref="DurableObjectBase"/> instance and its associated <see cref="FakeCfDurableObjectState"/>.
/// </remarks>
public sealed class FakeCfDurableObjectNamespace
{
    private sealed record Entry(DurableObjectBase Instance, FakeCfDurableObjectState State);

    private readonly Func<DurableObjectBase> _factory;
    private readonly FakeCfEnv _env;
    private readonly ConcurrentDictionary<string, Entry> _instances = new(StringComparer.Ordinal);
    private readonly Action<FakeCfDurableObjectState>? _configureState;

    /// <summary>
    /// Initializes a new instance of <see cref="FakeCfDurableObjectNamespace"/> using a custom factory delegate.
    /// </summary>
    /// <param name="factory">A factory delegate invoked lazily to instantiate a <see cref="DurableObjectBase"/> for each unique Durable Object ID.</param>
    /// <param name="env">Optional <see cref="FakeCfEnv"/> passed to each Durable Object's environment; defaults to an empty <see cref="FakeCfEnv"/> when omitted.</param>
    /// <param name="configureState">Optional callback invoked on each newly created <see cref="FakeCfDurableObjectState"/> before initializing the Durable Object (for example, to register SQL rules or seed storage).</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="factory"/> is <see langword="null"/>.</exception>
    public FakeCfDurableObjectNamespace(
        Func<DurableObjectBase> factory,
        FakeCfEnv? env = null,
        Action<FakeCfDurableObjectState>? configureState = null)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _env = env ?? new FakeCfEnv();
        _configureState = configureState;
    }

    /// <summary>
    /// Creates a <see cref="FakeCfDurableObjectNamespace"/> for a <see cref="DurableObjectBase"/> subclass with a public parameterless constructor.
    /// </summary>
    /// <typeparam name="T">The <see cref="DurableObjectBase"/> implementation type to instantiate.</typeparam>
    /// <param name="env">Optional <see cref="FakeCfEnv"/> passed to each Durable Object instance.</param>
    /// <param name="configureState">Optional callback invoked on each newly created <see cref="FakeCfDurableObjectState"/> before initializing the Durable Object.</param>
    /// <returns>A new <see cref="FakeCfDurableObjectNamespace"/> that creates <typeparamref name="T"/> instances on demand.</returns>
    public static FakeCfDurableObjectNamespace For<T>(
        FakeCfEnv? env = null,
        Action<FakeCfDurableObjectState>? configureState = null)
        where T : DurableObjectBase, new()
        => new(() => new T(), env, configureState);

    internal DesktopDoIdState IdFromName(string name)
    {
        var hex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name))).ToLowerInvariant();
        return new DesktopDoIdState(hex, name);
    }

    internal DesktopDoIdState IdFromString(string hexId) => new(hexId, null);

    internal DesktopDoIdState NewUniqueId() => new(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), null);

    /// <summary>
    /// Gets or creates the <see cref="FakeCfDurableObjectState"/> associated with the Durable Object identified by <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The logical Durable Object name (as passed to <see cref="CfDurableObjectNamespace.IdFromName"/> or <see cref="CfDurableObjectNamespace.GetByName"/>).</param>
    /// <returns>The backing <see cref="FakeCfDurableObjectState"/> for inspecting storage, alarms, or executed SQL.</returns>
    public FakeCfDurableObjectState GetOrCreateStateByName(string name)
    {
        var id = IdFromName(name);
        return GetOrCreateEntry(id).State;
    }

    /// <summary>
    /// Gets or creates the live <see cref="DurableObjectBase"/> instance identified by <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The logical Durable Object name (as passed to <see cref="CfDurableObjectNamespace.IdFromName"/> or <see cref="CfDurableObjectNamespace.GetByName"/>).</param>
    /// <returns>The initialized <see cref="DurableObjectBase"/> instance for <paramref name="name"/>.</returns>
    public DurableObjectBase GetInstanceByName(string name)
    {
        var id = IdFromName(name);
        return GetOrCreateEntry(id).Instance;
    }

    /// <summary>
    /// Simulates Cloudflare Workers Durable Object alarm delivery by invoking <see cref="DurableObjectBase.AlarmAsync"/> on the named instance.
    /// </summary>
    /// <param name="name">The logical Durable Object name whose alarm handler should run.</param>
    /// <returns>A task representing the asynchronous execution of <see cref="DurableObjectBase.AlarmAsync"/>.</returns>
    public Task TriggerAlarmAsync(string name) => GetInstanceByName(name).AlarmAsync();

    internal Task<CfResponse> DispatchFetchAsync(DesktopDoIdState id, CfRequest request)
        => GetOrCreateEntry(id).Instance.FetchAsync(request);

    private Entry GetOrCreateEntry(DesktopDoIdState id)
        => _instances.GetOrAdd(id.HexId, _ =>
        {
            var state = new FakeCfDurableObjectState(id.HexId, id.Name);
            _configureState?.Invoke(state);
            var instance = _factory();
            instance.Initialize(state.Build(), _env.Build());
            return new Entry(instance, state);
        });

    /// <summary>
    /// Creates a <see cref="CfDurableObjectNamespace"/> runtime wrapper backed by this in-memory test namespace.
    /// </summary>
    /// <returns>A <see cref="CfDurableObjectNamespace"/> backed by this <see cref="FakeCfDurableObjectNamespace"/>.</returns>
    public CfDurableObjectNamespace Build() => new(new DesktopJsHandle(this));
}
#endif
