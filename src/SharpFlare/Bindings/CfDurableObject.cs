using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Durable Object namespace binding (<c>DurableObjectNamespace</c>).
/// </summary>
public sealed class CfDurableObjectNamespace : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfDurableObjectNamespace(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfDurableObjectNamespace(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public CfDurableObjectId IdFromName(string name) => new(CfInterop.DoIdFromName(NativeHandle, name));

    public CfDurableObjectId IdFromString(string hexId) => new(CfInterop.DoIdFromString(NativeHandle, hexId));

    public CfDurableObjectId NewUniqueId(string? jurisdiction = null) => new(CfInterop.DoNewUniqueId(NativeHandle, jurisdiction));

    public CfDurableObjectStub Get(CfDurableObjectId id) => new(CfInterop.DoGetStub(NativeHandle, id.NativeHandle));

    public CfDurableObjectStub GetByName(string name)
    {
        using var id = IdFromName(name);
        return Get(id);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Wraps a <c>DurableObjectId</c>.
/// </summary>
public sealed class CfDurableObjectId : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfDurableObjectId(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfDurableObjectId(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfDurableObjectId(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public string? Name => CfInterop.DoIdGetName(NativeHandle);

    public override string ToString() => CfInterop.DoIdToString(NativeHandle);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Wraps a <c>DurableObjectStub</c> used to send HTTP requests to a specific Durable Object instance.
/// </summary>
public sealed class CfDurableObjectStub : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfDurableObjectStub(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfDurableObjectStub(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public async Task<CfResponse> FetchAsync(CfRequest request)
        => new(await CfInterop.ServiceFetchRequestAsync(NativeHandle, request.NativeHandle).ConfigureAwait(false));

    public async Task<CfResponse> FetchAsync(string url, CfFetchInit? init = null)
        => new(await CfInterop.ServiceFetchUrlAsync(
            NativeHandle,
            url,
            init?.Method ?? "GET",
            init?.Headers?.NativeHandle,
            init?.TextBody,
            init?.BytesBody).ConfigureAwait(false));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}

/// <summary>
/// Wraps a Durable Object's <c>DurableObjectState</c> (<c>ctx</c>).
/// </summary>
public sealed class CfDurableObjectState : IDisposable
{
    private CfDurableObjectId? _id;
    private CfDurableObjectStorage? _storage;
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfDurableObjectState(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfDurableObjectState(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfDurableObjectState(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public CfDurableObjectId Id => _id ??= new CfDurableObjectId(CfInterop.DoStateGetId(NativeHandle));

    public CfDurableObjectStorage Storage => _storage ??= new CfDurableObjectStorage(CfInterop.DoStateGetStorage(NativeHandle));

    public void WaitUntil(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var deferred = CfInterop.DoStateWaitUntilDeferred(NativeHandle);
        _ = CfExecutionContext.SettleDeferredAsync(task, deferred);
    }

    public Task BlockConcurrencyWhileAsync(Func<Task> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return CfInterop.DoStateBlockConcurrencyWhileAsync(NativeHandle, deferred =>
        {
            _ = CfExecutionContext.SettleDeferredAsync(callback(), deferred);
        });
    }

    public void AcceptWebSocket(CfWebSocket webSocket, params string[] tags)
        => CfInterop.DoStateAcceptWebSocket(NativeHandle, webSocket.NativeHandle, tags.Length == 0 ? null : tags);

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
/// Result returned by <see cref="CfDurableObjectSqlStorage.Exec"/>.
/// </summary>
public sealed class CfDurableObjectSqlResult
{
    public IReadOnlyList<string> ColumnNames { get; init; } = [];
    public long RowsRead { get; init; }
    public long RowsWritten { get; init; }
    public IReadOnlyList<JsonElement> Rows { get; init; } = [];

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
/// Embedded synchronous SQLite storage (<c>state.storage.sql</c>) for SQLite-backed Durable Objects.
/// </summary>
public sealed class CfDurableObjectSqlStorage
{
    private readonly HostHandle _storageHandle;

    internal CfDurableObjectSqlStorage(HostHandle storageHandle)
    {
        _storageHandle = storageHandle;
    }

    public long DatabaseSize => (long)CfInterop.DoSqlGetDatabaseSize(_storageHandle);

    public CfDurableObjectSqlResult Exec(string sql, params object?[] bindings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        var paramsJson = SqlParameterSerializer.SerializeParameters(bindings);
        var json = CfInterop.DoSqlExecJson(_storageHandle, sql, paramsJson);
        return CfDurableObjectSqlResult.FromJson(json);
    }

    public JsonElement? FirstOrDefault(string sql, params object?[] bindings)
    {
        var result = Exec(sql, bindings);
        return result.Rows.Count > 0 ? result.Rows[0] : null;
    }

    public T? One<T>(string sql, JsonTypeInfo<T> jsonTypeInfo, params object?[] bindings)
    {
        var result = Exec(sql, bindings);
        if (result.Rows.Count == 0)
        {
            throw new SharpFlareException("Durable Object SQL query returned zero rows.");
        }
        return result.Rows[0].Deserialize(jsonTypeInfo);
    }

    public T? One<T>(string sql, params object?[] bindings)
        => One(sql, CfJson.GetRequiredTypeInfo<T>(), bindings);
}

/// <summary>
/// Wraps a Durable Object's persistent transactional storage (<c>DurableObjectStorage</c>),
/// embedded SQLite (<see cref="Sql"/>), and alarm API.
/// </summary>
public sealed class CfDurableObjectStorage : IDisposable
{
    private CfDurableObjectSqlStorage? _sql;
    private bool _disposed;

    internal HostHandle NativeHandle { get; }

#if NETWASM
    public JSObject Handle => NativeHandle;
#else
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
#endif

    internal CfDurableObjectStorage(HostHandle handle)
    {
        NativeHandle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    /// <summary>
    /// Embedded SQLite database API (<c>state.storage.sql</c>) for SQLite-backed Durable Objects.
    /// </summary>
    public CfDurableObjectSqlStorage Sql => _sql ??= new CfDurableObjectSqlStorage(NativeHandle);

    public Task<string?> GetRawJsonAsync(string key) => CfInterop.DoStorageGetJsonAsync(NativeHandle, key);

    public async Task<string?> GetStringAsync(string key)
    {
        var json = await GetRawJsonAsync(key).ConfigureAwait(false);
        return json is null ? null : SharpFlareJson.ReadStringValue(json);
    }

    public async Task<T?> GetAsync<T>(string key, JsonTypeInfo<T> jsonTypeInfo)
    {
        var json = await GetRawJsonAsync(key).ConfigureAwait(false);
        return json is null ? default : JsonSerializer.Deserialize(json, jsonTypeInfo);
    }

    public Task<T?> GetAsync<T>(string key)
        => GetAsync(key, CfJson.GetRequiredTypeInfo<T>());

    public async Task<IReadOnlyDictionary<string, JsonElement>> GetManyAsync(params string[] keys)
    {
        if (keys.Length == 0) return new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var json = await CfInterop.DoStorageGetManyJsonAsync(NativeHandle, keys).ConfigureAwait(false);
        return ParseJsonObjectMap(json);
    }

    public Task PutRawJsonAsync(string key, string rawJson) => CfInterop.DoStoragePutJsonAsync(NativeHandle, key, rawJson);

    public Task PutStringAsync(string key, string value)
        => PutRawJsonAsync(key, SharpFlareJson.WriteString(value));

    public Task PutAsync<T>(string key, T value, JsonTypeInfo<T> jsonTypeInfo)
        => PutRawJsonAsync(key, JsonSerializer.Serialize(value, jsonTypeInfo));

    public Task PutAsync<T>(string key, T value)
        => PutAsync(key, value, CfJson.GetRequiredTypeInfo<T>());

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

    public Task<bool> DeleteAsync(string key) => CfInterop.DoStorageDeleteAsync(NativeHandle, key);

    public Task<int> DeleteManyAsync(params string[] keys)
        => keys.Length == 0 ? Task.FromResult(0) : CfInterop.DoStorageDeleteManyAsync(NativeHandle, keys);

    public Task DeleteAllAsync() => CfInterop.DoStorageDeleteAllAsync(NativeHandle);

    public async Task<IReadOnlyDictionary<string, JsonElement>> ListAsync(string? prefix = null, int? limit = null, bool reverse = false)
    {
        var json = await CfInterop.DoStorageListJsonAsync(NativeHandle, prefix, limit, reverse).ConfigureAwait(false);
        return ParseJsonObjectMap(json);
    }

    public async Task<DateTimeOffset?> GetAlarmAsync()
    {
        var ms = await CfInterop.DoStorageGetAlarmAsync(NativeHandle).ConfigureAwait(false);
        return ms.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms.Value) : null;
    }

    public Task SetAlarmAsync(DateTimeOffset scheduledTime)
        => CfInterop.DoStorageSetAlarmAsync(NativeHandle, scheduledTime.ToUnixTimeMilliseconds());

    public Task SetAlarmAfterAsync(TimeSpan delay)
        => SetAlarmAsync(DateTimeOffset.UtcNow + delay);

    public Task DeleteAlarmAsync() => CfInterop.DoStorageDeleteAlarmAsync(NativeHandle);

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
