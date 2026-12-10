#if !NETWASM && !SHARPFLARE_WASI
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using SharpFlare.Bindings;
using SharpFlare.Internal;
using SharpFlare.Testing;

namespace SharpFlare.Interop;

internal static class CfInterop
{
    private static readonly ConcurrentDictionary<string, FakeCfCache> NamedCaches = new(StringComparer.Ordinal);

    // --- Environment (env) ---

    internal static string? EnvGetString(DesktopJsHandle env, string name)
        => env.As<FakeCfEnv>().Vars.TryGetValue(name, out var val) ? val : null;

    internal static bool EnvHasBinding(DesktopJsHandle env, string name)
    {
        var fake = env.As<FakeCfEnv>();
        return fake.Vars.ContainsKey(name) || fake.Bindings.ContainsKey(name);
    }

    internal static DesktopJsHandle? EnvGetBinding(DesktopJsHandle env, string name)
        => env.As<FakeCfEnv>().Bindings.TryGetValue(name, out var binding) ? new DesktopJsHandle(binding) : null;

    internal static string[] EnvListBindings(DesktopJsHandle env)
    {
        var fake = env.As<FakeCfEnv>();
        return fake.Vars.Keys.Concat(fake.Bindings.Keys).Distinct(StringComparer.Ordinal).ToArray();
    }

    // --- ExecutionContext (ctx) & Deferred Promises ---

    internal static DesktopJsHandle CtxWaitUntilDeferred(DesktopJsHandle ctx)
    {
        var deferred = new DesktopDeferredState();
        ctx.As<FakeCfExecutionContext>().TrackTask(deferred.Task);
        return new DesktopJsHandle(deferred);
    }

    internal static DesktopJsHandle DoStateWaitUntilDeferred(DesktopJsHandle state)
    {
        var deferred = new DesktopDeferredState();
        state.As<FakeCfDurableObjectState>().TrackWaitUntil(deferred.Task);
        return new DesktopJsHandle(deferred);
    }

    internal static void DeferredResolve(DesktopJsHandle deferred)
        => deferred.As<DesktopDeferredState>().Resolve();

    internal static void DeferredReject(DesktopJsHandle deferred, string message)
        => deferred.As<DesktopDeferredState>().Reject(message);

    internal static void CtxPassThroughOnException(DesktopJsHandle ctx)
        => ctx.As<FakeCfExecutionContext>().PassThroughOnExceptionCalled = true;

    // --- Request ---

    internal static DesktopJsHandle ReqCreate(string url, string method, DesktopJsHandle? headers, string? textBody, byte[]? bytesBody, DesktopJsHandle? bodyStream)
    {
        var hdr = headers?.As<DesktopHeadersState>().Clone() ?? new DesktopHeadersState();
        var body = bytesBody ?? (textBody is not null ? Encoding.UTF8.GetBytes(textBody) : null);
        var stream = bodyStream?.As<DesktopBodyStreamState>();
        return new DesktopJsHandle(new DesktopRequestState(method, url, hdr, body, stream));
    }

    internal static string ReqGetMethod(DesktopJsHandle request) => request.As<DesktopRequestState>().Method;

    internal static string ReqGetUrl(DesktopJsHandle request) => request.As<DesktopRequestState>().Url;

    internal static string ReqGetPathname(DesktopJsHandle request)
    {
        var uri = new Uri(request.As<DesktopRequestState>().Url, UriKind.RelativeOrAbsolute);
        return uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString.Split('?')[0];
    }

    internal static string? ReqGetQueryParam(DesktopJsHandle request, string name)
    {
        var url = request.As<DesktopRequestState>().Url;
        foreach (var (k, v) in ParseQueryPairs(url))
        {
            if (string.Equals(k, name, StringComparison.Ordinal))
            {
                return v;
            }
        }
        return null;
    }

