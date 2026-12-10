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
/// Represents a synthetic uploaded file for building multipart form requests with <see cref="TestCfRequest.PostForm"/>.
/// </summary>
/// <param name="FieldName">The HTML form field name associated with the uploaded file (exposed as <see cref="CfFormFile.FieldName"/>).</param>
/// <param name="FileName">The client-supplied file name (exposed as <see cref="CfFormFile.FileName"/>).</param>
/// <param name="Content">The raw binary contents of the uploaded file.</param>
/// <param name="ContentType">The MIME media type of the uploaded file (exposed as <see cref="CfFormFile.ContentType"/>; defaults to <c>application/octet-stream</c>).</param>
/// <remarks>
/// Mirrors a <c>File</c> entry inside a Cloudflare Workers Fetch API <c>FormData</c> payload,
/// surfaced to Workers through <see cref="CfRequest.FormDataAsync"/>, <see cref="CfFormData"/>, and <see cref="CfFormFile"/>.
/// </remarks>
public sealed record FakeFormFile(string FieldName, string FileName, byte[] Content, string ContentType = "application/octet-stream");

/// <summary>
/// Convenience factory methods for creating in-memory <see cref="CfRequest"/> instances in desktop .NET unit tests.
/// </summary>
/// <remarks>
/// Produces test instances corresponding to the Cloudflare Workers Fetch API <c>Request</c> object,
/// including HTTP method, URL, headers, body (text, binary, stream, JSON, or <c>FormData</c>),
/// and Cloudflare <c>request.cf</c> metadata (<see cref="CfRequestProperties"/>),
/// without requiring the WebAssembly Workers runtime.
/// </remarks>
public static class TestCfRequest
{
    /// <summary>
    /// Creates an in-memory <see cref="CfRequest"/> mirroring a Cloudflare Workers Fetch API <c>Request</c>.
    /// </summary>
    /// <param name="url">The absolute or relative request URL.</param>
    /// <param name="method">The HTTP method (for example, <c>GET</c>, <c>POST</c>, <c>PUT</c>, or <c>DELETE</c>). Defaults to <c>GET</c>.</param>
    /// <param name="headers">Optional HTTP request headers; when provided, the headers are cloned into the new request.</param>
    /// <param name="textBody">Optional UTF-8 text request body. Ignored if <paramref name="bytesBody"/> is also specified.</param>
    /// <param name="bytesBody">Optional raw binary request body. Takes precedence over <paramref name="textBody"/> when both are supplied.</param>
    /// <param name="bodyStream">Optional streaming request body (<see cref="CfBodyStream"/>), analogous to a Fetch API <c>ReadableStream</c>.</param>
    /// <param name="cf">Optional Cloudflare incoming request properties (<c>request.cf</c> / <c>IncomingRequestCfProperties</c>) such as ASN, country, colo, and TLS metadata.</param>
    /// <returns>A new in-memory <see cref="CfRequest"/> instance backed by desktop test state.</returns>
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

    /// <summary>
    /// Creates an HTTP <c>GET</c> <see cref="CfRequest"/> for desktop unit tests.
    /// </summary>
    /// <param name="url">The request URL.</param>
    /// <param name="headers">Optional HTTP request headers.</param>
    /// <param name="cf">Optional Cloudflare <c>request.cf</c> metadata (<see cref="CfRequestProperties"/>).</param>
    /// <returns>A new <see cref="CfRequest"/> configured with the <c>GET</c> method.</returns>
    public static CfRequest Get(string url, CfHeaders? headers = null, CfRequestProperties? cf = null)
        => Create(url, "GET", headers, cf: cf);

    /// <summary>
    /// Creates an HTTP <c>DELETE</c> <see cref="CfRequest"/> for desktop unit tests.
    /// </summary>
    /// <param name="url">The request URL.</param>
    /// <param name="headers">Optional HTTP request headers.</param>
    /// <param name="cf">Optional Cloudflare <c>request.cf</c> metadata (<see cref="CfRequestProperties"/>).</param>
    /// <returns>A new <see cref="CfRequest"/> configured with the <c>DELETE</c> method.</returns>
    public static CfRequest Delete(string url, CfHeaders? headers = null, CfRequestProperties? cf = null)
        => Create(url, "DELETE", headers, cf: cf);

