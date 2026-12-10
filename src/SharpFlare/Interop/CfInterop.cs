#if NETWASM
using System.Runtime.InteropServices.JavaScript;

namespace SharpFlare.Interop;

/// <summary>
/// Low-level JavaScript host imports bridged by <c>sharpflare-host.mjs</c>.
/// NetWasm closed-world compilation retains only the imports reachable from the worker.
/// </summary>
internal static partial class CfInterop
{
    internal const string HostModule = "sharpflare.host";

    // --- Environment (env) ---

    [JSImport("envGetString", HostModule)]
    internal static partial string? EnvGetString(JSObject env, string name);

    [JSImport("envHasBinding", HostModule)]
    internal static partial bool EnvHasBinding(JSObject env, string name);

    [JSImport("envGetBinding", HostModule)]
    internal static partial JSObject? EnvGetBinding(JSObject env, string name);

    [JSImport("envListBindings", HostModule)]
    internal static partial string[] EnvListBindings(JSObject env);

    // --- ExecutionContext (ctx) & Deferred Promises ---

    [JSImport("ctxWaitUntilDeferred", HostModule)]
    internal static partial JSObject CtxWaitUntilDeferred(JSObject ctx);

    [JSImport("doStateWaitUntilDeferred", HostModule)]
    internal static partial JSObject DoStateWaitUntilDeferred(JSObject state);

    [JSImport("deferredResolve", HostModule)]
    internal static partial void DeferredResolve(JSObject deferred);

    [JSImport("deferredReject", HostModule)]
    internal static partial void DeferredReject(JSObject deferred, string message);

    [JSImport("ctxPassThroughOnException", HostModule)]
    internal static partial void CtxPassThroughOnException(JSObject ctx);

    // --- Request ---

    [JSImport("reqCreate", HostModule)]
    internal static partial JSObject ReqCreate(string url, string method, JSObject? headers, string? textBody, byte[]? bytesBody, JSObject? bodyStream);

    [JSImport("reqGetMethod", HostModule)]
    internal static partial string ReqGetMethod(JSObject request);

    [JSImport("reqGetUrl", HostModule)]
    internal static partial string ReqGetUrl(JSObject request);

    [JSImport("reqGetPathname", HostModule)]
    internal static partial string ReqGetPathname(JSObject request);

    [JSImport("reqGetQueryParam", HostModule)]
    internal static partial string? ReqGetQueryParam(JSObject request, string name);

    [JSImport("reqGetQueryJson", HostModule)]
    internal static partial string ReqGetQueryJson(JSObject request);

    [JSImport("decodeUriComponent", HostModule)]
    internal static partial string DecodeUriComponent(string value);

    [JSImport("reqGetHeaders", HostModule)]
    internal static partial JSObject ReqGetHeaders(JSObject request);

    [JSImport("reqGetBody", HostModule)]
    internal static partial JSObject? ReqGetBody(JSObject request);

    [JSImport("reqGetCfJson", HostModule)]
    internal static partial string? ReqGetCfJson(JSObject request);

    [JSImport("reqTextAsync", HostModule)]
    internal static partial Task<string> ReqTextAsync(JSObject request);

    [JSImport("reqBytesAsync", HostModule)]
    internal static partial Task<byte[]> ReqBytesAsync(JSObject request);

    [JSImport("reqClone", HostModule)]
    internal static partial JSObject ReqClone(JSObject request);

    [JSImport("reqFormDataReadAsync", HostModule)]
    internal static partial Task<JSObject> ReqFormDataReadAsync(JSObject request);

    [JSImport("formDataGetMetaJson", HostModule)]
    internal static partial string FormDataGetMetaJson(JSObject fdResult);

    [JSImport("formDataGetFiles", HostModule)]
    internal static partial JSObject[] FormDataGetFiles(JSObject fdResult);

    [JSImport("blobTextAsync", HostModule)]
    internal static partial Task<string> BlobTextAsync(JSObject blob);

    [JSImport("blobBytesAsync", HostModule)]
    internal static partial Task<byte[]> BlobBytesAsync(JSObject blob);

