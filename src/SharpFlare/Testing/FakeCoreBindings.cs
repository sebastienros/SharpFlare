#if !NETWASM
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Bindings;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Testing;

/// <summary>
/// Represents an uploaded file for <see cref="TestCfRequest.PostForm"/>.
/// </summary>
public sealed record FakeFormFile(string FieldName, string FileName, byte[] Content, string ContentType = "application/octet-stream");

/// <summary>
/// Convenience factory methods for creating <see cref="CfRequest"/> instances in desktop unit tests.
/// </summary>
public static class TestCfRequest
{
    public static CfRequest Create(
        string url,
        string method = "GET",
        CfHeaders? headers = null,
        string? textBody = null,
        byte[]? bytesBody = null,
        CfBodyStream? bodyStream = null,
        CfRequestProperties? cf = null)
    {
        var desktopHeaders = headers is not null
            ? headers.NativeHandle.As<DesktopHeadersState>().Clone()
            : new DesktopHeadersState();

        var body = bytesBody ?? (textBody is not null ? Encoding.UTF8.GetBytes(textBody) : null);
        var streamState = bodyStream?.NativeHandle.As<DesktopBodyStreamState>();
        var state = new DesktopRequestState(method, url, desktopHeaders, body, streamState, cf);
        return new CfRequest(new DesktopJsHandle(state));
    }

    public static CfRequest Get(string url, CfHeaders? headers = null, CfRequestProperties? cf = null)
        => Create(url, "GET", headers, cf: cf);

    public static CfRequest Delete(string url, CfHeaders? headers = null, CfRequestProperties? cf = null)
        => Create(url, "DELETE", headers, cf: cf);

    public static CfRequest Post(string url, string textBody, string contentType = "text/plain; charset=utf-8", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", contentType);
        return Create(url, "POST", headers, textBody: textBody);
    }

    public static CfRequest Put(string url, string textBody, string contentType = "text/plain; charset=utf-8", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", contentType);
        return Create(url, "PUT", headers, textBody: textBody);
    }

    public static CfRequest PutBytes(string url, byte[] bytesBody, string contentType = "application/octet-stream", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", contentType);
        return Create(url, "PUT", headers, bytesBody: bytesBody);
    }

    public static CfRequest PostJson<T>(string url, T value, JsonTypeInfo<T> jsonTypeInfo, CfHeaders? headers = null)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, jsonTypeInfo);
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", "application/json; charset=utf-8");
        return Create(url, "POST", headers, bytesBody: bytes);
    }

    public static CfRequest PostJson<T>(string url, T value, CfHeaders? headers = null)
        => PostJson(url, value, CfJson.GetRequiredTypeInfo<T>(), headers);

    public static CfRequest PostForm(
        string url,
        IEnumerable<KeyValuePair<string, string>>? fields = null,
        IEnumerable<FakeFormFile>? files = null,
        CfHeaders? headers = null)
    {
        var fileHandles = new List<DesktopJsHandle>();
        var entriesJson = SharpFlareJsonWriteFormMeta(fields, files, fileHandles);
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", "multipart/form-data; boundary=sharpflare-test");
        var fdResult = new DesktopFormDataReadResult(entriesJson, fileHandles.ToArray());
        var state = new DesktopRequestState("POST", url, headers.NativeHandle.As<DesktopHeadersState>().Clone(), null, null, null, fdResult);
        return new CfRequest(new DesktopJsHandle(state));
    }

    private static string SharpFlareJsonWriteFormMeta(
        IEnumerable<KeyValuePair<string, string>>? fields,
        IEnumerable<FakeFormFile>? files,
        List<DesktopJsHandle> fileHandles)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartArray();
            if (fields is not null)
            {
                foreach (var kv in fields)
                {
                    w.WriteStartObject();
                    w.WriteString("name"u8, kv.Key);
                    w.WriteBoolean("isFile"u8, false);
                    w.WriteString("text"u8, kv.Value);
                    w.WriteEndObject();
                }
            }
            if (files is not null)
            {
                foreach (var f in files)
                {
                    var idx = fileHandles.Count;
                    fileHandles.Add(new DesktopJsHandle(new DesktopFormBlobState(f.Content)));
                    w.WriteStartObject();
                    w.WriteString("name"u8, f.FieldName);
                    w.WriteBoolean("isFile"u8, true);
                    w.WriteString("fileName"u8, f.FileName);
                    w.WriteString("contentType"u8, f.ContentType);
                    w.WriteNumber("size"u8, f.Content.LongLength);
                    w.WriteNumber("blobIndex"u8, idx);
                    w.WriteEndObject();
                }
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }
}