    /// <summary>
    /// Creates an HTTP <c>POST</c> <see cref="CfRequest"/> with a UTF-8 text body.
    /// </summary>
    /// <param name="url">The request URL.</param>
    /// <param name="textBody">The text payload encoded as UTF-8.</param>
    /// <param name="contentType">The <c>Content-Type</c> header value applied if <paramref name="headers"/> does not already define one. Defaults to <c>text/plain; charset=utf-8</c>.</param>
    /// <param name="headers">Optional HTTP request headers.</param>
    /// <returns>A new <see cref="CfRequest"/> configured with the <c>POST</c> method and UTF-8 body.</returns>
    public static CfRequest Post(string url, string textBody, string contentType = "text/plain; charset=utf-8", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", contentType);
        return Create(url, "POST", headers, textBody: textBody);
    }

    /// <summary>
    /// Creates an HTTP <c>PUT</c> <see cref="CfRequest"/> with a UTF-8 text body.
    /// </summary>
    /// <param name="url">The request URL.</param>
    /// <param name="textBody">The text payload encoded as UTF-8.</param>
    /// <param name="contentType">The <c>Content-Type</c> header value applied if <paramref name="headers"/> does not already define one. Defaults to <c>text/plain; charset=utf-8</c>.</param>
    /// <param name="headers">Optional HTTP request headers.</param>
    /// <returns>A new <see cref="CfRequest"/> configured with the <c>PUT</c> method and UTF-8 body.</returns>
    public static CfRequest Put(string url, string textBody, string contentType = "text/plain; charset=utf-8", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", contentType);
        return Create(url, "PUT", headers, textBody: textBody);
    }

    /// <summary>
    /// Creates an HTTP <c>PUT</c> <see cref="CfRequest"/> with a raw binary body.
    /// </summary>
    /// <param name="url">The request URL.</param>
    /// <param name="bytesBody">The raw binary payload.</param>
    /// <param name="contentType">The <c>Content-Type</c> header value applied if <paramref name="headers"/> does not already define one. Defaults to <c>application/octet-stream</c>.</param>
    /// <param name="headers">Optional HTTP request headers.</param>
    /// <returns>A new <see cref="CfRequest"/> configured with the <c>PUT</c> method and binary body.</returns>
    public static CfRequest PutBytes(string url, byte[] bytesBody, string contentType = "application/octet-stream", CfHeaders? headers = null)
    {
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", contentType);
        return Create(url, "PUT", headers, bytesBody: bytesBody);
    }