    [JSImport("blobGetStream", HostModule)]
    internal static partial JSObject BlobGetStream(JSObject blob);

    // --- Headers ---

    [JSImport("headersCreate", HostModule)]
    internal static partial JSObject HeadersCreate();

    [JSImport("headersGet", HostModule)]
    internal static partial string? HeadersGet(JSObject headers, string name);

    [JSImport("headersSet", HostModule)]
    internal static partial void HeadersSet(JSObject headers, string name, string value);

    [JSImport("headersAppend", HostModule)]
    internal static partial void HeadersAppend(JSObject headers, string name, string value);

    [JSImport("headersDelete", HostModule)]
    internal static partial void HeadersDelete(JSObject headers, string name);

    [JSImport("headersHas", HostModule)]
    internal static partial bool HeadersHas(JSObject headers, string name);

    [JSImport("headersEntriesJson", HostModule)]
    internal static partial string HeadersEntriesJson(JSObject headers);

    [JSImport("headersGetSetCookie", HostModule)]
    internal static partial string[] HeadersGetSetCookie(JSObject headers);

    // --- Response ---

    [JSImport("resCreateText", HostModule)]
    internal static partial JSObject ResCreateText(string? body, int status, string? statusText, JSObject? headers);

    [JSImport("resCreateBytes", HostModule)]
    internal static partial JSObject ResCreateBytes(byte[] body, int status, string? statusText, JSObject? headers);

    [JSImport("resCreateStream", HostModule)]
    internal static partial JSObject ResCreateStream(JSObject stream, int status, string? statusText, JSObject? headers);

    [JSImport("resCreateRedirect", HostModule)]
    internal static partial JSObject ResCreateRedirect(string url, int status);

    [JSImport("resCreateWebSocket", HostModule)]
    internal static partial JSObject ResCreateWebSocket(JSObject clientWebSocket, JSObject? headers);

    [JSImport("resGetStatus", HostModule)]
    internal static partial int ResGetStatus(JSObject response);

    [JSImport("resGetStatusText", HostModule)]
    internal static partial string ResGetStatusText(JSObject response);

    [JSImport("resGetOk", HostModule)]
    internal static partial bool ResGetOk(JSObject response);

    [JSImport("resGetHeaders", HostModule)]
    internal static partial JSObject ResGetHeaders(JSObject response);

    [JSImport("resGetBody", HostModule)]
    internal static partial JSObject? ResGetBody(JSObject response);

    [JSImport("resTextAsync", HostModule)]
    internal static partial Task<string> ResTextAsync(JSObject response);

    [JSImport("resBytesAsync", HostModule)]
    internal static partial Task<byte[]> ResBytesAsync(JSObject response);

    [JSImport("resClone", HostModule)]
    internal static partial JSObject ResClone(JSObject response);

    // --- Streams & SSE ---

    [JSImport("streamGetReader", HostModule)]
    internal static partial JSObject StreamGetReader(JSObject stream);

    [JSImport("streamReadChunkAsync", HostModule)]
    internal static partial Task<byte[]?> StreamReadChunkAsync(JSObject reader);

    [JSImport("streamReleaseReader", HostModule)]
    internal static partial void StreamReleaseReader(JSObject reader);

    [JSImport("streamCancelAsync", HostModule)]
    internal static partial Task StreamCancelAsync(JSObject stream);

    [JSImport("sseCreateTransformStream", HostModule)]
    internal static partial JSObject[] SseCreateTransformStream();

    [JSImport("sseWriteChunkAsync", HostModule)]
    internal static partial Task SseWriteChunkAsync(JSObject writer, byte[] bytes);

    [JSImport("sseCloseAsync", HostModule)]
    internal static partial Task SseCloseAsync(JSObject writer);

    [JSImport("sseAbortAsync", HostModule)]
    internal static partial Task SseAbortAsync(JSObject writer, string reason);

    // --- Global fetch & Service Bindings ---

    [JSImport("fetchUrlAsync", HostModule)]
    internal static partial Task<JSObject> FetchUrlAsync(string url, string method, JSObject? headers, string? textBody, byte[]? bytesBody, string? cfOptionsJson);