    internal static string ReqGetQueryJson(DesktopJsHandle request)
    {
        var pairs = ParseQueryPairs(request.As<DesktopRequestState>().Url);
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartArray();
            foreach (var (k, v) in pairs)
            {
                w.WriteStartArray();
                w.WriteStringValue(k);
                w.WriteStringValue(v);
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    internal static string DecodeUriComponent(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch
        {
            return value;
        }
    }

    internal static DesktopJsHandle ReqGetHeaders(DesktopJsHandle request)
        => new(request.As<DesktopRequestState>().Headers);

    internal static DesktopJsHandle? ReqGetBody(DesktopJsHandle request)
    {
        var bs = request.As<DesktopRequestState>().BodyStream;
        return bs is null ? null : new DesktopJsHandle(bs);
    }

    internal static string? ReqGetCfJson(DesktopJsHandle request)
    {
        var cf = request.As<DesktopRequestState>().Cf;
        if (cf is null) return null;
        return SharpFlareJson.WriteObject(w =>
        {
            if (cf.Asn.HasValue) w.WriteNumber("asn"u8, cf.Asn.Value);
            if (cf.AsOrganization is not null) w.WriteString("asOrganization"u8, cf.AsOrganization);
            if (cf.Colo is not null) w.WriteString("colo"u8, cf.Colo);
            if (cf.Country is not null) w.WriteString("country"u8, cf.Country);
            if (cf.City is not null) w.WriteString("city"u8, cf.City);
            if (cf.Continent is not null) w.WriteString("continent"u8, cf.Continent);
            if (cf.Latitude is not null) w.WriteString("latitude"u8, cf.Latitude);
            if (cf.Longitude is not null) w.WriteString("longitude"u8, cf.Longitude);
            if (cf.PostalCode is not null) w.WriteString("postalCode"u8, cf.PostalCode);
            if (cf.Region is not null) w.WriteString("region"u8, cf.Region);
            if (cf.RegionCode is not null) w.WriteString("regionCode"u8, cf.RegionCode);
            if (cf.Timezone is not null) w.WriteString("timezone"u8, cf.Timezone);
            if (cf.HttpProtocol is not null) w.WriteString("httpProtocol"u8, cf.HttpProtocol);
            if (cf.TlsVersion is not null) w.WriteString("tlsVersion"u8, cf.TlsVersion);
            if (cf.TlsCipher is not null) w.WriteString("tlsCipher"u8, cf.TlsCipher);
        });
    }

    internal static async Task<string> ReqTextAsync(DesktopJsHandle request)
        => Encoding.UTF8.GetString(await request.As<DesktopRequestState>().ReadAllBytesAsync().ConfigureAwait(false));

    internal static Task<byte[]> ReqBytesAsync(DesktopJsHandle request)
        => request.As<DesktopRequestState>().ReadAllBytesAsync();

    internal static DesktopJsHandle ReqClone(DesktopJsHandle request)
        => new(request.As<DesktopRequestState>().Clone());

    internal static async Task<DesktopJsHandle> ReqFormDataReadAsync(DesktopJsHandle request)
    {
        var req = request.As<DesktopRequestState>();
        if (req.PrebuiltFormData is not null)
        {
            return new DesktopJsHandle(req.PrebuiltFormData);
        }

        // Parse application/x-www-form-urlencoded fallback on desktop
        var text = Encoding.UTF8.GetString(await req.ReadAllBytesAsync().ConfigureAwait(false));
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartArray();
            if (!string.IsNullOrEmpty(text))
            {
                foreach (var pair in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var eq = pair.IndexOf('=');
                    var k = eq >= 0 ? Uri.UnescapeDataString(pair[..eq].Replace('+', ' ')) : Uri.UnescapeDataString(pair.Replace('+', ' '));
                    var v = eq >= 0 ? Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' ')) : string.Empty;
                    w.WriteStartObject();
                    w.WriteString("name"u8, k);
                    w.WriteBoolean("isFile"u8, false);
                    w.WriteString("text"u8, v);
                    w.WriteEndObject();
                }
            }
            w.WriteEndArray();
        }
        return new DesktopJsHandle(new DesktopFormDataReadResult(Encoding.UTF8.GetString(buf.WrittenSpan), Array.Empty<DesktopJsHandle>()));
    }

    internal static string FormDataGetMetaJson(DesktopJsHandle fdResult) => fdResult.As<DesktopFormDataReadResult>().MetaJson;
    internal static DesktopJsHandle[] FormDataGetFiles(DesktopJsHandle fdResult) => fdResult.As<DesktopFormDataReadResult>().Files;
    internal static Task<string> BlobTextAsync(DesktopJsHandle blob) => Task.FromResult(Encoding.UTF8.GetString(blob.As<DesktopFormBlobState>().Bytes));
    internal static Task<byte[]> BlobBytesAsync(DesktopJsHandle blob) => Task.FromResult(blob.As<DesktopFormBlobState>().Bytes);
    internal static DesktopJsHandle BlobGetStream(DesktopJsHandle blob) => new(new DesktopBodyStreamState(blob.As<DesktopFormBlobState>().Bytes));

    // --- Headers ---

    internal static DesktopJsHandle HeadersCreate() => new(new DesktopHeadersState());
    internal static string? HeadersGet(DesktopJsHandle headers, string name) => headers.As<DesktopHeadersState>().Get(name);
    internal static void HeadersSet(DesktopJsHandle headers, string name, string value) => headers.As<DesktopHeadersState>().Set(name, value);
    internal static void HeadersAppend(DesktopJsHandle headers, string name, string value) => headers.As<DesktopHeadersState>().Append(name, value);
    internal static void HeadersDelete(DesktopJsHandle headers, string name) => headers.As<DesktopHeadersState>().Delete(name);
    internal static bool HeadersHas(DesktopJsHandle headers, string name) => headers.As<DesktopHeadersState>().Has(name);
    internal static string[] HeadersGetSetCookie(DesktopJsHandle headers) => [.. headers.As<DesktopHeadersState>().GetSetCookie()];

    internal static string HeadersEntriesJson(DesktopJsHandle headers)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartArray();
            foreach (var kv in headers.As<DesktopHeadersState>().GetAll())
            {
                w.WriteStartArray();
                w.WriteStringValue(kv.Key);
                w.WriteStringValue(kv.Value);
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buf.WrittenSpan);
    }

    // --- Response ---

    internal static DesktopJsHandle ResCreateText(string? body, int status, string? statusText, DesktopJsHandle? headers)
    {
        var hdr = headers?.As<DesktopHeadersState>().Clone() ?? new DesktopHeadersState();
        var bytes = body is null ? null : Encoding.UTF8.GetBytes(body);
        return new DesktopJsHandle(new DesktopResponseState(status, statusText, hdr, bytes));
    }

    internal static DesktopJsHandle ResCreateBytes(byte[] body, int status, string? statusText, DesktopJsHandle? headers)
    {
        var hdr = headers?.As<DesktopHeadersState>().Clone() ?? new DesktopHeadersState();
        return new DesktopJsHandle(new DesktopResponseState(status, statusText, hdr, body));
    }

    internal static DesktopJsHandle ResCreateStream(DesktopJsHandle stream, int status, string? statusText, DesktopJsHandle? headers)
    {
        var hdr = headers?.As<DesktopHeadersState>().Clone() ?? new DesktopHeadersState();
        return new DesktopJsHandle(new DesktopResponseState(status, statusText, hdr, null, stream.As<DesktopBodyStreamState>()));
    }

    internal static DesktopJsHandle ResCreateRedirect(string url, int status)
    {
        var hdr = new DesktopHeadersState();
        hdr.Set("Location", url);
        return new DesktopJsHandle(new DesktopResponseState(status, null, hdr));
    }

    internal static DesktopJsHandle ResCreateWebSocket(DesktopJsHandle clientWebSocket, DesktopJsHandle? headers)
    {
        var hdr = headers?.As<DesktopHeadersState>().Clone() ?? new DesktopHeadersState();
        return new DesktopJsHandle(new DesktopResponseState(101, "Switching Protocols", hdr, null, null, clientWebSocket.As<DesktopWebSocketState>()));
    }

    internal static int ResGetStatus(DesktopJsHandle response) => response.As<DesktopResponseState>().Status;
    internal static string ResGetStatusText(DesktopJsHandle response) => response.As<DesktopResponseState>().StatusText;
    internal static bool ResGetOk(DesktopJsHandle response)
    {
        var s = response.As<DesktopResponseState>().Status;
        return s is >= 200 and < 300;
    }

    internal static DesktopJsHandle ResGetHeaders(DesktopJsHandle response) => new(response.As<DesktopResponseState>().Headers);

    internal static DesktopJsHandle? ResGetBody(DesktopJsHandle response)
    {
        var bs = response.As<DesktopResponseState>().BodyStream;
        return bs is null ? null : new DesktopJsHandle(bs);
    }

    internal static async Task<string> ResTextAsync(DesktopJsHandle response)
        => Encoding.UTF8.GetString(await response.As<DesktopResponseState>().ReadAllBytesAsync().ConfigureAwait(false));

    internal static Task<byte[]> ResBytesAsync(DesktopJsHandle response)
        => response.As<DesktopResponseState>().ReadAllBytesAsync();

    internal static DesktopJsHandle ResClone(DesktopJsHandle response) => new(response.As<DesktopResponseState>().Clone());

    // --- Streams & SSE ---

    internal static DesktopJsHandle StreamGetReader(DesktopJsHandle stream) => new(stream.As<DesktopBodyStreamState>());
    internal static Task<byte[]?> StreamReadChunkAsync(DesktopJsHandle reader) => reader.As<DesktopBodyStreamState>().ReadChunkAsync();
    internal static void StreamReleaseReader(DesktopJsHandle reader) { }
    internal static Task StreamCancelAsync(DesktopJsHandle stream) => stream.As<DesktopBodyStreamState>().CancelAsync();

    internal static DesktopJsHandle[] SseCreateTransformStream()
    {
        var channel = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
        var state = new DesktopBodyStreamState(channel);
        return [new DesktopJsHandle(state), new DesktopJsHandle(state)];
    }

    internal static async Task SseWriteChunkAsync(DesktopJsHandle writer, byte[] bytes)
    {
        var cw = writer.As<DesktopBodyStreamState>().Writer
            ?? throw new InvalidOperationException("Target stream does not support SSE writes.");
        await cw.WriteAsync(bytes).ConfigureAwait(false);
    }

    internal static Task SseCloseAsync(DesktopJsHandle writer)
    {
        writer.As<DesktopBodyStreamState>().Writer?.TryComplete();
        return Task.CompletedTask;
    }

    internal static Task SseAbortAsync(DesktopJsHandle writer, string reason)
    {
        writer.As<DesktopBodyStreamState>().Writer?.TryComplete(new SharpFlareException(reason));
        return Task.CompletedTask;
    }

    // --- Global fetch & Service Bindings ---

    internal static async Task<DesktopJsHandle> FetchUrlAsync(string url, string method, DesktopJsHandle? headers, string? textBody, byte[]? bytesBody, string? cfOptionsJson)
    {
        var handler = FakeCfFetch.ActiveHandler
            ?? throw new InvalidOperationException("No FakeCfFetch handler is registered in desktop test scope. Call 'using var _ = FakeCfFetch.Intercept(...);'.");

        var hdr = headers?.As<DesktopHeadersState>().Clone() ?? new DesktopHeadersState();
        var body = bytesBody ?? (textBody is not null ? Encoding.UTF8.GetBytes(textBody) : null);
        using var req = new CfRequest(new DesktopJsHandle(new DesktopRequestState(method, url, hdr, body)));
        var init = ParseFetchInit(method, headers, textBody, bytesBody, cfOptionsJson);
        var resp = await handler(req, init).ConfigureAwait(false);
        return resp.NativeHandle;
    }

    internal static async Task<DesktopJsHandle> FetchRequestAsync(DesktopJsHandle request, string? cfOptionsJson)
    {
        var handler = FakeCfFetch.ActiveHandler
            ?? throw new InvalidOperationException("No FakeCfFetch handler is registered in desktop test scope. Call 'using var _ = FakeCfFetch.Intercept(...);'.");

        var req = new CfRequest(request);
        var init = ParseFetchInit(req.Method, null, null, null, cfOptionsJson);
        var resp = await handler(req, init).ConfigureAwait(false);
        return resp.NativeHandle;
    }

    internal static async Task<DesktopJsHandle> ServiceFetchUrlAsync(DesktopJsHandle fetcher, string url, string method, DesktopJsHandle? headers, string? textBody, byte[]? bytesBody)
    {
        var hdr = headers?.As<DesktopHeadersState>().Clone() ?? new DesktopHeadersState();
        var body = bytesBody ?? (textBody is not null ? Encoding.UTF8.GetBytes(textBody) : null);
        using var req = new CfRequest(new DesktopJsHandle(new DesktopRequestState(method, url, hdr, body)));
        return await ServiceFetchRequestAsync(fetcher, req.NativeHandle).ConfigureAwait(false);
    }

    internal static async Task<DesktopJsHandle> ServiceFetchRequestAsync(DesktopJsHandle fetcher, DesktopJsHandle request)
    {
        var req = new CfRequest(request);
        if (fetcher.Target is DesktopServiceBinding svc)
        {
            var resp = await svc.Handler(req).ConfigureAwait(false);
            return resp.NativeHandle;
        }
        if (fetcher.Target is DesktopDoStubState stub)
        {
            var resp = await stub.Namespace.DispatchFetchAsync(stub.Id, req).ConfigureAwait(false);
            return resp.NativeHandle;
        }
        throw new InvalidOperationException($"Unsupported desktop fetcher target '{fetcher.Target.GetType().Name}'.");
    }

    // --- Cache API ---

    internal static DesktopJsHandle CacheDefault()
        => new(FakeCfCache.ActiveDefault ?? NamedCaches.GetOrAdd("default", _ => new FakeCfCache()));

    internal static Task<DesktopJsHandle> CacheOpenAsync(string name)
        => Task.FromResult(new DesktopJsHandle(NamedCaches.GetOrAdd(name, _ => new FakeCfCache())));

    internal static Task<DesktopJsHandle?> CacheMatchUrlAsync(DesktopJsHandle cache, string url, bool ignoreMethod)
    {
        var found = cache.As<FakeCfCache>().Match($"GET:{url}");
        return Task.FromResult(found is null ? null : new DesktopJsHandle(found));
    }

    internal static Task<DesktopJsHandle?> CacheMatchRequestAsync(DesktopJsHandle cache, DesktopJsHandle request, bool ignoreMethod)
    {
        var req = request.As<DesktopRequestState>();
        var method = ignoreMethod ? "GET" : req.Method.ToUpperInvariant();
        var found = cache.As<FakeCfCache>().Match($"{method}:{req.Url}");
        return Task.FromResult(found is null ? null : new DesktopJsHandle(found));
    }

    internal static Task CachePutUrlAsync(DesktopJsHandle cache, string url, DesktopJsHandle response)
    {
        cache.As<FakeCfCache>().Put($"GET:{url}", response.As<DesktopResponseState>());
        return Task.CompletedTask;
    }

    internal static Task CachePutRequestAsync(DesktopJsHandle cache, DesktopJsHandle request, DesktopJsHandle response)
    {
        var req = request.As<DesktopRequestState>();
        cache.As<FakeCfCache>().Put($"{req.Method.ToUpperInvariant()}:{req.Url}", response.As<DesktopResponseState>());
        return Task.CompletedTask;
    }

    internal static Task<bool> CacheDeleteUrlAsync(DesktopJsHandle cache, string url, bool ignoreMethod)
        => Task.FromResult(cache.As<FakeCfCache>().Delete($"GET:{url}"));

    internal static Task<bool> CacheDeleteRequestAsync(DesktopJsHandle cache, DesktopJsHandle request, bool ignoreMethod)
    {
        var req = request.As<DesktopRequestState>();
        var method = ignoreMethod ? "GET" : req.Method.ToUpperInvariant();
        return Task.FromResult(cache.As<FakeCfCache>().Delete($"{method}:{req.Url}"));
    }

    // --- Scheduled Events ---

    internal static string ScheduledGetCron(DesktopJsHandle controller) => controller.As<FakeCfScheduledEvent>().Cron;
    internal static double ScheduledGetTimeMs(DesktopJsHandle controller) => controller.As<FakeCfScheduledEvent>().ScheduledTime.ToUnixTimeMilliseconds();
    internal static void ScheduledNoRetry(DesktopJsHandle controller) => controller.As<FakeCfScheduledEvent>().NoRetryCalled = true;

    // --- Tail Events ---

    internal static string TailSerializeEventsJson(DesktopJsHandle events) => events.As<string>();

    // --- Workers KV ---

    internal static Task<string?> KvGetTextAsync(DesktopJsHandle kv, string key, int? cacheTtl) => kv.As<FakeCfKvNamespace>().GetTextAsync(key);
    internal static Task<byte[]?> KvGetBytesAsync(DesktopJsHandle kv, string key, int? cacheTtl) => kv.As<FakeCfKvNamespace>().GetBytesAsync(key);
    internal static Task<string> KvGetWithMetadataJsonAsync(DesktopJsHandle kv, string key, int? cacheTtl) => Task.FromResult(kv.As<FakeCfKvNamespace>().GetWithMetadataJson(key));
    internal static Task KvPutTextAsync(DesktopJsHandle kv, string key, string value, int? expiration, int? expirationTtl, string? metadataJson)
    {
        kv.As<FakeCfKvNamespace>().PutText(key, value, expiration, expirationTtl, metadataJson);
        return Task.CompletedTask;
    }
    internal static Task KvPutBytesAsync(DesktopJsHandle kv, string key, byte[] value, int? expiration, int? expirationTtl, string? metadataJson)
    {
        kv.As<FakeCfKvNamespace>().PutBytes(key, value, expiration, expirationTtl, metadataJson);
        return Task.CompletedTask;
    }
    internal static Task KvDeleteAsync(DesktopJsHandle kv, string key)
    {
        kv.As<FakeCfKvNamespace>().Delete(key);
        return Task.CompletedTask;
    }
    internal static Task<string> KvListJsonAsync(DesktopJsHandle kv, string? prefix, int? limit, string? cursor)
        => Task.FromResult(kv.As<FakeCfKvNamespace>().ListJson(prefix, limit, cursor));

    // --- R2 Object Storage ---

    internal static Task<DesktopJsHandle?> R2GetAsync(DesktopJsHandle bucket, string key, string? optionsJson)
    {
        var view = bucket.As<FakeCfR2Bucket>().Get(key, optionsJson);
        return Task.FromResult(view is null ? null : new DesktopJsHandle(view));
    }

    internal static Task<DesktopJsHandle?> R2HeadAsync(DesktopJsHandle bucket, string key)
    {
        var view = bucket.As<FakeCfR2Bucket>().Head(key);
        return Task.FromResult(view is null ? null : new DesktopJsHandle(view));
    }

    internal static Task<DesktopJsHandle?> R2PutTextAsync(DesktopJsHandle bucket, string key, string value, string? optionsJson)
    {
        var view = bucket.As<FakeCfR2Bucket>().Put(key, Encoding.UTF8.GetBytes(value), optionsJson);
        return Task.FromResult<DesktopJsHandle?>(new DesktopJsHandle(view));
    }

    internal static Task<DesktopJsHandle?> R2PutBytesAsync(DesktopJsHandle bucket, string key, byte[] value, string? optionsJson)
    {
        var view = bucket.As<FakeCfR2Bucket>().Put(key, value, optionsJson);
        return Task.FromResult<DesktopJsHandle?>(new DesktopJsHandle(view));
    }

    internal static async Task<DesktopJsHandle?> R2PutStreamAsync(DesktopJsHandle bucket, string key, DesktopJsHandle stream, string? optionsJson)
    {
        var bytes = await stream.As<DesktopBodyStreamState>().ReadAllBytesAsync().ConfigureAwait(false);
        var view = bucket.As<FakeCfR2Bucket>().Put(key, bytes, optionsJson);
        return new DesktopJsHandle(view);
    }

    internal static Task R2DeleteAsync(DesktopJsHandle bucket, string[] keys)
    {
        bucket.As<FakeCfR2Bucket>().Delete(keys);
        return Task.CompletedTask;
    }

    internal static Task<string> R2ListJsonAsync(DesktopJsHandle bucket, string? prefix, int? limit, string? cursor, string? delimiter)
        => Task.FromResult(bucket.As<FakeCfR2Bucket>().ListJson(prefix, limit, cursor, delimiter));

    internal static string R2ObjectMetadataJson(DesktopJsHandle r2Object)
        => FakeCfR2Bucket.SerializeObjectMeta(r2Object.As<FakeCfR2Bucket.ObjectView>());

    internal static DesktopJsHandle? R2ObjectGetBody(DesktopJsHandle r2Object)
    {
        var view = r2Object.As<FakeCfR2Bucket.ObjectView>();
        return view.Slice is null ? null : new DesktopJsHandle(new DesktopBodyStreamState(view.Slice));
    }

    internal static Task<string> R2ObjectTextAsync(DesktopJsHandle r2Object)
    {
        var view = r2Object.As<FakeCfR2Bucket.ObjectView>();
        var bytes = view.Slice ?? view.Stored.Bytes;
        return Task.FromResult(Encoding.UTF8.GetString(bytes));
    }

    internal static Task<byte[]> R2ObjectBytesAsync(DesktopJsHandle r2Object)
    {
        var view = r2Object.As<FakeCfR2Bucket.ObjectView>();
        return Task.FromResult(view.Slice ?? view.Stored.Bytes);
    }

    // --- D1 SQL Database ---

    internal static DesktopJsHandle D1Prepare(DesktopJsHandle db, string query)
        => new(new FakeCfD1Database.StatementState(db.As<FakeCfD1Database>(), query));

    internal static DesktopJsHandle D1BindJson(DesktopJsHandle stmt, string paramsJson)
    {
        var s = stmt.As<FakeCfD1Database.StatementState>();
        return new DesktopJsHandle(new FakeCfD1Database.StatementState(s.Db, s.Sql, paramsJson, FakeCfD1Database.DecodeParamsJson(paramsJson)));
    }

    internal static Task<string> D1AllJsonAsync(DesktopJsHandle stmt)
    {
        var s = stmt.As<FakeCfD1Database.StatementState>();
        return Task.FromResult(s.Db.ExecuteAll(s));
    }

    internal static Task<string?> D1FirstJsonAsync(DesktopJsHandle stmt, string? columnName)
    {
        var s = stmt.As<FakeCfD1Database.StatementState>();
        return Task.FromResult(s.Db.ExecuteFirst(s, columnName));
    }

    internal static Task<string> D1RunJsonAsync(DesktopJsHandle stmt)
    {
        var s = stmt.As<FakeCfD1Database.StatementState>();
        return Task.FromResult(s.Db.ExecuteRun(s));
    }

    internal static Task<string> D1RawJsonAsync(DesktopJsHandle stmt, bool columnNames)
    {
        var s = stmt.As<FakeCfD1Database.StatementState>();
        return Task.FromResult(s.Db.ExecuteRaw(s, columnNames));
    }

    internal static Task<string> D1ExecJsonAsync(DesktopJsHandle db, string query)
        => Task.FromResult(db.As<FakeCfD1Database>().ExecuteDdl(query));

    internal static Task<string> D1BatchJsonAsync(DesktopJsHandle db, DesktopJsHandle[] statements)
    {
        var fakeDb = db.As<FakeCfD1Database>();
        var results = new List<string>(statements.Length);
        foreach (var h in statements)
        {
            results.Add(fakeDb.ExecuteAll(h.As<FakeCfD1Database.StatementState>()));
        }
        return Task.FromResult("[" + string.Join(",", results) + "]");
    }

    // --- Queues ---

    internal static Task QueueSendTextAsync(DesktopJsHandle queue, string body, string contentType, int? delaySeconds)
    {
        queue.As<FakeCfQueue>().Record(body, null, contentType, delaySeconds);
        return Task.CompletedTask;
    }

    internal static Task QueueSendJsonAsync(DesktopJsHandle queue, string jsonBody, int? delaySeconds)
    {
        queue.As<FakeCfQueue>().Record(jsonBody, null, "json", delaySeconds);
        return Task.CompletedTask;
    }

    internal static Task QueueSendBytesAsync(DesktopJsHandle queue, byte[] body, int? delaySeconds)
    {
        queue.As<FakeCfQueue>().Record(null, body, "bytes", delaySeconds);
        return Task.CompletedTask;
    }

    internal static Task QueueSendBatchJsonAsync(DesktopJsHandle queue, string batchJson, int? delaySeconds)
    {
        var q = queue.As<FakeCfQueue>();
        using var doc = JsonDocument.Parse(batchJson);
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var body = item.GetProperty("body").GetRawText();
                var ct = item.TryGetProperty("contentType", out var ctEl) ? ctEl.GetString() ?? "json" : "json";
                var ds = item.TryGetProperty("delaySeconds", out var dsEl) && dsEl.TryGetInt32(out var dsv) ? dsv : delaySeconds;
                q.Record(body, null, ct, ds);
            }
        }
        return Task.CompletedTask;
    }

    internal static string QueueBatchGetQueueName(DesktopJsHandle batch) => batch.As<FakeCfQueue.BatchState>().QueueName;

    internal static DesktopJsHandle[] QueueBatchGetMessages(DesktopJsHandle batch)
        => batch.As<FakeCfQueue.BatchState>().Messages.Select(m => new DesktopJsHandle(m)).ToArray();

    internal static void QueueBatchAckAll(DesktopJsHandle batch)
    {
        var b = batch.As<FakeCfQueue.BatchState>();
        b.AckAllCalled = true;
        foreach (var m in b.Messages) m.Acked = true;
    }

    internal static void QueueBatchRetryAll(DesktopJsHandle batch, int? delaySeconds)
    {
        var b = batch.As<FakeCfQueue.BatchState>();
        b.RetryAllCalled = true;
        b.RetryAllDelaySeconds = delaySeconds;
        foreach (var m in b.Messages)
        {
            m.Retried = true;
            m.RetryDelaySeconds = delaySeconds;
        }
    }

    internal static string QueueMessageGetMetaJson(DesktopJsHandle message)
    {
        var m = message.As<FakeQueueIncomingMessage>();
        return SharpFlareJson.WriteObject(w =>
        {
            w.WriteString("id"u8, m.Id);
            w.WriteNumber("timestampMs"u8, m.Timestamp.ToUnixTimeMilliseconds());
            w.WriteNumber("attempts"u8, m.Attempts);
        });
    }

    internal static string QueueMessageGetBodyText(DesktopJsHandle message)
    {
        var m = message.As<FakeQueueIncomingMessage>();
        return m.TextBody ?? (m.BytesBody is not null ? Encoding.UTF8.GetString(m.BytesBody) : string.Empty);
    }

    internal static byte[]? QueueMessageGetBodyBytes(DesktopJsHandle message)
    {
        var m = message.As<FakeQueueIncomingMessage>();
        return m.BytesBody ?? (m.TextBody is not null ? Encoding.UTF8.GetBytes(m.TextBody) : null);
    }

    internal static void QueueMessageAck(DesktopJsHandle message) => message.As<FakeQueueIncomingMessage>().Acked = true;

    internal static void QueueMessageRetry(DesktopJsHandle message, int? delaySeconds)
    {
        var m = message.As<FakeQueueIncomingMessage>();
        m.Retried = true;
        m.RetryDelaySeconds = delaySeconds;
    }

    // --- Durable Objects ---

    internal static DesktopJsHandle DoIdFromName(DesktopJsHandle ns, string name) => new(ns.As<FakeCfDurableObjectNamespace>().IdFromName(name));
    internal static DesktopJsHandle DoIdFromString(DesktopJsHandle ns, string hexId) => new(ns.As<FakeCfDurableObjectNamespace>().IdFromString(hexId));
    internal static DesktopJsHandle DoNewUniqueId(DesktopJsHandle ns, string? jurisdiction) => new(ns.As<FakeCfDurableObjectNamespace>().NewUniqueId());
    internal static string DoIdToString(DesktopJsHandle id) => id.As<DesktopDoIdState>().HexId;
    internal static string? DoIdGetName(DesktopJsHandle id) => id.As<DesktopDoIdState>().Name;
    internal static DesktopJsHandle DoGetStub(DesktopJsHandle ns, DesktopJsHandle id) => new(new DesktopDoStubState(ns.As<FakeCfDurableObjectNamespace>(), id.As<DesktopDoIdState>()));
    internal static DesktopJsHandle DoStateGetId(DesktopJsHandle state)
    {
        var s = state.As<FakeCfDurableObjectState>();
        return new DesktopJsHandle(new DesktopDoIdState(s.HexId, s.Name));
    }
    internal static DesktopJsHandle DoStateGetStorage(DesktopJsHandle state) => new(state.As<FakeCfDurableObjectState>());

    internal static async Task DoStateBlockConcurrencyWhileAsync(DesktopJsHandle state, Action<DesktopJsHandle> startCallback)
    {
        var deferred = new DesktopDeferredState();
        startCallback(new DesktopJsHandle(deferred));
        await deferred.Task.ConfigureAwait(false);
    }

    internal static void DoStateAcceptWebSocket(DesktopJsHandle state, DesktopJsHandle ws, string[]? tags)
        => state.As<FakeCfDurableObjectState>().AcceptWebSocket(ws, tags);

    internal static DesktopJsHandle[] DoStateGetWebSockets(DesktopJsHandle state, string? tag)
        => state.As<FakeCfDurableObjectState>().GetWebSockets(tag);

    internal static Task<string?> DoStorageGetJsonAsync(DesktopJsHandle storage, string key)
        => Task.FromResult(storage.As<FakeCfDurableObjectState>().StorageGetJson(key));

    internal static Task<string> DoStorageGetManyJsonAsync(DesktopJsHandle storage, string[] keys)
        => Task.FromResult(storage.As<FakeCfDurableObjectState>().StorageGetManyJson(keys));

    internal static Task DoStoragePutJsonAsync(DesktopJsHandle storage, string key, string jsonValue)
    {
        storage.As<FakeCfDurableObjectState>().StoragePutJson(key, jsonValue);
        return Task.CompletedTask;
    }

    internal static Task DoStoragePutManyJsonAsync(DesktopJsHandle storage, string entriesJson)
    {
        storage.As<FakeCfDurableObjectState>().StoragePutManyJson(entriesJson);
        return Task.CompletedTask;
    }

    internal static Task<bool> DoStorageDeleteAsync(DesktopJsHandle storage, string key)
        => Task.FromResult(storage.As<FakeCfDurableObjectState>().StorageDelete(key));

    internal static Task<int> DoStorageDeleteManyAsync(DesktopJsHandle storage, string[] keys)
        => Task.FromResult(storage.As<FakeCfDurableObjectState>().StorageDeleteMany(keys));

    internal static Task DoStorageDeleteAllAsync(DesktopJsHandle storage)
    {
        storage.As<FakeCfDurableObjectState>().StorageDeleteAll();
        return Task.CompletedTask;
    }

    internal static Task<string> DoStorageListJsonAsync(DesktopJsHandle storage, string? prefix, int? limit, bool reverse)
        => Task.FromResult(storage.As<FakeCfDurableObjectState>().StorageListJson(prefix, limit, reverse));

    internal static Task<double?> DoStorageGetAlarmAsync(DesktopJsHandle storage)
        => Task.FromResult(storage.As<FakeCfDurableObjectState>().GetAlarmMs());

    internal static Task DoStorageSetAlarmAsync(DesktopJsHandle storage, double scheduledTimeMs)
    {
        storage.As<FakeCfDurableObjectState>().SetAlarmMs(scheduledTimeMs);
        return Task.CompletedTask;
    }

    internal static Task DoStorageDeleteAlarmAsync(DesktopJsHandle storage)
    {
        storage.As<FakeCfDurableObjectState>().DeleteAlarm();
        return Task.CompletedTask;
    }

    internal static double DoSqlGetDatabaseSize(DesktopJsHandle storage)
        => storage.As<FakeCfDurableObjectState>().DatabaseSize;

    internal static string DoSqlExecJson(DesktopJsHandle storage, string query, string paramsJson)
        => storage.As<FakeCfDurableObjectState>().SqlExecJson(query, paramsJson);

    // --- Workers AI ---

    internal static async Task<string> AiRunJsonAsync(DesktopJsHandle ai, string model, string inputJson)
    {
        var result = await ai.As<DesktopAiBinding>().Handler(model, inputJson).ConfigureAwait(false);
        return result as string ?? FakeCfD1Database.SerializeArbitraryValue(result);
    }

    internal static async Task<byte[]> AiRunBytesAsync(DesktopJsHandle ai, string model, string inputJson)
    {
        var result = await ai.As<DesktopAiBinding>().Handler(model, inputJson).ConfigureAwait(false);
        return result switch
        {
            byte[] bytes => bytes,
            string s => Encoding.UTF8.GetBytes(s),
            _ => Encoding.UTF8.GetBytes(FakeCfD1Database.SerializeArbitraryValue(result)),
        };
    }

    internal static async Task<DesktopJsHandle> AiRunStreamAsync(DesktopJsHandle ai, string model, string inputJson)
    {
        var result = await ai.As<DesktopAiBinding>().Handler(model, inputJson).ConfigureAwait(false);
        return result switch
        {
            CfBodyStream bs => bs.NativeHandle,
            Stream s => new DesktopJsHandle(new DesktopBodyStreamState(s)),
            byte[] bytes => new DesktopJsHandle(new DesktopBodyStreamState(bytes)),
            string s => new DesktopJsHandle(new DesktopBodyStreamState(Encoding.UTF8.GetBytes(s))),
            _ => new DesktopJsHandle(new DesktopBodyStreamState(Encoding.UTF8.GetBytes(FakeCfD1Database.SerializeArbitraryValue(result)))),
        };
    }

    // --- Vectorize ---

    internal static Task<string> VectorizeQueryJsonAsync(DesktopJsHandle index, double[] vector, string? optionsJson)
        => Task.FromResult(index.As<FakeCfVectorizeIndex>().Query(vector, optionsJson));

    internal static Task<string> VectorizeInsertJsonAsync(DesktopJsHandle index, string vectorsJson)
        => Task.FromResult(index.As<FakeCfVectorizeIndex>().Upsert(vectorsJson, overwrite: false));

    internal static Task<string> VectorizeUpsertJsonAsync(DesktopJsHandle index, string vectorsJson)
        => Task.FromResult(index.As<FakeCfVectorizeIndex>().Upsert(vectorsJson, overwrite: true));

    internal static Task<string> VectorizeGetByIdsJsonAsync(DesktopJsHandle index, string[] ids)
        => Task.FromResult(index.As<FakeCfVectorizeIndex>().GetByIds(ids));

    internal static Task<string> VectorizeDeleteByIdsJsonAsync(DesktopJsHandle index, string[] ids)
        => Task.FromResult(index.As<FakeCfVectorizeIndex>().DeleteByIds(ids));

    // --- Hyperdrive ---

    internal static string HyperdriveGetInfoJson(DesktopJsHandle hyperdrive)
    {
        var hd = hyperdrive.As<DesktopHyperdriveBinding>();
        return SharpFlareJson.WriteObject(w =>
        {
            w.WriteString("connectionString"u8, hd.ConnectionString);
            w.WriteString("host"u8, hd.Host);
            w.WriteNumber("port"u8, hd.Port);
            w.WriteString("user"u8, hd.User);
            w.WriteString("password"u8, hd.Password);
            w.WriteString("database"u8, hd.Database);
        });
    }

    // --- Direct TCP/TLS Sockets ---

    private sealed class DesktopTcpSocketState : IDisposable
    {
        public TcpClient Client { get; }
        public NetworkStream Stream { get; }
        public DesktopBodyStreamState Readable { get; }

        public DesktopTcpSocketState(TcpClient client)
        {
            Client = client;
            Stream = client.GetStream();
            Readable = new DesktopBodyStreamState(Stream);
        }

        public void Dispose()
        {
            Stream.Dispose();
            Client.Dispose();
        }
    }

    internal static async Task<DesktopJsHandle> SocketConnectAsync(string hostname, int port, string? optionsJson)
    {
        var client = new TcpClient();
        await client.ConnectAsync(hostname, port).ConfigureAwait(false);
        var state = new DesktopTcpSocketState(client);
        return new DesktopJsHandle(state, () => state.Dispose());
    }

    internal static DesktopJsHandle SocketGetReadable(DesktopJsHandle socket)
        => new(socket.As<DesktopTcpSocketState>().Readable);

    internal static Task SocketWriteAsync(DesktopJsHandle socket, byte[] bytes)
        => socket.As<DesktopTcpSocketState>().Stream.WriteAsync(bytes, 0, bytes.Length);

    internal static DesktopJsHandle SocketStartTls(DesktopJsHandle socket, string? expectedServerHostname)
        => throw new PlatformNotSupportedException("StartTls on CfSocket is provided by Cloudflare Workers runtime; test TLS sockets in workerd.");

    internal static Task SocketCloseAsync(DesktopJsHandle socket)
    {
        socket.As<DesktopTcpSocketState>().Dispose();
        return Task.CompletedTask;
    }

    internal static Task<string> SocketGetInfoJson(DesktopJsHandle socket)
    {
        var s = socket.As<DesktopTcpSocketState>();
        return Task.FromResult(SharpFlareJson.WriteObject(w =>
        {
            w.WriteString("remoteAddress"u8, s.Client.Client.RemoteEndPoint?.ToString());
            w.WriteString("localAddress"u8, s.Client.Client.LocalEndPoint?.ToString());
            w.WriteBoolean("upgraded"u8, false);
            w.WriteString("secureTransport"u8, "off");
        }));
    }

    // --- WebSockets ---

    internal static DesktopJsHandle[] WsCreatePair()
    {
        var a = new DesktopWebSocketState();
        var b = new DesktopWebSocketState();
        a.Peer = b;
        b.Peer = a;
        return [new DesktopJsHandle(a), new DesktopJsHandle(b)];
    }

    internal static void WsAccept(DesktopJsHandle ws) => ws.As<DesktopWebSocketState>().Accept();
    internal static void WsSendText(DesktopJsHandle ws, string message) => ws.As<DesktopWebSocketState>().SendText(message);
    internal static void WsSendBytes(DesktopJsHandle ws, byte[] message) => ws.As<DesktopWebSocketState>().SendBytes(message);
    internal static void WsClose(DesktopJsHandle ws, int? code, string? reason) => ws.As<DesktopWebSocketState>().Close(code, reason);
    internal static void WsOnMessage(DesktopJsHandle ws, Action<string?, byte[]?> handler) => ws.As<DesktopWebSocketState>().OnMessage(handler);
    internal static void WsOnClose(DesktopJsHandle ws, Action<int, string, bool> handler) => ws.As<DesktopWebSocketState>().OnClose(handler);
    internal static void WsOnError(DesktopJsHandle ws, Action<string> handler) => ws.As<DesktopWebSocketState>().OnError(handler);

    // --- Helpers ---

    private static List<(string Key, string Value)> ParseQueryPairs(string url)
    {
        var list = new List<(string, string)>();
        var qIdx = url.IndexOf('?');
        if (qIdx < 0 || qIdx == url.Length - 1) return list;

        var query = url[(qIdx + 1)..];
        var hashIdx = query.IndexOf('#');
        if (hashIdx >= 0) query = query[..hashIdx];

        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var key = eq >= 0 ? Uri.UnescapeDataString(part[..eq].Replace('+', ' ')) : Uri.UnescapeDataString(part.Replace('+', ' '));
            var val = eq >= 0 ? Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' ')) : string.Empty;
            list.Add((key, val));
        }
        return list;
    }

    private static CfFetchInit? ParseFetchInit(string method, DesktopJsHandle? headers, string? textBody, byte[]? bytesBody, string? cfOptionsJson)
    {
        if (cfOptionsJson is null && headers is null && textBody is null && bytesBody is null)
            return new CfFetchInit { Method = method };

        int? cacheTtl = null;
        bool? cacheEverything = null;
        string? cacheKey = null;
        if (!string.IsNullOrEmpty(cfOptionsJson))
        {
            using var doc = JsonDocument.Parse(cfOptionsJson);
            if (doc.RootElement.TryGetProperty("cacheTtl", out var ttl) && ttl.TryGetInt32(out var ttlV)) cacheTtl = ttlV;
            if (doc.RootElement.TryGetProperty("cacheEverything", out var ce)) cacheEverything = ce.ValueKind == JsonValueKind.True;
            if (doc.RootElement.TryGetProperty("cacheKey", out var ck) && ck.ValueKind == JsonValueKind.String) cacheKey = ck.GetString();
        }

        return new CfFetchInit
        {
            Method = method,
            Headers = headers is not null ? new CfHeaders(headers.As<DesktopHeadersState>().Clone() is var cloned ? new DesktopJsHandle(cloned) : throw new InvalidOperationException()) : null,
            TextBody = textBody,
            BytesBody = bytesBody,
            CacheTtl = cacheTtl,
            CacheEverything = cacheEverything,
            CacheKey = cacheKey,
        };
    }
}
#endif
