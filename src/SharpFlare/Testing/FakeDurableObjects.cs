#if !NETWASM
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare.Testing;

/// <summary>
/// In-memory Durable Object state and storage test double backing <see cref="CfDurableObjectState"/>
/// and <see cref="CfDurableObjectStorage"/>.
/// </summary>
public sealed class FakeCfDurableObjectState
{
    private sealed record SqlRule(Func<string, IReadOnlyList<object?>, bool> Predicate, Func<string, IReadOnlyList<object?>, FakeD1Response> Handler);

    private readonly ConcurrentDictionary<string, string> _kvJson = new(StringComparer.Ordinal);
    private readonly List<FakeD1ExecutedStatement> _executedSql = [];
    private readonly List<SqlRule> _sqlRules = [];
    private readonly List<Task> _waitUntilTasks = [];
    private readonly List<(CfWebSocket Socket, string[] Tags)> _webSockets = [];

    public string HexId { get; }
    public string? Name { get; }
    public DateTimeOffset? ScheduledAlarm { get; private set; }
    public long DatabaseSize { get; set; }

    public IReadOnlyList<FakeD1ExecutedStatement> ExecutedSql
    {
        get { lock (_executedSql) { return [.. _executedSql]; } }
    }

    public FakeCfDurableObjectState(string hexId, string? name = null)
    {
        HexId = hexId;
        Name = name;
    }

    public FakeCfDurableObjectState OnSqlExec(
        Func<string, IReadOnlyList<object?>, bool> predicate,
        Func<string, IReadOnlyList<object?>, FakeD1Response> handler)
    {
        _sqlRules.Add(new SqlRule(predicate, handler));
        return this;
    }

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
/// In-memory test double for <see cref="CfDurableObjectNamespace"/> that instantiates and dispatches
/// to real C# <see cref="DurableObjectBase"/> subclasses on desktop .NET tests.
/// </summary>
public sealed class FakeCfDurableObjectNamespace
{
    private sealed record Entry(DurableObjectBase Instance, FakeCfDurableObjectState State);

    private readonly Func<DurableObjectBase> _factory;
    private readonly FakeCfEnv _env;
    private readonly ConcurrentDictionary<string, Entry> _instances = new(StringComparer.Ordinal);
    private readonly Action<FakeCfDurableObjectState>? _configureState;

    public FakeCfDurableObjectNamespace(
        Func<DurableObjectBase> factory,
        FakeCfEnv? env = null,
        Action<FakeCfDurableObjectState>? configureState = null)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _env = env ?? new FakeCfEnv();
        _configureState = configureState;
    }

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

    public FakeCfDurableObjectState GetOrCreateStateByName(string name)
    {
        var id = IdFromName(name);
        return GetOrCreateEntry(id).State;
    }

    public DurableObjectBase GetInstanceByName(string name)
    {
        var id = IdFromName(name);
        return GetOrCreateEntry(id).Instance;
    }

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

    public CfDurableObjectNamespace Build() => new(new DesktopJsHandle(this));
}
#endif
