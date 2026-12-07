using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Durable Object namespace binding (<c>DurableObjectNamespace</c>).
/// </summary>
public sealed class CfDurableObjectNamespace
{
    public JSObject Handle { get; }

    internal CfDurableObjectNamespace(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public CfDurableObjectId IdFromName(string name) => new(CfInterop.DoIdFromName(Handle, name));

    public CfDurableObjectId IdFromString(string hexId) => new(CfInterop.DoIdFromString(Handle, hexId));

    public CfDurableObjectId NewUniqueId(string? jurisdiction = null) => new(CfInterop.DoNewUniqueId(Handle, jurisdiction));

    public CfDurableObjectStub Get(CfDurableObjectId id) => new(CfInterop.DoGetStub(Handle, id.Handle));

    public CfDurableObjectStub GetByName(string name) => Get(IdFromName(name));
}

/// <summary>
/// Wraps a <c>DurableObjectId</c>.
/// </summary>
public sealed class CfDurableObjectId
{
    public JSObject Handle { get; }

    public CfDurableObjectId(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public string? Name => CfInterop.DoIdGetName(Handle);

    public override string ToString() => CfInterop.DoIdToString(Handle);
}

/// <summary>
/// Wraps a <c>DurableObjectStub</c> used to send HTTP requests to a specific Durable Object instance.
/// </summary>
public sealed class CfDurableObjectStub
{
    public JSObject Handle { get; }

    internal CfDurableObjectStub(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public async Task<CfResponse> FetchAsync(CfRequest request)
        => new(await CfInterop.ServiceFetchRequestAsync(Handle, request.Handle));

    public async Task<CfResponse> FetchAsync(string url, CfFetchInit? init = null)
        => new(await CfInterop.ServiceFetchUrlAsync(
            Handle,
            url,
            init?.Method ?? "GET",
            init?.Headers?.Handle,
            init?.TextBody,
            init?.BytesBody));
}

/// <summary>
/// Wraps a Durable Object's <c>DurableObjectState</c> (<c>ctx</c>).
/// </summary>
public sealed class CfDurableObjectState
{
    private CfDurableObjectId? _id;
    private CfDurableObjectStorage? _storage;

    public JSObject Handle { get; }

    public CfDurableObjectState(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public CfDurableObjectId Id => _id ??= new CfDurableObjectId(CfInterop.DoStateGetId(Handle));

    public CfDurableObjectStorage Storage => _storage ??= new CfDurableObjectStorage(CfInterop.DoStateGetStorage(Handle));

    public void WaitUntil(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var deferred = CfInterop.DoStateWaitUntilDeferred(Handle);
        _ = CfExecutionContext.SettleDeferredAsync(task, deferred);
    }

    public Task BlockConcurrencyWhileAsync(Func<Task> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return CfInterop.DoStateBlockConcurrencyWhileAsync(Handle, deferred =>
        {
            _ = CfExecutionContext.SettleDeferredAsync(callback(), deferred);
        });
    }

    public void AcceptWebSocket(CfWebSocket webSocket, params string[] tags)
        => CfInterop.DoStateAcceptWebSocket(Handle, webSocket.Handle, tags.Length == 0 ? null : tags);

    public IReadOnlyList<CfWebSocket> GetWebSockets(string? tag = null)
    {
        var raw = CfInterop.DoStateGetWebSockets(Handle, tag);
        var list = new List<CfWebSocket>(raw.Length);
        foreach (var item in raw)
        {
            list.Add(new CfWebSocket(item));
        }
        return list;
    }
}

/// <summary>
/// Wraps a Durable Object's persistent transactional key-value <c>DurableObjectStorage</c> and alarm API.
/// </summary>
public sealed class CfDurableObjectStorage
{
    public JSObject Handle { get; }

    internal CfDurableObjectStorage(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public Task<string?> GetRawJsonAsync(string key) => CfInterop.DoStorageGetJsonAsync(Handle, key);

    public async Task<string?> GetStringAsync(string key)
    {
        var json = await GetRawJsonAsync(key);
        return json is null ? null : SharpFlareJson.ReadStringValue(json);
    }

    public async Task<T?> GetAsync<T>(string key, JsonTypeInfo<T> jsonTypeInfo)
    {
        var json = await GetRawJsonAsync(key);
        return json is null ? default : JsonSerializer.Deserialize(json, jsonTypeInfo);
    }

    public Task PutRawJsonAsync(string key, string rawJson) => CfInterop.DoStoragePutJsonAsync(Handle, key, rawJson);

    public Task PutStringAsync(string key, string value)
        => PutRawJsonAsync(key, SharpFlareJson.WriteString(value));

    public Task PutAsync<T>(string key, T value, JsonTypeInfo<T> jsonTypeInfo)
        => PutRawJsonAsync(key, JsonSerializer.Serialize(value, jsonTypeInfo));

    public Task<bool> DeleteAsync(string key) => CfInterop.DoStorageDeleteAsync(Handle, key);

    public Task DeleteAllAsync() => CfInterop.DoStorageDeleteAllAsync(Handle);

    public async Task<IReadOnlyDictionary<string, JsonElement>> ListAsync(string? prefix = null, int? limit = null, bool reverse = false)
    {
        var json = await CfInterop.DoStorageListJsonAsync(Handle, prefix, limit, reverse);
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

    public async Task<DateTimeOffset?> GetAlarmAsync()
    {
        var ms = await CfInterop.DoStorageGetAlarmAsync(Handle);
        return ms.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms.Value) : null;
    }

    public Task SetAlarmAsync(DateTimeOffset scheduledTime)
        => CfInterop.DoStorageSetAlarmAsync(Handle, scheduledTime.ToUnixTimeMilliseconds());

    public Task SetAlarmAfterAsync(TimeSpan delay)
        => SetAlarmAsync(DateTimeOffset.UtcNow + delay);

    public Task DeleteAlarmAsync() => CfInterop.DoStorageDeleteAlarmAsync(Handle);
}