    /// <summary>
    /// Creates an HTTP <c>POST</c> <see cref="CfRequest"/> with a JSON-serialized UTF-8 body using an explicit AOT-safe <see cref="JsonTypeInfo{T}"/>.
    /// </summary>
    /// <typeparam name="T">The CLR type of <paramref name="value"/> to serialize.</typeparam>
    /// <param name="url">The request URL.</param>
    /// <param name="value">The value to serialize as JSON.</param>
    /// <param name="jsonTypeInfo">The source-generated <see cref="JsonTypeInfo{T}"/> used to serialize <paramref name="value"/>.</param>
    /// <param name="headers">Optional HTTP request headers. If no <c>Content-Type</c> header is present, <c>application/json; charset=utf-8</c> is set automatically.</param>
    /// <returns>A new <see cref="CfRequest"/> configured with the <c>POST</c> method and JSON payload.</returns>
    public static CfRequest PostJson<T>(string url, T value, JsonTypeInfo<T> jsonTypeInfo, CfHeaders? headers = null)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, jsonTypeInfo);
        headers ??= new CfHeaders();
        if (!headers.Has("content-type")) headers.Set("content-type", "application/json; charset=utf-8");
        return Create(url, "POST", headers, bytesBody: bytes);
    }

    /// <summary>
    /// Creates an HTTP <c>POST</c> <see cref="CfRequest"/> with a JSON-serialized UTF-8 body using the resolver registered with <see cref="CfJson"/>.
    /// </summary>
    /// <typeparam name="T">The CLR type of <paramref name="value"/> to serialize.</typeparam>
    /// <param name="url">The request URL.</param>
    /// <param name="value">The value to serialize as JSON.</param>
    /// <param name="headers">Optional HTTP request headers. If no <c>Content-Type</c> header is present, <c>application/json; charset=utf-8</c> is set automatically.</param>
    /// <returns>A new <see cref="CfRequest"/> configured with the <c>POST</c> method and JSON payload.</returns>
    /// <remarks>
    /// Resolves <see cref="JsonTypeInfo{T}"/> via <see cref="CfJson.GetRequiredTypeInfo{T}"/>; ensure a serializer context
    /// has been registered with <see cref="CfJson.Configure"/> or <see cref="CfJson.AddResolver"/> before calling this overload.
    /// </remarks>
    public static CfRequest PostJson<T>(string url, T value, CfHeaders? headers = null)
        => PostJson(url, value, CfJson.GetRequiredTypeInfo<T>(), headers);

    /// <summary>
    /// Creates an HTTP <c>POST</c> <see cref="CfRequest"/> pre-populated with multipart <c>FormData</c> text fields and uploaded files.
    /// </summary>
    /// <param name="url">The request URL.</param>
    /// <param name="fields">Optional sequence of form field name/value pairs.</param>
    /// <param name="files">Optional sequence of synthetic uploaded files represented as <see cref="FakeFormFile"/> records.</param>
    /// <param name="headers">Optional HTTP request headers. If no <c>Content-Type</c> header is present, <c>multipart/form-data; boundary=sharpflare-test</c> is set automatically.</param>
    /// <returns>A new <see cref="CfRequest"/> whose <see cref="CfRequest.FormDataAsync"/> returns the configured fields and files as a <see cref="CfFormData"/> instance.</returns>
    /// <remarks>
    /// Mirrors the Cloudflare Workers Fetch API <c>request.formData()</c> behavior for testing multipart form and file upload handlers.
    /// </remarks>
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
/// Fluent builder for constructing an in-memory <see cref="CfEnv"/> backed by fake Cloudflare Workers bindings in desktop unit tests.
/// </summary>
/// <remarks>
/// Mirrors the Cloudflare Workers <c>env</c> parameter passed to Worker handlers (such as <see cref="WorkerEntrypoint.FetchAsync"/>,
/// <see cref="WorkerEntrypoint.ScheduledAsync"/>, and <see cref="WorkerEntrypoint.QueueAsync"/>) and Durable Objects.
/// Attach environment variables, secrets, and fake platform bindings, then call <see cref="Build"/> or rely on the implicit
/// conversion to <see cref="CfEnv"/>.
/// </remarks>
public sealed class FakeCfEnv
{
    internal ConcurrentDictionary<string, string?> Vars { get; } = new(StringComparer.Ordinal);
    internal ConcurrentDictionary<string, object> Bindings { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Registers a plain-text environment variable binding (corresponding to Wrangler <c>[vars]</c>), readable via <see cref="CfEnv.GetVar"/> and <see cref="CfEnv.TryGetVar"/>.
    /// </summary>
    /// <param name="name">The binding name as declared in <c>wrangler.toml</c> or <c>wrangler.jsonc</c>.</param>
    /// <param name="value">The string value of the environment variable.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithVar(string name, string value) { Vars[name] = value; return this; }

    /// <summary>
    /// Registers a Worker secret binding (corresponding to <c>wrangler secret put</c>), readable via <see cref="CfEnv.GetSecret"/> and <see cref="CfEnv.TryGetSecret"/>.
    /// </summary>
    /// <param name="name">The secret binding name.</param>
    /// <param name="value">The secret value.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithSecret(string name, string value) { Vars[name] = value; return this; }

    /// <summary>
    /// Registers an in-memory Workers KV namespace binding (<c>KVNamespace</c>), accessible via <see cref="CfEnv.GetKv"/> as a <see cref="CfKvNamespace"/>.
    /// </summary>
    /// <param name="name">The KV namespace binding name.</param>
    /// <param name="kv">The <see cref="FakeCfKvNamespace"/> backing the binding.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithKv(string name, FakeCfKvNamespace kv) { Bindings[name] = kv; return this; }

    /// <summary>
    /// Registers an in-memory Cloudflare R2 bucket binding (<c>R2Bucket</c>), accessible via <see cref="CfEnv.GetBucket"/> as a <see cref="CfR2Bucket"/>.
    /// </summary>
    /// <param name="name">The R2 bucket binding name.</param>
    /// <param name="bucket">The <see cref="FakeCfR2Bucket"/> backing the binding.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithBucket(string name, FakeCfR2Bucket bucket) { Bindings[name] = bucket; return this; }

    /// <summary>
    /// Registers an in-memory Cloudflare D1 SQL database binding (<c>D1Database</c>), accessible via <see cref="CfEnv.GetD1"/> as a <see cref="CfD1Database"/>.
    /// </summary>
    /// <param name="name">The D1 database binding name.</param>
    /// <param name="db">The <see cref="FakeCfD1Database"/> backing the binding.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithD1(string name, FakeCfD1Database db) { Bindings[name] = db; return this; }

    /// <summary>
    /// Registers an in-memory Cloudflare Queues producer binding (<c>Queue</c>), accessible via <see cref="CfEnv.GetQueue"/> as a <see cref="CfQueue"/>.
    /// </summary>
    /// <param name="name">The queue producer binding name.</param>
    /// <param name="queue">The <see cref="FakeCfQueue"/> backing the binding.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithQueue(string name, FakeCfQueue queue) { Bindings[name] = queue; return this; }

    /// <summary>
    /// Registers an in-memory Durable Object namespace binding (<c>DurableObjectNamespace</c>), accessible via <see cref="CfEnv.GetDurableObject"/> as a <see cref="CfDurableObjectNamespace"/>.
    /// </summary>
    /// <param name="name">The Durable Object namespace binding name.</param>
    /// <param name="ns">The <see cref="FakeCfDurableObjectNamespace"/> backing the binding.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithDurableObject(string name, FakeCfDurableObjectNamespace ns) { Bindings[name] = ns; return this; }

    /// <summary>
    /// Registers an asynchronous Cloudflare Service Binding (<c>Fetcher</c>), accessible via <see cref="CfEnv.GetService"/> as a <see cref="CfServiceFetcher"/>.
    /// </summary>
    /// <param name="name">The service binding name.</param>
    /// <param name="handler">An asynchronous callback invoked for each request dispatched through <see cref="CfServiceFetcher.FetchAsync(CfRequest)"/> or <see cref="CfServiceFetcher.FetchAsync(string, CfFetchInit)"/>.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithService(string name, Func<CfRequest, Task<CfResponse>> handler) { Bindings[name] = new DesktopServiceBinding(handler); return this; }

    /// <summary>
    /// Registers a synchronous Cloudflare Service Binding (<c>Fetcher</c>), accessible via <see cref="CfEnv.GetService"/> as a <see cref="CfServiceFetcher"/>.
    /// </summary>
    /// <param name="name">The service binding name.</param>
    /// <param name="handler">A synchronous callback invoked for each request dispatched through <see cref="CfServiceFetcher"/>.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithService(string name, Func<CfRequest, CfResponse> handler) => WithService(name, r => Task.FromResult(handler(r)));

    /// <summary>
    /// Registers a Cloudflare Workers Static Assets binding (<c>Fetcher</c>, typically <c>env.ASSETS</c>), accessible via <see cref="CfEnv.GetAssets"/> as a <see cref="CfServiceFetcher"/>.
    /// </summary>
    /// <param name="handler">An asynchronous callback serving static asset responses for incoming requests.</param>
    /// <param name="name">The assets binding name. Defaults to <c>ASSETS</c>.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithAssets(Func<CfRequest, Task<CfResponse>> handler, string name = "ASSETS") => WithService(name, handler);

    /// <summary>
    /// Registers a programmable Workers AI binding (<c>Ai</c>, typically <c>env.AI</c>), accessible via <see cref="CfEnv.GetAi"/> as a <see cref="CfAi"/>.
    /// </summary>
    /// <param name="handler">
    /// An asynchronous callback receiving the model identifier (for example, <c>@cf/meta/llama-3-8b-instruct</c>) and raw JSON input string,
    /// and returning the model output. Return a JSON <see cref="string"/> (or any serializable object) for <see cref="CfAi.RunJsonAsync"/> / <see cref="CfAi.RunAsync{TInput, TOutput}(string, TInput)"/>,
    /// a <see cref="byte"/> array for <see cref="CfAi.RunBytesAsync"/>, or a <see cref="CfBodyStream"/> / <see cref="System.IO.Stream"/> / <see cref="byte"/> array / <see cref="string"/> for <see cref="CfAi.RunStreamAsync"/>.
    /// </param>
    /// <param name="name">The Workers AI binding name. Defaults to <c>AI</c>.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithAi(Func<string, string, Task<object>> handler, string name = "AI") { Bindings[name] = new DesktopAiBinding(handler); return this; }

    /// <summary>
    /// Registers an in-memory Cloudflare Vectorize index binding (<c>VectorizeIndex</c>), accessible via <see cref="CfEnv.GetVectorize"/> as a <see cref="CfVectorizeIndex"/>.
    /// </summary>
    /// <param name="name">The Vectorize index binding name.</param>
    /// <param name="index">The <see cref="FakeCfVectorizeIndex"/> backing the binding.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
    public FakeCfEnv WithVectorize(string name, FakeCfVectorizeIndex index) { Bindings[name] = index; return this; }

    /// <summary>
    /// Registers a synthetic Cloudflare Hyperdrive binding (<c>Hyperdrive</c>), accessible via <see cref="CfEnv.GetHyperdrive"/> as a <see cref="CfHyperdrive"/>.
    /// </summary>
    /// <param name="name">The Hyperdrive binding name.</param>
    /// <param name="connectionString">The connection URI exposed by <see cref="CfHyperdrive.ConnectionString"/> (<c>hyperdrive.connectionString</c>).</param>
    /// <param name="host">The database hostname exposed by <see cref="CfHyperdrive.Host"/>. Defaults to <c>localhost</c>.</param>
    /// <param name="port">The database port exposed by <see cref="CfHyperdrive.Port"/>. Defaults to <c>5432</c>.</param>
    /// <param name="user">The database username exposed by <see cref="CfHyperdrive.User"/>. Defaults to <c>postgres</c>.</param>
    /// <param name="password">The database password exposed by <see cref="CfHyperdrive.Password"/>. Defaults to an empty string.</param>
    /// <param name="database">The database name exposed by <see cref="CfHyperdrive.Database"/>. Defaults to <c>postgres</c>.</param>
    /// <returns>This <see cref="FakeCfEnv"/> instance for fluent chaining.</returns>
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

    /// <summary>
    /// Creates a <see cref="CfEnv"/> runtime wrapper backed by this <see cref="FakeCfEnv"/> instance.
    /// </summary>
    /// <returns>A <see cref="CfEnv"/> instance backed by the registered variables, secrets, and fake bindings.</returns>
    public CfEnv Build() => new(new DesktopJsHandle(this));

    /// <summary>
    /// Implicitly converts a <see cref="FakeCfEnv"/> into a <see cref="CfEnv"/> by calling <see cref="Build"/>.
    /// </summary>
    /// <param name="fake">The fake environment builder to convert.</param>
    /// <returns>A <see cref="CfEnv"/> instance backed by <paramref name="fake"/>.</returns>
    public static implicit operator CfEnv(FakeCfEnv fake) => fake.Build();
}

/// <summary>
/// Test double for the Cloudflare Workers <c>ExecutionContext</c> (<see cref="CfExecutionContext"/>),
/// capturing background tasks passed to <see cref="CfExecutionContext.WaitUntil"/> and calls to <see cref="CfExecutionContext.PassThroughOnException"/>.
/// </summary>
/// <remarks>
/// Mirrors the <c>ctx</c> parameter passed to Worker event handlers. In unit tests, call <see cref="DrainWaitUntilAsync"/>
/// after invoking the handler to await all background work scheduled via <c>ctx.waitUntil()</c>.
/// </remarks>
public sealed class FakeCfExecutionContext
{
    private readonly List<Task> _tasks = [];

