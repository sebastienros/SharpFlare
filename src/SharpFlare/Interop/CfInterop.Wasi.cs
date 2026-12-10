#if SHARPFLARE_WASI
using System.Threading.Tasks;

namespace SharpFlare.Interop;

/// <summary>
/// .NET 12 NativeAOT WASI host imports bridged via <see cref="WasiHostRuntime"/> to <c>sharpflare-host.mjs</c>.
/// </summary>
internal static class CfInterop
{
    // --- Environment (env) ---

    internal static string? EnvGetString(WasiJsHandle env, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(env); a.AddString(name);
        return WasiHostRuntime.InvokeSync<string?>("envGetString"u8, WasiReturnKind.String, in a);
    }

    internal static bool EnvHasBinding(WasiJsHandle env, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(env); a.AddString(name);
        return WasiHostRuntime.InvokeSync<bool>("envHasBinding"u8, WasiReturnKind.Bool, in a);
    }

    internal static WasiJsHandle? EnvGetBinding(WasiJsHandle env, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(env); a.AddString(name);
        return WasiHostRuntime.InvokeSync<WasiJsHandle?>("envGetBinding"u8, WasiReturnKind.Handle, in a);
    }

    internal static string[] EnvListBindings(WasiJsHandle env)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(env);
        return WasiHostRuntime.InvokeSync<string[]>("envListBindings"u8, WasiReturnKind.StringArray, in a);
    }

    // --- ExecutionContext (ctx) & Deferred Promises ---

    internal static WasiJsHandle CtxWaitUntilDeferred(WasiJsHandle ctx)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ctx);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("ctxWaitUntilDeferred"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle DoStateWaitUntilDeferred(WasiJsHandle state)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(state);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("doStateWaitUntilDeferred"u8, WasiReturnKind.Handle, in a);
    }

    internal static void DeferredResolve(WasiJsHandle deferred)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(deferred);
        WasiHostRuntime.InvokeSyncVoid("deferredResolve"u8, in a);
    }

    internal static void DeferredReject(WasiJsHandle deferred, string message)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(deferred); a.AddString(message);
        WasiHostRuntime.InvokeSyncVoid("deferredReject"u8, in a);
    }

    internal static void CtxPassThroughOnException(WasiJsHandle ctx)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ctx);
        WasiHostRuntime.InvokeSyncVoid("ctxPassThroughOnException"u8, in a);
    }

    // --- Request ---

    internal static WasiJsHandle ReqCreate(string url, string method, WasiJsHandle? headers, string? textBody, byte[]? bytesBody, WasiJsHandle? bodyStream)
    {
        using var a = new WasiArgPacker();
        a.AddString(url); a.AddString(method); a.AddHandle(headers); a.AddString(textBody); a.AddBytes(bytesBody); a.AddHandle(bodyStream);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("reqCreate"u8, WasiReturnKind.Handle, in a);
    }

    internal static string ReqGetMethod(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<string>("reqGetMethod"u8, WasiReturnKind.String, in a);
    }

    internal static string ReqGetUrl(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<string>("reqGetUrl"u8, WasiReturnKind.String, in a);
    }

    internal static string ReqGetPathname(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<string>("reqGetPathname"u8, WasiReturnKind.String, in a);
    }

    internal static string? ReqGetQueryParam(WasiJsHandle request, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request); a.AddString(name);
        return WasiHostRuntime.InvokeSync<string?>("reqGetQueryParam"u8, WasiReturnKind.String, in a);
    }

    internal static string ReqGetQueryJson(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<string>("reqGetQueryJson"u8, WasiReturnKind.String, in a);
    }

    internal static string DecodeUriComponent(string value)
    {
        using var a = new WasiArgPacker();
        a.AddString(value);
        return WasiHostRuntime.InvokeSync<string>("decodeUriComponent"u8, WasiReturnKind.String, in a);
    }

    internal static WasiJsHandle ReqGetHeaders(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("reqGetHeaders"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle? ReqGetBody(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<WasiJsHandle?>("reqGetBody"u8, WasiReturnKind.Handle, in a);
    }

    internal static string? ReqGetCfJson(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<string?>("reqGetCfJson"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> ReqTextAsync(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeAsync<string>("reqTextAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<byte[]> ReqBytesAsync(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeAsync<byte[]>("reqBytesAsync"u8, WasiReturnKind.Bytes, in a);
    }

    internal static WasiJsHandle ReqClone(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("reqClone"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle> ReqFormDataReadAsync(WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("reqFormDataReadAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static string FormDataGetMetaJson(WasiJsHandle fdResult)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(fdResult);
        return WasiHostRuntime.InvokeSync<string>("formDataGetMetaJson"u8, WasiReturnKind.String, in a);
    }

    internal static WasiJsHandle[] FormDataGetFiles(WasiJsHandle fdResult)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(fdResult);
        return WasiHostRuntime.InvokeSync<WasiJsHandle[]>("formDataGetFiles"u8, WasiReturnKind.HandleArray, in a);
    }

    internal static Task<string> BlobTextAsync(WasiJsHandle blob)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(blob);
        return WasiHostRuntime.InvokeAsync<string>("blobTextAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<byte[]> BlobBytesAsync(WasiJsHandle blob)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(blob);
        return WasiHostRuntime.InvokeAsync<byte[]>("blobBytesAsync"u8, WasiReturnKind.Bytes, in a);
    }

    internal static WasiJsHandle BlobGetStream(WasiJsHandle blob)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(blob);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("blobGetStream"u8, WasiReturnKind.Handle, in a);
    }

    // --- Headers ---

    internal static WasiJsHandle HeadersCreate()
    {
        using var a = new WasiArgPacker();
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("headersCreate"u8, WasiReturnKind.Handle, in a);
    }

    internal static string? HeadersGet(WasiJsHandle headers, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(headers); a.AddString(name);
        return WasiHostRuntime.InvokeSync<string?>("headersGet"u8, WasiReturnKind.String, in a);
    }

    internal static void HeadersSet(WasiJsHandle headers, string name, string value)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(headers); a.AddString(name); a.AddString(value);
        WasiHostRuntime.InvokeSyncVoid("headersSet"u8, in a);
    }

    internal static void HeadersAppend(WasiJsHandle headers, string name, string value)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(headers); a.AddString(name); a.AddString(value);
        WasiHostRuntime.InvokeSyncVoid("headersAppend"u8, in a);
    }

    internal static void HeadersDelete(WasiJsHandle headers, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(headers); a.AddString(name);
        WasiHostRuntime.InvokeSyncVoid("headersDelete"u8, in a);
    }

    internal static bool HeadersHas(WasiJsHandle headers, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(headers); a.AddString(name);
        return WasiHostRuntime.InvokeSync<bool>("headersHas"u8, WasiReturnKind.Bool, in a);
    }

    internal static string HeadersEntriesJson(WasiJsHandle headers)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(headers);
        return WasiHostRuntime.InvokeSync<string>("headersEntriesJson"u8, WasiReturnKind.String, in a);
    }

    internal static string[] HeadersGetSetCookie(WasiJsHandle headers)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(headers);
        return WasiHostRuntime.InvokeSync<string[]>("headersGetSetCookie"u8, WasiReturnKind.StringArray, in a);
    }

    // --- Response ---

    internal static WasiJsHandle ResCreateText(string? body, int status, string? statusText, WasiJsHandle? headers)
    {
        using var a = new WasiArgPacker();
        a.AddString(body); a.AddInt32(status); a.AddString(statusText); a.AddHandle(headers);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("resCreateText"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle ResCreateBytes(byte[] body, int status, string? statusText, WasiJsHandle? headers)
    {
        using var a = new WasiArgPacker();
        a.AddBytes(body); a.AddInt32(status); a.AddString(statusText); a.AddHandle(headers);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("resCreateBytes"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle ResCreateStream(WasiJsHandle stream, int status, string? statusText, WasiJsHandle? headers)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stream); a.AddInt32(status); a.AddString(statusText); a.AddHandle(headers);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("resCreateStream"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle ResCreateRedirect(string url, int status)
    {
        using var a = new WasiArgPacker();
        a.AddString(url); a.AddInt32(status);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("resCreateRedirect"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle ResCreateWebSocket(WasiJsHandle clientWebSocket, WasiJsHandle? headers)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(clientWebSocket); a.AddHandle(headers);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("resCreateWebSocket"u8, WasiReturnKind.Handle, in a);
    }

    internal static int ResGetStatus(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeSync<int>("resGetStatus"u8, WasiReturnKind.Int32, in a);
    }

    internal static string ResGetStatusText(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeSync<string>("resGetStatusText"u8, WasiReturnKind.String, in a);
    }

    internal static bool ResGetOk(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeSync<bool>("resGetOk"u8, WasiReturnKind.Bool, in a);
    }

    internal static WasiJsHandle ResGetHeaders(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("resGetHeaders"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle? ResGetBody(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeSync<WasiJsHandle?>("resGetBody"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<string> ResTextAsync(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeAsync<string>("resTextAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<byte[]> ResBytesAsync(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeAsync<byte[]>("resBytesAsync"u8, WasiReturnKind.Bytes, in a);
    }

    internal static WasiJsHandle ResClone(WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(response);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("resClone"u8, WasiReturnKind.Handle, in a);
    }

    // --- Streams & SSE ---

    internal static WasiJsHandle StreamGetReader(WasiJsHandle stream)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stream);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("streamGetReader"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<byte[]?> StreamReadChunkAsync(WasiJsHandle reader)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(reader);
        return WasiHostRuntime.InvokeAsync<byte[]?>("streamReadChunkAsync"u8, WasiReturnKind.Bytes, in a);
    }

    internal static void StreamReleaseReader(WasiJsHandle reader)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(reader);
        WasiHostRuntime.InvokeSyncVoid("streamReleaseReader"u8, in a);
    }

    internal static Task StreamCancelAsync(WasiJsHandle stream)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stream);
        return WasiHostRuntime.InvokeAsyncVoid("streamCancelAsync"u8, in a);
    }

    internal static WasiJsHandle[] SseCreateTransformStream()
    {
        using var a = new WasiArgPacker();
        return WasiHostRuntime.InvokeSync<WasiJsHandle[]>("sseCreateTransformStream"u8, WasiReturnKind.HandleArray, in a);
    }

    internal static Task SseWriteChunkAsync(WasiJsHandle writer, byte[] bytes)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(writer); a.AddBytes(bytes);
        return WasiHostRuntime.InvokeAsyncVoid("sseWriteChunkAsync"u8, in a);
    }

    internal static Task SseCloseAsync(WasiJsHandle writer)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(writer);
        return WasiHostRuntime.InvokeAsyncVoid("sseCloseAsync"u8, in a);
    }

    internal static Task SseAbortAsync(WasiJsHandle writer, string reason)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(writer); a.AddString(reason);
        return WasiHostRuntime.InvokeAsyncVoid("sseAbortAsync"u8, in a);
    }

    // --- Global fetch & Service Bindings ---

    internal static Task<WasiJsHandle> FetchUrlAsync(string url, string method, WasiJsHandle? headers, string? textBody, byte[]? bytesBody, string? cfOptionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddString(url); a.AddString(method); a.AddHandle(headers); a.AddString(textBody); a.AddBytes(bytesBody); a.AddString(cfOptionsJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("fetchUrlAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle> FetchRequestAsync(WasiJsHandle request, string? cfOptionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(request); a.AddString(cfOptionsJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("fetchRequestAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle> ServiceFetchUrlAsync(WasiJsHandle fetcher, string url, string method, WasiJsHandle? headers, string? textBody, byte[]? bytesBody)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(fetcher); a.AddString(url); a.AddString(method); a.AddHandle(headers); a.AddString(textBody); a.AddBytes(bytesBody);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("serviceFetchUrlAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle> ServiceFetchRequestAsync(WasiJsHandle fetcher, WasiJsHandle request)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(fetcher); a.AddHandle(request);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("serviceFetchRequestAsync"u8, WasiReturnKind.Handle, in a);
    }

    // --- Cache API ---

    internal static WasiJsHandle CacheDefault()
    {
        using var a = new WasiArgPacker();
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("cacheDefault"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle> CacheOpenAsync(string name)
    {
        using var a = new WasiArgPacker();
        a.AddString(name);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("cacheOpenAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle?> CacheMatchUrlAsync(WasiJsHandle cache, string url, bool ignoreMethod)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(cache); a.AddString(url); a.AddBool(ignoreMethod);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle?>("cacheMatchUrlAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle?> CacheMatchRequestAsync(WasiJsHandle cache, WasiJsHandle request, bool ignoreMethod)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(cache); a.AddHandle(request); a.AddBool(ignoreMethod);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle?>("cacheMatchRequestAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task CachePutUrlAsync(WasiJsHandle cache, string url, WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(cache); a.AddString(url); a.AddHandle(response);
        return WasiHostRuntime.InvokeAsyncVoid("cachePutUrlAsync"u8, in a);
    }

    internal static Task CachePutRequestAsync(WasiJsHandle cache, WasiJsHandle request, WasiJsHandle response)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(cache); a.AddHandle(request); a.AddHandle(response);
        return WasiHostRuntime.InvokeAsyncVoid("cachePutRequestAsync"u8, in a);
    }

    internal static Task<bool> CacheDeleteUrlAsync(WasiJsHandle cache, string url, bool ignoreMethod)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(cache); a.AddString(url); a.AddBool(ignoreMethod);
        return WasiHostRuntime.InvokeAsync<bool>("cacheDeleteUrlAsync"u8, WasiReturnKind.Bool, in a);
    }

    internal static Task<bool> CacheDeleteRequestAsync(WasiJsHandle cache, WasiJsHandle request, bool ignoreMethod)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(cache); a.AddHandle(request); a.AddBool(ignoreMethod);
        return WasiHostRuntime.InvokeAsync<bool>("cacheDeleteRequestAsync"u8, WasiReturnKind.Bool, in a);
    }

    // --- Scheduled Events ---

    internal static string ScheduledGetCron(WasiJsHandle controller)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(controller);
        return WasiHostRuntime.InvokeSync<string>("scheduledGetCron"u8, WasiReturnKind.String, in a);
    }

    internal static double ScheduledGetTimeMs(WasiJsHandle controller)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(controller);
        return WasiHostRuntime.InvokeSync<double>("scheduledGetTimeMs"u8, WasiReturnKind.Float64, in a);
    }

    internal static void ScheduledNoRetry(WasiJsHandle controller)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(controller);
        WasiHostRuntime.InvokeSyncVoid("scheduledNoRetry"u8, in a);
    }

    // --- Tail Events ---

    internal static string TailSerializeEventsJson(WasiJsHandle events)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(events);
        return WasiHostRuntime.InvokeSync<string>("tailSerializeEventsJson"u8, WasiReturnKind.String, in a);
    }

    // --- Workers KV ---

    internal static Task<string?> KvGetTextAsync(WasiJsHandle kv, string key, int? cacheTtl)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(kv); a.AddString(key); a.AddNullableInt32(cacheTtl);
        return WasiHostRuntime.InvokeAsync<string?>("kvGetTextAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<byte[]?> KvGetBytesAsync(WasiJsHandle kv, string key, int? cacheTtl)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(kv); a.AddString(key); a.AddNullableInt32(cacheTtl);
        return WasiHostRuntime.InvokeAsync<byte[]?>("kvGetBytesAsync"u8, WasiReturnKind.Bytes, in a);
    }

    internal static Task<string> KvGetWithMetadataJsonAsync(WasiJsHandle kv, string key, int? cacheTtl)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(kv); a.AddString(key); a.AddNullableInt32(cacheTtl);
        return WasiHostRuntime.InvokeAsync<string>("kvGetWithMetadataJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task KvPutTextAsync(WasiJsHandle kv, string key, string value, int? expiration, int? expirationTtl, string? metadataJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(kv); a.AddString(key); a.AddString(value); a.AddNullableInt32(expiration); a.AddNullableInt32(expirationTtl); a.AddString(metadataJson);
        return WasiHostRuntime.InvokeAsyncVoid("kvPutTextAsync"u8, in a);
    }

    internal static Task KvPutBytesAsync(WasiJsHandle kv, string key, byte[] value, int? expiration, int? expirationTtl, string? metadataJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(kv); a.AddString(key); a.AddBytes(value); a.AddNullableInt32(expiration); a.AddNullableInt32(expirationTtl); a.AddString(metadataJson);
        return WasiHostRuntime.InvokeAsyncVoid("kvPutBytesAsync"u8, in a);
    }

    internal static Task KvDeleteAsync(WasiJsHandle kv, string key)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(kv); a.AddString(key);
        return WasiHostRuntime.InvokeAsyncVoid("kvDeleteAsync"u8, in a);
    }

    internal static Task<string> KvListJsonAsync(WasiJsHandle kv, string? prefix, int? limit, string? cursor)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(kv); a.AddString(prefix); a.AddNullableInt32(limit); a.AddString(cursor);
        return WasiHostRuntime.InvokeAsync<string>("kvListJsonAsync"u8, WasiReturnKind.String, in a);
    }

    // --- R2 Object Storage ---

    internal static Task<WasiJsHandle?> R2GetAsync(WasiJsHandle bucket, string key, string? optionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(bucket); a.AddString(key); a.AddString(optionsJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle?>("r2GetAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle?> R2HeadAsync(WasiJsHandle bucket, string key)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(bucket); a.AddString(key);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle?>("r2HeadAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle?> R2PutTextAsync(WasiJsHandle bucket, string key, string value, string? optionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(bucket); a.AddString(key); a.AddString(value); a.AddString(optionsJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle?>("r2PutTextAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle?> R2PutBytesAsync(WasiJsHandle bucket, string key, byte[] value, string? optionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(bucket); a.AddString(key); a.AddBytes(value); a.AddString(optionsJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle?>("r2PutBytesAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<WasiJsHandle?> R2PutStreamAsync(WasiJsHandle bucket, string key, WasiJsHandle stream, string? optionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(bucket); a.AddString(key); a.AddHandle(stream); a.AddString(optionsJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle?>("r2PutStreamAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task R2DeleteAsync(WasiJsHandle bucket, string[] keys)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(bucket); a.AddStringArray(keys);
        return WasiHostRuntime.InvokeAsyncVoid("r2DeleteAsync"u8, in a);
    }

    internal static Task<string> R2ListJsonAsync(WasiJsHandle bucket, string? prefix, int? limit, string? cursor, string? delimiter)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(bucket); a.AddString(prefix); a.AddNullableInt32(limit); a.AddString(cursor); a.AddString(delimiter);
        return WasiHostRuntime.InvokeAsync<string>("r2ListJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static string R2ObjectMetadataJson(WasiJsHandle r2Object)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(r2Object);
        return WasiHostRuntime.InvokeSync<string>("r2ObjectMetadataJson"u8, WasiReturnKind.String, in a);
    }

    internal static WasiJsHandle? R2ObjectGetBody(WasiJsHandle r2Object)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(r2Object);
        return WasiHostRuntime.InvokeSync<WasiJsHandle?>("r2ObjectGetBody"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<string> R2ObjectTextAsync(WasiJsHandle r2Object)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(r2Object);
        return WasiHostRuntime.InvokeAsync<string>("r2ObjectTextAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<byte[]> R2ObjectBytesAsync(WasiJsHandle r2Object)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(r2Object);
        return WasiHostRuntime.InvokeAsync<byte[]>("r2ObjectBytesAsync"u8, WasiReturnKind.Bytes, in a);
    }

    // --- D1 SQL Database ---

    internal static WasiJsHandle D1Prepare(WasiJsHandle db, string query)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(db); a.AddString(query);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("d1Prepare"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle D1BindJson(WasiJsHandle stmt, string paramsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stmt); a.AddString(paramsJson);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("d1BindJson"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task<string> D1AllJsonAsync(WasiJsHandle stmt)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stmt);
        return WasiHostRuntime.InvokeAsync<string>("d1AllJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string?> D1FirstJsonAsync(WasiJsHandle stmt, string? columnName)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stmt); a.AddString(columnName);
        return WasiHostRuntime.InvokeAsync<string?>("d1FirstJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> D1RunJsonAsync(WasiJsHandle stmt)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stmt);
        return WasiHostRuntime.InvokeAsync<string>("d1RunJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> D1RawJsonAsync(WasiJsHandle stmt, bool columnNames)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(stmt); a.AddBool(columnNames);
        return WasiHostRuntime.InvokeAsync<string>("d1RawJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> D1ExecJsonAsync(WasiJsHandle db, string query)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(db); a.AddString(query);
        return WasiHostRuntime.InvokeAsync<string>("d1ExecJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> D1BatchJsonAsync(WasiJsHandle db, WasiJsHandle[] statements)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(db); a.AddHandleArray(statements);
        return WasiHostRuntime.InvokeAsync<string>("d1BatchJsonAsync"u8, WasiReturnKind.String, in a);
    }

    // --- Queues ---

    internal static Task QueueSendTextAsync(WasiJsHandle queue, string body, string contentType, int? delaySeconds)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(queue); a.AddString(body); a.AddString(contentType); a.AddNullableInt32(delaySeconds);
        return WasiHostRuntime.InvokeAsyncVoid("queueSendTextAsync"u8, in a);
    }

    internal static Task QueueSendJsonAsync(WasiJsHandle queue, string jsonBody, int? delaySeconds)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(queue); a.AddString(jsonBody); a.AddNullableInt32(delaySeconds);
        return WasiHostRuntime.InvokeAsyncVoid("queueSendJsonAsync"u8, in a);
    }

    internal static Task QueueSendBytesAsync(WasiJsHandle queue, byte[] body, int? delaySeconds)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(queue); a.AddBytes(body); a.AddNullableInt32(delaySeconds);
        return WasiHostRuntime.InvokeAsyncVoid("queueSendBytesAsync"u8, in a);
    }

    internal static Task QueueSendBatchJsonAsync(WasiJsHandle queue, string batchJson, int? delaySeconds)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(queue); a.AddString(batchJson); a.AddNullableInt32(delaySeconds);
        return WasiHostRuntime.InvokeAsyncVoid("queueSendBatchJsonAsync"u8, in a);
    }

    internal static string QueueBatchGetQueueName(WasiJsHandle batch)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(batch);
        return WasiHostRuntime.InvokeSync<string>("queueBatchGetQueueName"u8, WasiReturnKind.String, in a);
    }

    internal static WasiJsHandle[] QueueBatchGetMessages(WasiJsHandle batch)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(batch);
        return WasiHostRuntime.InvokeSync<WasiJsHandle[]>("queueBatchGetMessages"u8, WasiReturnKind.HandleArray, in a);
    }

    internal static void QueueBatchAckAll(WasiJsHandle batch)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(batch);
        WasiHostRuntime.InvokeSyncVoid("queueBatchAckAll"u8, in a);
    }

    internal static void QueueBatchRetryAll(WasiJsHandle batch, int? delaySeconds)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(batch); a.AddNullableInt32(delaySeconds);
        WasiHostRuntime.InvokeSyncVoid("queueBatchRetryAll"u8, in a);
    }

    internal static string QueueMessageGetMetaJson(WasiJsHandle message)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(message);
        return WasiHostRuntime.InvokeSync<string>("queueMessageGetMetaJson"u8, WasiReturnKind.String, in a);
    }

    internal static string QueueMessageGetBodyText(WasiJsHandle message)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(message);
        return WasiHostRuntime.InvokeSync<string>("queueMessageGetBodyText"u8, WasiReturnKind.String, in a);
    }

    internal static byte[]? QueueMessageGetBodyBytes(WasiJsHandle message)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(message);
        return WasiHostRuntime.InvokeSync<byte[]?>("queueMessageGetBodyBytes"u8, WasiReturnKind.Bytes, in a);
    }

    internal static void QueueMessageAck(WasiJsHandle message)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(message);
        WasiHostRuntime.InvokeSyncVoid("queueMessageAck"u8, in a);
    }

    internal static void QueueMessageRetry(WasiJsHandle message, int? delaySeconds)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(message); a.AddNullableInt32(delaySeconds);
        WasiHostRuntime.InvokeSyncVoid("queueMessageRetry"u8, in a);
    }

    // --- Durable Objects ---

    internal static WasiJsHandle DoIdFromName(WasiJsHandle ns, string name)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ns); a.AddString(name);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("doIdFromName"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle DoIdFromString(WasiJsHandle ns, string hexId)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ns); a.AddString(hexId);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("doIdFromString"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle DoNewUniqueId(WasiJsHandle ns, string? jurisdiction)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ns); a.AddString(jurisdiction);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("doNewUniqueId"u8, WasiReturnKind.Handle, in a);
    }

    internal static string DoIdToString(WasiJsHandle id)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(id);
        return WasiHostRuntime.InvokeSync<string>("doIdToString"u8, WasiReturnKind.String, in a);
    }

    internal static string? DoIdGetName(WasiJsHandle id)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(id);
        return WasiHostRuntime.InvokeSync<string?>("doIdGetName"u8, WasiReturnKind.String, in a);
    }

    internal static WasiJsHandle DoGetStub(WasiJsHandle ns, WasiJsHandle id)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ns); a.AddHandle(id);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("doGetStub"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle DoStateGetId(WasiJsHandle state)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(state);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("doStateGetId"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle DoStateGetStorage(WasiJsHandle state)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(state);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("doStateGetStorage"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task DoStateBlockConcurrencyWhileAsync(WasiJsHandle state, Action<WasiJsHandle> startCallback)
    {
        var cbId = WasiHostRuntime.RegisterCallback(startCallback);
        using var a = new WasiArgPacker();
        a.AddHandle(state); a.AddCallback(cbId, WasiCallbackKind.OneShotHandle);
        return WasiHostRuntime.InvokeAsyncVoid("doStateBlockConcurrencyWhileAsync"u8, in a);
    }

    internal static void DoStateAcceptWebSocket(WasiJsHandle state, WasiJsHandle ws, string[]? tags)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(state); a.AddHandle(ws); a.AddStringArray(tags);
        WasiHostRuntime.InvokeSyncVoid("doStateAcceptWebSocket"u8, in a);
    }

    internal static WasiJsHandle[] DoStateGetWebSockets(WasiJsHandle state, string? tag)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(state); a.AddString(tag);
        return WasiHostRuntime.InvokeSync<WasiJsHandle[]>("doStateGetWebSockets"u8, WasiReturnKind.HandleArray, in a);
    }

    internal static Task<string?> DoStorageGetJsonAsync(WasiJsHandle storage, string key)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddString(key);
        return WasiHostRuntime.InvokeAsync<string?>("doStorageGetJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> DoStorageGetManyJsonAsync(WasiJsHandle storage, string[] keys)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddStringArray(keys);
        return WasiHostRuntime.InvokeAsync<string>("doStorageGetManyJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task DoStoragePutJsonAsync(WasiJsHandle storage, string key, string jsonValue)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddString(key); a.AddString(jsonValue);
        return WasiHostRuntime.InvokeAsyncVoid("doStoragePutJsonAsync"u8, in a);
    }

    internal static Task DoStoragePutManyJsonAsync(WasiJsHandle storage, string entriesJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddString(entriesJson);
        return WasiHostRuntime.InvokeAsyncVoid("doStoragePutManyJsonAsync"u8, in a);
    }

    internal static Task<bool> DoStorageDeleteAsync(WasiJsHandle storage, string key)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddString(key);
        return WasiHostRuntime.InvokeAsync<bool>("doStorageDeleteAsync"u8, WasiReturnKind.Bool, in a);
    }

    internal static Task<int> DoStorageDeleteManyAsync(WasiJsHandle storage, string[] keys)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddStringArray(keys);
        return WasiHostRuntime.InvokeAsync<int>("doStorageDeleteManyAsync"u8, WasiReturnKind.Int32, in a);
    }

    internal static Task DoStorageDeleteAllAsync(WasiJsHandle storage)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage);
        return WasiHostRuntime.InvokeAsyncVoid("doStorageDeleteAllAsync"u8, in a);
    }

    internal static Task<string> DoStorageListJsonAsync(WasiJsHandle storage, string? prefix, int? limit, bool reverse)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddString(prefix); a.AddNullableInt32(limit); a.AddBool(reverse);
        return WasiHostRuntime.InvokeAsync<string>("doStorageListJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<double?> DoStorageGetAlarmAsync(WasiJsHandle storage)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage);
        return WasiHostRuntime.InvokeAsync<double?>("doStorageGetAlarmAsync"u8, WasiReturnKind.NullableFloat64, in a);
    }

    internal static Task DoStorageSetAlarmAsync(WasiJsHandle storage, double scheduledTimeMs)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddFloat64(scheduledTimeMs);
        return WasiHostRuntime.InvokeAsyncVoid("doStorageSetAlarmAsync"u8, in a);
    }

    internal static Task DoStorageDeleteAlarmAsync(WasiJsHandle storage)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage);
        return WasiHostRuntime.InvokeAsyncVoid("doStorageDeleteAlarmAsync"u8, in a);
    }

    internal static double DoSqlGetDatabaseSize(WasiJsHandle storage)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage);
        return WasiHostRuntime.InvokeSync<double>("doSqlGetDatabaseSize"u8, WasiReturnKind.Float64, in a);
    }

    internal static string DoSqlExecJson(WasiJsHandle storage, string query, string paramsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(storage); a.AddString(query); a.AddString(paramsJson);
        return WasiHostRuntime.InvokeSync<string>("doSqlExecJson"u8, WasiReturnKind.String, in a);
    }

    // --- Workers AI ---

    internal static Task<string> AiRunJsonAsync(WasiJsHandle ai, string model, string inputJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ai); a.AddString(model); a.AddString(inputJson);
        return WasiHostRuntime.InvokeAsync<string>("aiRunJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<byte[]> AiRunBytesAsync(WasiJsHandle ai, string model, string inputJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ai); a.AddString(model); a.AddString(inputJson);
        return WasiHostRuntime.InvokeAsync<byte[]>("aiRunBytesAsync"u8, WasiReturnKind.Bytes, in a);
    }

    internal static Task<WasiJsHandle> AiRunStreamAsync(WasiJsHandle ai, string model, string inputJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ai); a.AddString(model); a.AddString(inputJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("aiRunStreamAsync"u8, WasiReturnKind.Handle, in a);
    }

    // --- Vectorize ---

    internal static Task<string> VectorizeQueryJsonAsync(WasiJsHandle index, double[] vector, string? optionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(index); a.AddFloat64Array(vector); a.AddString(optionsJson);
        return WasiHostRuntime.InvokeAsync<string>("vectorizeQueryJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> VectorizeInsertJsonAsync(WasiJsHandle index, string vectorsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(index); a.AddString(vectorsJson);
        return WasiHostRuntime.InvokeAsync<string>("vectorizeInsertJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> VectorizeUpsertJsonAsync(WasiJsHandle index, string vectorsJson)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(index); a.AddString(vectorsJson);
        return WasiHostRuntime.InvokeAsync<string>("vectorizeUpsertJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> VectorizeGetByIdsJsonAsync(WasiJsHandle index, string[] ids)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(index); a.AddStringArray(ids);
        return WasiHostRuntime.InvokeAsync<string>("vectorizeGetByIdsJsonAsync"u8, WasiReturnKind.String, in a);
    }

    internal static Task<string> VectorizeDeleteByIdsJsonAsync(WasiJsHandle index, string[] ids)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(index); a.AddStringArray(ids);
        return WasiHostRuntime.InvokeAsync<string>("vectorizeDeleteByIdsJsonAsync"u8, WasiReturnKind.String, in a);
    }

    // --- Hyperdrive ---

    internal static string HyperdriveGetInfoJson(WasiJsHandle hyperdrive)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(hyperdrive);
        return WasiHostRuntime.InvokeSync<string>("hyperdriveGetInfoJson"u8, WasiReturnKind.String, in a);
    }

    // --- Direct TCP/TLS Sockets (cloudflare:sockets) ---

    internal static Task<WasiJsHandle> SocketConnectAsync(string hostname, int port, string? optionsJson)
    {
        using var a = new WasiArgPacker();
        a.AddString(hostname); a.AddInt32(port); a.AddString(optionsJson);
        return WasiHostRuntime.InvokeAsync<WasiJsHandle>("socketConnectAsync"u8, WasiReturnKind.Handle, in a);
    }

    internal static WasiJsHandle SocketGetReadable(WasiJsHandle socket)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(socket);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("socketGetReadable"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task SocketWriteAsync(WasiJsHandle socket, byte[] bytes)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(socket); a.AddBytes(bytes);
        return WasiHostRuntime.InvokeAsyncVoid("socketWriteAsync"u8, in a);
    }

    internal static WasiJsHandle SocketStartTls(WasiJsHandle socket, string? expectedServerHostname)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(socket); a.AddString(expectedServerHostname);
        return WasiHostRuntime.InvokeSync<WasiJsHandle>("socketStartTls"u8, WasiReturnKind.Handle, in a);
    }

    internal static Task SocketCloseAsync(WasiJsHandle socket)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(socket);
        return WasiHostRuntime.InvokeAsyncVoid("socketCloseAsync"u8, in a);
    }

    internal static Task<string> SocketGetInfoJson(WasiJsHandle socket)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(socket);
        return WasiHostRuntime.InvokeAsync<string>("socketGetInfoJson"u8, WasiReturnKind.String, in a);
    }

    // --- WebSockets ---

    internal static WasiJsHandle[] WsCreatePair()
    {
        using var a = new WasiArgPacker();
        return WasiHostRuntime.InvokeSync<WasiJsHandle[]>("wsCreatePair"u8, WasiReturnKind.HandleArray, in a);
    }

    internal static void WsAccept(WasiJsHandle ws)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ws);
        WasiHostRuntime.InvokeSyncVoid("wsAccept"u8, in a);
    }

    internal static void WsSendText(WasiJsHandle ws, string message)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ws); a.AddString(message);
        WasiHostRuntime.InvokeSyncVoid("wsSendText"u8, in a);
    }

    internal static void WsSendBytes(WasiJsHandle ws, byte[] message)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ws); a.AddBytes(message);
        WasiHostRuntime.InvokeSyncVoid("wsSendBytes"u8, in a);
    }

    internal static void WsClose(WasiJsHandle ws, int? code, string? reason)
    {
        using var a = new WasiArgPacker();
        a.AddHandle(ws); a.AddNullableInt32(code); a.AddString(reason);
        WasiHostRuntime.InvokeSyncVoid("wsClose"u8, in a);
    }

    internal static void WsOnMessage(WasiJsHandle ws, Action<string?, byte[]?> handler)
    {
        var cbId = WasiHostRuntime.RegisterCallback(handler);
        using var a = new WasiArgPacker();
        a.AddHandle(ws); a.AddCallback(cbId, WasiCallbackKind.WsMessage);
        WasiHostRuntime.InvokeSyncVoid("wsOnMessage"u8, in a);
    }

    internal static void WsOnClose(WasiJsHandle ws, Action<int, string, bool> handler)
    {
        var cbId = WasiHostRuntime.RegisterCallback(handler);
        using var a = new WasiArgPacker();
        a.AddHandle(ws); a.AddCallback(cbId, WasiCallbackKind.WsClose);
        WasiHostRuntime.InvokeSyncVoid("wsOnClose"u8, in a);
    }

    internal static void WsOnError(WasiJsHandle ws, Action<string> handler)
    {
        var cbId = WasiHostRuntime.RegisterCallback(handler);
        using var a = new WasiArgPacker();
        a.AddHandle(ws); a.AddCallback(cbId, WasiCallbackKind.WsError);
        WasiHostRuntime.InvokeSyncVoid("wsOnError"u8, in a);
    }
}
#endif