    [JSImport("fetchRequestAsync", HostModule)]
    internal static partial Task<JSObject> FetchRequestAsync(JSObject request, string? cfOptionsJson);

    [JSImport("serviceFetchUrlAsync", HostModule)]
    internal static partial Task<JSObject> ServiceFetchUrlAsync(JSObject fetcher, string url, string method, JSObject? headers, string? textBody, byte[]? bytesBody);

    [JSImport("serviceFetchRequestAsync", HostModule)]
    internal static partial Task<JSObject> ServiceFetchRequestAsync(JSObject fetcher, JSObject request);

    // --- Cache API ---

    [JSImport("cacheDefault", HostModule)]
    internal static partial JSObject CacheDefault();

    [JSImport("cacheOpenAsync", HostModule)]
    internal static partial Task<JSObject> CacheOpenAsync(string name);

    [JSImport("cacheMatchUrlAsync", HostModule)]
    internal static partial Task<JSObject?> CacheMatchUrlAsync(JSObject cache, string url, bool ignoreMethod);

    [JSImport("cacheMatchRequestAsync", HostModule)]
    internal static partial Task<JSObject?> CacheMatchRequestAsync(JSObject cache, JSObject request, bool ignoreMethod);

    [JSImport("cachePutUrlAsync", HostModule)]
    internal static partial Task CachePutUrlAsync(JSObject cache, string url, JSObject response);

    [JSImport("cachePutRequestAsync", HostModule)]
    internal static partial Task CachePutRequestAsync(JSObject cache, JSObject request, JSObject response);

    [JSImport("cacheDeleteUrlAsync", HostModule)]
    internal static partial Task<bool> CacheDeleteUrlAsync(JSObject cache, string url, bool ignoreMethod);

    [JSImport("cacheDeleteRequestAsync", HostModule)]
    internal static partial Task<bool> CacheDeleteRequestAsync(JSObject cache, JSObject request, bool ignoreMethod);

    // --- Scheduled Events ---

    [JSImport("scheduledGetCron", HostModule)]
    internal static partial string ScheduledGetCron(JSObject controller);

    [JSImport("scheduledGetTimeMs", HostModule)]
    internal static partial double ScheduledGetTimeMs(JSObject controller);

    [JSImport("scheduledNoRetry", HostModule)]
    internal static partial void ScheduledNoRetry(JSObject controller);

    // --- Tail Events ---

    [JSImport("tailSerializeEventsJson", HostModule)]
    internal static partial string TailSerializeEventsJson(JSObject events);

    // --- Workers KV ---

    [JSImport("kvGetTextAsync", HostModule)]
    internal static partial Task<string?> KvGetTextAsync(JSObject kv, string key, int? cacheTtl);

    [JSImport("kvGetBytesAsync", HostModule)]
    internal static partial Task<byte[]?> KvGetBytesAsync(JSObject kv, string key, int? cacheTtl);

    [JSImport("kvGetWithMetadataJsonAsync", HostModule)]
    internal static partial Task<string> KvGetWithMetadataJsonAsync(JSObject kv, string key, int? cacheTtl);

    [JSImport("kvPutTextAsync", HostModule)]
    internal static partial Task KvPutTextAsync(JSObject kv, string key, string value, int? expiration, int? expirationTtl, string? metadataJson);

    [JSImport("kvPutBytesAsync", HostModule)]
    internal static partial Task KvPutBytesAsync(JSObject kv, string key, byte[] value, int? expiration, int? expirationTtl, string? metadataJson);

    [JSImport("kvDeleteAsync", HostModule)]
    internal static partial Task KvDeleteAsync(JSObject kv, string key);

    [JSImport("kvListJsonAsync", HostModule)]
    internal static partial Task<string> KvListJsonAsync(JSObject kv, string? prefix, int? limit, string? cursor);

    // --- R2 Object Storage ---

    [JSImport("r2GetAsync", HostModule)]
    internal static partial Task<JSObject?> R2GetAsync(JSObject bucket, string key, string? optionsJson);