    /// <summary>
    /// Gets a value indicating whether <see cref="CfExecutionContext.PassThroughOnException"/> (<c>ctx.passThroughOnException()</c>) was invoked.
    /// </summary>
    public bool PassThroughOnExceptionCalled { get; internal set; }

    /// <summary>
    /// Gets the list of background tasks registered via <see cref="CfExecutionContext.WaitUntil"/> (<c>ctx.waitUntil(promise)</c>).
    /// </summary>
    public IReadOnlyList<Task> WaitUntilTasks => _tasks;

    internal void TrackTask(Task task)
    {
        lock (_tasks) { _tasks.Add(task); }
    }

    /// <summary>
    /// Awaits completion of all background tasks currently registered via <see cref="CfExecutionContext.WaitUntil"/>.
    /// </summary>
    /// <returns>A task that completes when all snapshotted <c>waitUntil</c> tasks have finished.</returns>
    public async Task DrainWaitUntilAsync()
    {
        Task[] snapshot;
        lock (_tasks) { snapshot = [.. _tasks]; }
        await Task.WhenAll(snapshot).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates a <see cref="CfExecutionContext"/> runtime wrapper backed by this test double.
    /// </summary>
    /// <returns>A <see cref="CfExecutionContext"/> instance that records lifecycle calls on this fake.</returns>
    public CfExecutionContext Build() => new(new DesktopJsHandle(this));

    /// <summary>
    /// Implicitly converts a <see cref="FakeCfExecutionContext"/> into a <see cref="CfExecutionContext"/> by calling <see cref="Build"/>.
    /// </summary>
    /// <param name="fake">The fake execution context to convert.</param>
    /// <returns>A <see cref="CfExecutionContext"/> instance backed by <paramref name="fake"/>.</returns>
    public static implicit operator CfExecutionContext(FakeCfExecutionContext fake) => fake.Build();
}

/// <summary>
/// Test double for the Cloudflare Workers <c>ScheduledController</c> (<see cref="CfScheduledEvent"/>) passed to Cron Trigger handlers.
/// </summary>
/// <remarks>
/// Mirrors the <c>controller</c> argument of a Cloudflare Workers <c>scheduled(controller, env, ctx)</c> handler
/// (<see cref="WorkerEntrypoint.ScheduledAsync"/>), exposing the cron schedule, firing timestamp, and whether <c>noRetry()</c> was requested.
/// </remarks>
public sealed class FakeCfScheduledEvent
{
    /// <summary>
    /// Gets the cron schedule expression that triggered the event, corresponding to <see cref="CfScheduledEvent.Cron"/> (<c>controller.cron</c>).
    /// </summary>
    public string Cron { get; }