/// <summary>
/// Fluent builder for constructing a <see cref="CfEnv"/> backed by in-memory Cloudflare bindings in unit tests.
/// </summary>
public sealed class FakeCfEnv
{
    internal ConcurrentDictionary<string, string?> Vars { get; } = new(StringComparer.Ordinal);
    internal ConcurrentDictionary<string, object> Bindings { get; } = new(StringComparer.Ordinal);

    public FakeCfEnv WithVar(string name, string value) { Vars[name] = value; return this; }
    public FakeCfEnv WithSecret(string name, string value) { Vars[name] = value; return this; }
    public FakeCfEnv WithKv(string name, FakeCfKvNamespace kv) { Bindings[name] = kv; return this; }
    public FakeCfEnv WithBucket(string name, FakeCfR2Bucket bucket) { Bindings[name] = bucket; return this; }
    public FakeCfEnv WithD1(string name, FakeCfD1Database db) { Bindings[name] = db; return this; }
    public FakeCfEnv WithQueue(string name, FakeCfQueue queue) { Bindings[name] = queue; return this; }
    public FakeCfEnv WithDurableObject(string name, FakeCfDurableObjectNamespace ns) { Bindings[name] = ns; return this; }
    public FakeCfEnv WithService(string name, Func<CfRequest, Task<CfResponse>> handler) { Bindings[name] = new DesktopServiceBinding(handler); return this; }
    public FakeCfEnv WithService(string name, Func<CfRequest, CfResponse> handler) => WithService(name, r => Task.FromResult(handler(r)));
    public FakeCfEnv WithAssets(Func<CfRequest, Task<CfResponse>> handler, string name = "ASSETS") => WithService(name, handler);
    public FakeCfEnv WithAi(Func<string, string, Task<object>> handler, string name = "AI") { Bindings[name] = new DesktopAiBinding(handler); return this; }
    public FakeCfEnv WithVectorize(string name, FakeCfVectorizeIndex index) { Bindings[name] = index; return this; }

    public FakeCfEnv WithHyperdrive(
        string name,
        string connectionString,
        string host = "localhost",
        int port = 5432,
        string user = "postgres",
        string password = "",
        string database = "postgres")
    {
        Bindings[name] = new DesktopHyperdriveBinding
        {
            ConnectionString = connectionString,
            Host = host,
            Port = port,
            User = user,
            Password = password,
            Database = database,
        };
        return this;
    }

    public CfEnv Build() => new(new DesktopJsHandle(this));

    public static implicit operator CfEnv(FakeCfEnv fake) => fake.Build();
}

/// <summary>
/// Test double for <see cref="CfExecutionContext"/> capturing <c>WaitUntil</c> tasks and <c>PassThroughOnException</c>.
/// </summary>
public sealed class FakeCfExecutionContext
{
    private readonly List<Task> _tasks = [];

    public bool PassThroughOnExceptionCalled { get; internal set; }
    public IReadOnlyList<Task> WaitUntilTasks => _tasks;

    internal void TrackTask(Task task)
    {
        lock (_tasks) { _tasks.Add(task); }
    }

    public async Task DrainWaitUntilAsync()
    {
        Task[] snapshot;
        lock (_tasks) { snapshot = [.. _tasks]; }
        await Task.WhenAll(snapshot).ConfigureAwait(false);
    }

    public CfExecutionContext Build() => new(new DesktopJsHandle(this));

    public static implicit operator CfExecutionContext(FakeCfExecutionContext fake) => fake.Build();
}

/// <summary>
/// Test double for <see cref="CfScheduledEvent"/>.
/// </summary>
public sealed class FakeCfScheduledEvent
{
    public string Cron { get; }
    public DateTimeOffset ScheduledTime { get; }
    public bool NoRetryCalled { get; internal set; }

    public FakeCfScheduledEvent(string cron = "*/5 * * * *", DateTimeOffset? scheduledTime = null)
    {
        Cron = cron;
        ScheduledTime = scheduledTime ?? DateTimeOffset.UtcNow;
    }

    public CfScheduledEvent Build() => new(new DesktopJsHandle(this));

    public static implicit operator CfScheduledEvent(FakeCfScheduledEvent fake) => fake.Build();
}
#endif