    [JSImport("r2HeadAsync", HostModule)]
    internal static partial Task<JSObject?> R2HeadAsync(JSObject bucket, string key);

    [JSImport("r2PutTextAsync", HostModule)]
    internal static partial Task<JSObject?> R2PutTextAsync(JSObject bucket, string key, string value, string? optionsJson);

    [JSImport("r2PutBytesAsync", HostModule)]
    internal static partial Task<JSObject?> R2PutBytesAsync(JSObject bucket, string key, byte[] value, string? optionsJson);

    [JSImport("r2PutStreamAsync", HostModule)]
    internal static partial Task<JSObject?> R2PutStreamAsync(JSObject bucket, string key, JSObject stream, string? optionsJson);

    [JSImport("r2DeleteAsync", HostModule)]
    internal static partial Task R2DeleteAsync(JSObject bucket, string[] keys);

    [JSImport("r2ListJsonAsync", HostModule)]
    internal static partial Task<string> R2ListJsonAsync(JSObject bucket, string? prefix, int? limit, string? cursor, string? delimiter);

    [JSImport("r2ObjectMetadataJson", HostModule)]
    internal static partial string R2ObjectMetadataJson(JSObject r2Object);

    [JSImport("r2ObjectGetBody", HostModule)]
    internal static partial JSObject? R2ObjectGetBody(JSObject r2Object);

    [JSImport("r2ObjectTextAsync", HostModule)]
    internal static partial Task<string> R2ObjectTextAsync(JSObject r2Object);

    [JSImport("r2ObjectBytesAsync", HostModule)]
    internal static partial Task<byte[]> R2ObjectBytesAsync(JSObject r2Object);

    // --- D1 SQL Database ---

    [JSImport("d1Prepare", HostModule)]
    internal static partial JSObject D1Prepare(JSObject db, string query);

    [JSImport("d1BindJson", HostModule)]
    internal static partial JSObject D1BindJson(JSObject stmt, string paramsJson);

    [JSImport("d1AllJsonAsync", HostModule)]
    internal static partial Task<string> D1AllJsonAsync(JSObject stmt);

    [JSImport("d1FirstJsonAsync", HostModule)]
    internal static partial Task<string?> D1FirstJsonAsync(JSObject stmt, string? columnName);

    [JSImport("d1RunJsonAsync", HostModule)]
    internal static partial Task<string> D1RunJsonAsync(JSObject stmt);

    [JSImport("d1RawJsonAsync", HostModule)]
    internal static partial Task<string> D1RawJsonAsync(JSObject stmt, bool columnNames);

    [JSImport("d1ExecJsonAsync", HostModule)]
    internal static partial Task<string> D1ExecJsonAsync(JSObject db, string query);

    [JSImport("d1BatchJsonAsync", HostModule)]
    internal static partial Task<string> D1BatchJsonAsync(JSObject db, JSObject[] statements);

    // --- Queues ---

    [JSImport("queueSendTextAsync", HostModule)]
    internal static partial Task QueueSendTextAsync(JSObject queue, string body, string contentType, int? delaySeconds);

    [JSImport("queueSendJsonAsync", HostModule)]
    internal static partial Task QueueSendJsonAsync(JSObject queue, string jsonBody, int? delaySeconds);

    [JSImport("queueSendBytesAsync", HostModule)]
    internal static partial Task QueueSendBytesAsync(JSObject queue, byte[] body, int? delaySeconds);

    [JSImport("queueSendBatchJsonAsync", HostModule)]
    internal static partial Task QueueSendBatchJsonAsync(JSObject queue, string batchJson, int? delaySeconds);

    [JSImport("queueBatchGetQueueName", HostModule)]
    internal static partial string QueueBatchGetQueueName(JSObject batch);

    [JSImport("queueBatchGetMessages", HostModule)]
    internal static partial JSObject[] QueueBatchGetMessages(JSObject batch);

    [JSImport("queueBatchAckAll", HostModule)]
    internal static partial void QueueBatchAckAll(JSObject batch);