    /// <summary>
    /// Gets the timestamp at which the event was scheduled to execute, corresponding to <see cref="CfScheduledEvent.ScheduledTime"/> (<c>controller.scheduledTime</c>).
    /// </summary>
    public DateTimeOffset ScheduledTime { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="CfScheduledEvent.NoRetry"/> (<c>controller.noRetry()</c>) was called to prevent Cloudflare from retrying a failed run.
    /// </summary>
    public bool NoRetryCalled { get; internal set; }

    /// <summary>
    /// Initializes a new instance of <see cref="FakeCfScheduledEvent"/>.
    /// </summary>
    /// <param name="cron">The cron expression string (for example, <c>*/5 * * * *</c>). Defaults to <c>*/5 * * * *</c>.</param>
    /// <param name="scheduledTime">The scheduled execution timestamp. Defaults to <see cref="DateTimeOffset.UtcNow"/> when omitted.</param>
    public FakeCfScheduledEvent(string cron = "*/5 * * * *", DateTimeOffset? scheduledTime = null)
    {
        Cron = cron;
        ScheduledTime = scheduledTime ?? DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Creates a <see cref="CfScheduledEvent"/> runtime wrapper backed by this test double.
    /// </summary>
    /// <returns>A <see cref="CfScheduledEvent"/> instance backed by this fake scheduled event.</returns>
    public CfScheduledEvent Build() => new(new DesktopJsHandle(this));

    /// <summary>
    /// Implicitly converts a <see cref="FakeCfScheduledEvent"/> into a <see cref="CfScheduledEvent"/> by calling <see cref="Build"/>.
    /// </summary>
    /// <param name="fake">The fake scheduled event to convert.</param>
    /// <returns>A <see cref="CfScheduledEvent"/> instance backed by <paramref name="fake"/>.</returns>
    public static implicit operator CfScheduledEvent(FakeCfScheduledEvent fake) => fake.Build();
}
#endif