    [JSImport("queueBatchRetryAll", HostModule)]
    internal static partial void QueueBatchRetryAll(JSObject batch, int? delaySeconds);

    [JSImport("queueMessageGetMetaJson", HostModule)]
    internal static partial string QueueMessageGetMetaJson(JSObject message);

    [JSImport("queueMessageGetBodyText", HostModule)]
    internal static partial string QueueMessageGetBodyText(JSObject message);

    [JSImport("queueMessageGetBodyBytes", HostModule)]
    internal static partial byte[]? QueueMessageGetBodyBytes(JSObject message);

    [JSImport("queueMessageAck", HostModule)]
    internal static partial void QueueMessageAck(JSObject message);

    [JSImport("queueMessageRetry", HostModule)]
    internal static partial void QueueMessageRetry(JSObject message, int? delaySeconds);

    // --- Durable Objects ---

    [JSImport("doIdFromName", HostModule)]
    internal static partial JSObject DoIdFromName(JSObject ns, string name);

    [JSImport("doIdFromString", HostModule)]
    internal static partial JSObject DoIdFromString(JSObject ns, string hexId);

    [JSImport("doNewUniqueId", HostModule)]
    internal static partial JSObject DoNewUniqueId(JSObject ns, string? jurisdiction);

    [JSImport("doIdToString", HostModule)]
    internal static partial string DoIdToString(JSObject id);

    [JSImport("doIdGetName", HostModule)]
    internal static partial string? DoIdGetName(JSObject id);

    [JSImport("doGetStub", HostModule)]
    internal static partial JSObject DoGetStub(JSObject ns, JSObject id);

    [JSImport("doStateGetId", HostModule)]
    internal static partial JSObject DoStateGetId(JSObject state);

    [JSImport("doStateGetStorage", HostModule)]
    internal static partial JSObject DoStateGetStorage(JSObject state);

    [JSImport("doStateBlockConcurrencyWhileAsync", HostModule)]
    internal static partial Task DoStateBlockConcurrencyWhileAsync(JSObject state, Action<JSObject> startCallback);

    [JSImport("doStateAcceptWebSocket", HostModule)]
    internal static partial void DoStateAcceptWebSocket(JSObject state, JSObject ws, string[]? tags);

    [JSImport("doStateGetWebSockets", HostModule)]
    internal static partial JSObject[] DoStateGetWebSockets(JSObject state, string? tag);

    [JSImport("doStorageGetJsonAsync", HostModule)]
    internal static partial Task<string?> DoStorageGetJsonAsync(JSObject storage, string key);

    [JSImport("doStorageGetManyJsonAsync", HostModule)]
    internal static partial Task<string> DoStorageGetManyJsonAsync(JSObject storage, string[] keys);

    [JSImport("doStoragePutJsonAsync", HostModule)]
    internal static partial Task DoStoragePutJsonAsync(JSObject storage, string key, string jsonValue);

    [JSImport("doStoragePutManyJsonAsync", HostModule)]
    internal static partial Task DoStoragePutManyJsonAsync(JSObject storage, string entriesJson);

    [JSImport("doStorageDeleteAsync", HostModule)]
    internal static partial Task<bool> DoStorageDeleteAsync(JSObject storage, string key);

    [JSImport("doStorageDeleteManyAsync", HostModule)]
    internal static partial Task<int> DoStorageDeleteManyAsync(JSObject storage, string[] keys);

    [JSImport("doStorageDeleteAllAsync", HostModule)]
    internal static partial Task DoStorageDeleteAllAsync(JSObject storage);

    [JSImport("doStorageListJsonAsync", HostModule)]
    internal static partial Task<string> DoStorageListJsonAsync(JSObject storage, string? prefix, int? limit, bool reverse);

    [JSImport("doStorageGetAlarmAsync", HostModule)]
    internal static partial Task<double?> DoStorageGetAlarmAsync(JSObject storage);

    [JSImport("doStorageSetAlarmAsync", HostModule)]
    internal static partial Task DoStorageSetAlarmAsync(JSObject storage, double scheduledTimeMs);

    [JSImport("doStorageDeleteAlarmAsync", HostModule)]
    internal static partial Task DoStorageDeleteAlarmAsync(JSObject storage);

    [JSImport("doSqlGetDatabaseSize", HostModule)]
    internal static partial double DoSqlGetDatabaseSize(JSObject storage);

    [JSImport("doSqlExecJson", HostModule)]
    internal static partial string DoSqlExecJson(JSObject storage, string query, string paramsJson);

    // --- Workers AI ---

    [JSImport("aiRunJsonAsync", HostModule)]
    internal static partial Task<string> AiRunJsonAsync(JSObject ai, string model, string inputJson);

    [JSImport("aiRunBytesAsync", HostModule)]
    internal static partial Task<byte[]> AiRunBytesAsync(JSObject ai, string model, string inputJson);

    [JSImport("aiRunStreamAsync", HostModule)]
    internal static partial Task<JSObject> AiRunStreamAsync(JSObject ai, string model, string inputJson);

    // --- Vectorize ---

    [JSImport("vectorizeQueryJsonAsync", HostModule)]
    internal static partial Task<string> VectorizeQueryJsonAsync(JSObject index, double[] vector, string? optionsJson);

    [JSImport("vectorizeInsertJsonAsync", HostModule)]
    internal static partial Task<string> VectorizeInsertJsonAsync(JSObject index, string vectorsJson);

    [JSImport("vectorizeUpsertJsonAsync", HostModule)]
    internal static partial Task<string> VectorizeUpsertJsonAsync(JSObject index, string vectorsJson);

    [JSImport("vectorizeGetByIdsJsonAsync", HostModule)]
    internal static partial Task<string> VectorizeGetByIdsJsonAsync(JSObject index, string[] ids);

    [JSImport("vectorizeDeleteByIdsJsonAsync", HostModule)]
    internal static partial Task<string> VectorizeDeleteByIdsJsonAsync(JSObject index, string[] ids);

    // --- Hyperdrive ---

    [JSImport("hyperdriveGetInfoJson", HostModule)]
    internal static partial string HyperdriveGetInfoJson(JSObject hyperdrive);

    // --- Direct TCP/TLS Sockets (cloudflare:sockets) ---

    [JSImport("socketConnectAsync", HostModule)]
    internal static partial Task<JSObject> SocketConnectAsync(string hostname, int port, string? optionsJson);

    [JSImport("socketGetReadable", HostModule)]
    internal static partial JSObject SocketGetReadable(JSObject socket);

    [JSImport("socketWriteAsync", HostModule)]
    internal static partial Task SocketWriteAsync(JSObject socket, byte[] bytes);

    [JSImport("socketStartTls", HostModule)]
    internal static partial JSObject SocketStartTls(JSObject socket, string? expectedServerHostname);

    [JSImport("socketCloseAsync", HostModule)]
    internal static partial Task SocketCloseAsync(JSObject socket);

    [JSImport("socketGetInfoJson", HostModule)]
    internal static partial Task<string> SocketGetInfoJson(JSObject socket);

    // --- WebSockets ---

    [JSImport("wsCreatePair", HostModule)]
    internal static partial JSObject[] WsCreatePair();

    [JSImport("wsAccept", HostModule)]
    internal static partial void WsAccept(JSObject ws);

    [JSImport("wsSendText", HostModule)]
    internal static partial void WsSendText(JSObject ws, string message);

    [JSImport("wsSendBytes", HostModule)]
    internal static partial void WsSendBytes(JSObject ws, byte[] message);

    [JSImport("wsClose", HostModule)]
    internal static partial void WsClose(JSObject ws, int? code, string? reason);

    [JSImport("wsOnMessage", HostModule)]
    internal static partial void WsOnMessage(JSObject ws, Action<string?, byte[]?> handler);

    [JSImport("wsOnClose", HostModule)]
    internal static partial void WsOnClose(JSObject ws, Action<int, string, bool> handler);

    [JSImport("wsOnError", HostModule)]
    internal static partial void WsOnError(JSObject ws, Action<string> handler);
}
#endif
