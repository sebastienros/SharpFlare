// SharpFlare JavaScript Host Bridge for Cloudflare Workers (workerd)
// Maps NetWasm [JSImport(..., "sharpflare.host")] calls to Cloudflare Workers Runtime APIs.

function decodeBase64ToUint8Array(base64) {
  const binary = atob(base64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }
  return bytes;
}

function serializeR2Meta(obj) {
  return JSON.stringify({
    key: obj.key ?? "",
    version: obj.version ?? "",
    size: obj.size ?? 0,
    etag: obj.etag ?? "",
    httpEtag: obj.httpEtag ?? "",
    uploaded: obj.uploaded instanceof Date ? obj.uploaded.toISOString() : null,
    contentType: obj.httpMetadata?.contentType ?? null,
    customMetadata: obj.customMetadata ?? null,
  });
}

function parseR2PutOptions(optionsJson) {
  if (!optionsJson) return undefined;
  const parsed = JSON.parse(optionsJson);
  const opts = {};
  const httpMetadata = {};
  if (parsed.contentType) httpMetadata.contentType = parsed.contentType;
  if (parsed.cacheControl) httpMetadata.cacheControl = parsed.cacheControl;
  if (parsed.contentDisposition) httpMetadata.contentDisposition = parsed.contentDisposition;
  if (parsed.contentEncoding) httpMetadata.contentEncoding = parsed.contentEncoding;
  if (parsed.contentLanguage) httpMetadata.contentLanguage = parsed.contentLanguage;
  if (Object.keys(httpMetadata).length > 0) opts.httpMetadata = httpMetadata;
  if (parsed.customMetadata) opts.customMetadata = parsed.customMetadata;
  return opts;
}

function createDeferred() {
  let resolve;
  let reject;
  const promise = new Promise((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, handle: { resolve, reject } };
}

const requestUrlCache = new WeakMap();
function getParsedRequestUrl(request) {
  let parsed = requestUrlCache.get(request);
  if (parsed === undefined) {
    parsed = new URL(request.url);
    requestUrlCache.set(request, parsed);
  }
  return parsed;
}

export function createSharpFlareHost() {
  return Object.freeze({
    // --- Environment (env) ---
    envGetString(env, name) {
      if (env == null) return null;
      const val = env[name];
      if (val === undefined || val === null) return null;
      return typeof val === "string" ? val : String(val);
    },
    envHasBinding(env, name) {
      return env != null && Object.prototype.hasOwnProperty.call(env, name) && env[name] !== undefined;
    },
    envGetBinding(env, name) {
      if (env == null) return null;
      const val = env[name];
      return val !== undefined && val !== null && (typeof val === "object" || typeof val === "function") ? val : null;
    },
    envListBindings(env) {
      if (env == null || typeof env !== "object") return [];
      return Object.keys(env);
    },

    // --- ExecutionContext & Deferred Promises ---
    ctxWaitUntilDeferred(ctx) {
      const { promise, handle } = createDeferred();
      ctx.waitUntil(promise);
      return handle;
    },
    doStateWaitUntilDeferred(state) {
      const { promise, handle } = createDeferred();
      state.waitUntil(promise);
      return handle;
    },
    deferredResolve(deferred) {
      deferred.resolve();
    },
    deferredReject(deferred, message) {
      deferred.reject(new Error(message));
    },
    ctxPassThroughOnException(ctx) {
      ctx.passThroughOnException();
    },

    // --- Request ---
    reqGetMethod(request) {
      return request.method;
    },
    reqGetUrl(request) {
      return request.url;
    },
    reqGetPathname(request) {
      return getParsedRequestUrl(request).pathname;
    },
    reqGetQueryParam(request, name) {
      return getParsedRequestUrl(request).searchParams.get(name);
    },
    reqGetQueryJson(request) {
      const entries = [];
      for (const [k, v] of getParsedRequestUrl(request).searchParams.entries()) {
        entries.push([k, v]);
      }
      return JSON.stringify(entries);
    },
    decodeUriComponent(value) {
      try {
        return decodeURIComponent(value);
      } catch {
        return value;
      }
    },
    reqGetHeaders(request) {
      return request.headers;
    },
    reqGetCfJson(request) {
      const cf = request.cf;
      if (!cf || typeof cf !== "object") return null;
      return JSON.stringify({
        asn: typeof cf.asn === "number" ? cf.asn : null,
        asOrganization: cf.asOrganization ?? null,
        colo: cf.colo ?? null,
        country: cf.country ?? null,
        city: cf.city ?? null,
        continent: cf.continent ?? null,
        latitude: cf.latitude != null ? String(cf.latitude) : null,
        longitude: cf.longitude != null ? String(cf.longitude) : null,
        postalCode: cf.postalCode ?? null,
        region: cf.region ?? null,
        regionCode: cf.regionCode ?? null,
        timezone: cf.timezone ?? null,
        httpProtocol: cf.httpProtocol ?? null,
        tlsVersion: cf.tlsVersion ?? null,
        tlsCipher: cf.tlsCipher ?? null,
      });
    },
    async reqTextAsync(request) {
      return await request.text();
    },
    async reqBytesAsync(request) {
      return new Uint8Array(await request.arrayBuffer());
    },
    reqClone(request) {
      return request.clone();
    },

    // --- Headers ---
    headersCreate() {
      return new Headers();
    },
    headersGet(headers, name) {
      return headers.get(name);
    },
    headersSet(headers, name, value) {
      headers.set(name, value);
    },
    headersAppend(headers, name, value) {
      headers.append(name, value);
    },
    headersDelete(headers, name) {
      headers.delete(name);
    },
    headersHas(headers, name) {
      return headers.has(name);
    },
    headersEntriesJson(headers) {
      const entries = [];
      for (const [k, v] of headers.entries()) {
        entries.push([k, v]);
      }
      return JSON.stringify(entries);
    },

    // --- Response ---
    resCreateText(body, status, statusText, headers) {
      const init = { status };
      if (statusText != null) init.statusText = statusText;
      if (headers != null) init.headers = headers;
      return new Response(body, init);
    },
    resCreateBytes(body, status, statusText, headers) {
      const init = { status };
      if (statusText != null) init.statusText = statusText;
      if (headers != null) init.headers = headers;
      return new Response(body, init);
    },
    resCreateRedirect(url, status) {
      return Response.redirect(url, status);
    },
    resCreateWebSocket(clientWebSocket, headers) {
      const init = { status: 101, webSocket: clientWebSocket };
      if (headers != null) init.headers = headers;
      return new Response(null, init);
    },
    resGetStatus(response) {
      return response.status;
    },
    resGetStatusText(response) {
      return response.statusText ?? "";
    },
    resGetOk(response) {
      return Boolean(response.ok);
    },
    resGetHeaders(response) {
      return response.headers;
    },
    async resTextAsync(response) {
      return await response.text();
    },
    async resBytesAsync(response) {
      return new Uint8Array(await response.arrayBuffer());
    },
    resClone(response) {
      return response.clone();
    },

    // --- Global fetch & Service Bindings ---
    async fetchUrlAsync(url, method, headers, textBody, bytesBody, cfOptionsJson) {
      const init = { method };
      if (headers != null) init.headers = headers;
      if (bytesBody != null) init.body = bytesBody;
      else if (textBody != null) init.body = textBody;
      if (cfOptionsJson != null) init.cf = JSON.parse(cfOptionsJson);
      return await fetch(url, init);
    },
    async fetchRequestAsync(request, cfOptionsJson) {
      if (cfOptionsJson != null) {
        return await fetch(request, { cf: JSON.parse(cfOptionsJson) });
      }
      return await fetch(request);
    },
    async serviceFetchUrlAsync(fetcher, url, method, headers, textBody, bytesBody) {
      const init = { method };
      if (headers != null) init.headers = headers;
      if (bytesBody != null) init.body = bytesBody;
      else if (textBody != null) init.body = textBody;
      return await fetcher.fetch(url, init);
    },
    async serviceFetchRequestAsync(fetcher, request) {
      return await fetcher.fetch(request);
    },

    // --- Cache API ---
    cacheDefault() {
      return caches.default;
    },
    async cacheOpenAsync(name) {
      return await caches.open(name);
    },
    async cacheMatchUrlAsync(cache, url, ignoreMethod) {
      const res = await cache.match(url, ignoreMethod ? { ignoreMethod: true } : undefined);
      return res ?? null;
    },
    async cacheMatchRequestAsync(cache, request, ignoreMethod) {
      const res = await cache.match(request, ignoreMethod ? { ignoreMethod: true } : undefined);
      return res ?? null;
    },
    async cachePutUrlAsync(cache, url, response) {
      await cache.put(url, response);
    },
    async cachePutRequestAsync(cache, request, response) {
      await cache.put(request, response);
    },
    async cacheDeleteUrlAsync(cache, url, ignoreMethod) {
      return Boolean(await cache.delete(url, ignoreMethod ? { ignoreMethod: true } : undefined));
    },
    async cacheDeleteRequestAsync(cache, request, ignoreMethod) {
      return Boolean(await cache.delete(request, ignoreMethod ? { ignoreMethod: true } : undefined));
    },

    // --- Scheduled Events ---
    scheduledGetCron(controller) {
      return controller.cron ?? "";
    },
    scheduledGetTimeMs(controller) {
      return Number(controller.scheduledTime ?? Date.now());
    },
    scheduledNoRetry(controller) {
      if (typeof controller.noRetry === "function") {
        controller.noRetry();
      }
    },

    // --- Tail Events ---
    tailSerializeEventsJson(events) {
      const list = Array.isArray(events) ? events : [];
      return JSON.stringify(
        list.map((e) => ({
          scriptName: e.scriptName ?? null,
          outcome: e.outcome ?? null,
          eventTimestamp: typeof e.eventTimestamp === "number" ? e.eventTimestamp : null,
          logsJson: JSON.stringify(e.logs ?? []),
          exceptionsJson: JSON.stringify(e.exceptions ?? []),
        }))
      );
    },

    // --- Workers KV ---
    async kvGetTextAsync(kv, key, cacheTtl) {
      const opts = cacheTtl != null ? { type: "text", cacheTtl } : "text";
      const val = await kv.get(key, opts);
      return val ?? null;
    },
    async kvGetBytesAsync(kv, key, cacheTtl) {
      const opts = cacheTtl != null ? { type: "arrayBuffer", cacheTtl } : "arrayBuffer";
      const buf = await kv.get(key, opts);
      return buf == null ? null : new Uint8Array(buf);
    },
    async kvGetWithMetadataJsonAsync(kv, key, cacheTtl) {
      const opts = cacheTtl != null ? { type: "text", cacheTtl } : "text";
      const res = await kv.getWithMetadata(key, opts);
      return JSON.stringify({ value: res?.value ?? null, metadata: res?.metadata ?? null });
    },
    async kvPutTextAsync(kv, key, value, expiration, expirationTtl, metadataJson) {
      const opts = {};
      if (expiration != null) opts.expiration = expiration;
      if (expirationTtl != null) opts.expirationTtl = expirationTtl;
      if (metadataJson != null) opts.metadata = JSON.parse(metadataJson);
      await kv.put(key, value, Object.keys(opts).length > 0 ? opts : undefined);
    },
    async kvPutBytesAsync(kv, key, value, expiration, expirationTtl, metadataJson) {
      const opts = {};
      if (expiration != null) opts.expiration = expiration;
      if (expirationTtl != null) opts.expirationTtl = expirationTtl;
      if (metadataJson != null) opts.metadata = JSON.parse(metadataJson);
      await kv.put(key, value, Object.keys(opts).length > 0 ? opts : undefined);
    },
    async kvDeleteAsync(kv, key) {
      await kv.delete(key);
    },
    async kvListJsonAsync(kv, prefix, limit, cursor) {
      const opts = {};
      if (prefix != null) opts.prefix = prefix;
      if (limit != null) opts.limit = limit;
      if (cursor != null) opts.cursor = cursor;
      const res = await kv.list(opts);
      return JSON.stringify({
        keys: (res.keys ?? []).map((k) => ({
          name: k.name,
          expiration: k.expiration ?? null,
          metadata: k.metadata ?? null,
        })),
        list_complete: Boolean(res.list_complete),
        cursor: res.cursor ?? null,
      });
    },

    // --- R2 Object Storage ---
    async r2GetAsync(bucket, key) {
      const obj = await bucket.get(key);
      return obj ?? null;
    },
    async r2HeadAsync(bucket, key) {
      const obj = await bucket.head(key);
      return obj ?? null;
    },
    async r2PutTextAsync(bucket, key, value, optionsJson) {
      const obj = await bucket.put(key, value, parseR2PutOptions(optionsJson));
      return obj ?? null;
    },
    async r2PutBytesAsync(bucket, key, value, optionsJson) {
      const obj = await bucket.put(key, value, parseR2PutOptions(optionsJson));
      return obj ?? null;
    },
    async r2DeleteAsync(bucket, keys) {
      await bucket.delete(keys.length === 1 ? keys[0] : keys);
    },
    async r2ListJsonAsync(bucket, prefix, limit, cursor, delimiter) {
      const opts = {};
      if (prefix != null) opts.prefix = prefix;
      if (limit != null) opts.limit = limit;
      if (cursor != null) opts.cursor = cursor;
      if (delimiter != null) opts.delimiter = delimiter;
      const res = await bucket.list(opts);
      return JSON.stringify({
        objects: (res.objects ?? []).map((o) => JSON.parse(serializeR2Meta(o))),
        truncated: Boolean(res.truncated),
        cursor: res.cursor ?? null,
        delimitedPrefixes: res.delimitedPrefixes ?? [],
      });
    },
    r2ObjectMetadataJson(r2Object) {
      return serializeR2Meta(r2Object);
    },
    async r2ObjectTextAsync(r2Object) {
      return await r2Object.text();
    },
    async r2ObjectBytesAsync(r2Object) {
      return new Uint8Array(await r2Object.arrayBuffer());
    },

    // --- D1 SQL Database ---
    d1Prepare(db, query) {
      return db.prepare(query);
    },
    d1BindJson(stmt, paramsJson) {
      const rawParams = JSON.parse(paramsJson);
      const bound = rawParams.map((p) => {
        if (p !== null && typeof p === "object" && typeof p.__sharpflare_bytes === "string") {
          return decodeBase64ToUint8Array(p.__sharpflare_bytes);
        }
        return p;
      });
      return stmt.bind(...bound);
    },
    async d1AllJsonAsync(stmt) {
      const res = await stmt.all();
      return JSON.stringify(res);
    },
    async d1FirstJsonAsync(stmt, columnName) {
      const val = columnName != null ? await stmt.first(columnName) : await stmt.first();
      return val === null || val === undefined ? null : JSON.stringify(val);
    },
    async d1RunJsonAsync(stmt) {
      const res = await stmt.run();
      return JSON.stringify(res);
    },
    async d1RawJsonAsync(stmt, columnNames) {
      const res = await stmt.raw({ columnNames: Boolean(columnNames) });
      return JSON.stringify(res);
    },
    async d1ExecJsonAsync(db, query) {
      const res = await db.exec(query);
      return JSON.stringify(res);
    },
    async d1BatchJsonAsync(db, statements) {
      const res = await db.batch(statements);
      return JSON.stringify(res);
    },

    // --- Queues ---
    async queueSendTextAsync(queue, body, contentType, delaySeconds) {
      const opts = { contentType };
      if (delaySeconds != null) opts.delaySeconds = delaySeconds;
      await queue.send(body, opts);
    },
    async queueSendJsonAsync(queue, jsonBody, delaySeconds) {
      const opts = { contentType: "json" };
      if (delaySeconds != null) opts.delaySeconds = delaySeconds;
      await queue.send(JSON.parse(jsonBody), opts);
    },
    async queueSendBytesAsync(queue, body, delaySeconds) {
      const opts = { contentType: "bytes" };
      if (delaySeconds != null) opts.delaySeconds = delaySeconds;
      await queue.send(body, opts);
    },
    async queueSendBatchJsonAsync(queue, batchJson, delaySeconds) {
      const items = JSON.parse(batchJson);
      const opts = delaySeconds != null ? { delaySeconds } : undefined;
      await queue.sendBatch(items, opts);
    },
    queueBatchGetQueueName(batch) {
      return batch.queue ?? "";
    },
    queueBatchGetMessages(batch) {
      return Array.from(batch.messages ?? []);
    },
    queueBatchAckAll(batch) {
      batch.ackAll();
    },
    queueBatchRetryAll(batch, delaySeconds) {
      batch.retryAll(delaySeconds != null ? { delaySeconds } : undefined);
    },
    queueMessageGetMetaJson(message) {
      return JSON.stringify({
        id: message.id ?? "",
        timestampMs: message.timestamp instanceof Date ? message.timestamp.getTime() : Number(message.timestamp ?? Date.now()),
        attempts: message.attempts ?? 1,
      });
    },
    queueMessageGetBodyText(message) {
      const body = message.body;
      if (typeof body === "string") return body;
      if (body instanceof Uint8Array) return new TextDecoder().decode(body);
      if (body instanceof ArrayBuffer) return new TextDecoder().decode(new Uint8Array(body));
      return JSON.stringify(body);
    },
    queueMessageGetBodyBytes(message) {
      const body = message.body;
      if (body instanceof Uint8Array) return body;
      if (body instanceof ArrayBuffer) return new Uint8Array(body);
      if (typeof body === "string") return new TextEncoder().encode(body);
      return new TextEncoder().encode(JSON.stringify(body));
    },
    queueMessageAck(message) {
      message.ack();
    },
    queueMessageRetry(message, delaySeconds) {
      message.retry(delaySeconds != null ? { delaySeconds } : undefined);
    },

    // --- Durable Objects ---
    doIdFromName(ns, name) {
      return ns.idFromName(name);
    },
    doIdFromString(ns, hexId) {
      return ns.idFromString(hexId);
    },
    doNewUniqueId(ns, jurisdiction) {
      return jurisdiction != null ? ns.newUniqueId({ jurisdiction }) : ns.newUniqueId();
    },
    doIdToString(id) {
      return id.toString();
    },
    doIdGetName(id) {
      return id.name ?? null;
    },
    doGetStub(ns, id) {
      return ns.get(id);
    },
    doStateGetId(state) {
      return state.id;
    },
    doStateGetStorage(state) {
      return state.storage;
    },
    async doStateBlockConcurrencyWhileAsync(state, startCallback) {
      await state.blockConcurrencyWhile(() => {
        const { promise, handle } = createDeferred();
        startCallback(handle);
        return promise;
      });
    },
    doStateAcceptWebSocket(state, ws, tags) {
      if (tags != null && tags.length > 0) state.acceptWebSocket(ws, tags);
      else state.acceptWebSocket(ws);
    },
    doStateGetWebSockets(state, tag) {
      return tag != null ? state.getWebSockets(tag) : state.getWebSockets();
    },
    async doStorageGetJsonAsync(storage, key) {
      const val = await storage.get(key);
      return val === undefined ? null : JSON.stringify(val);
    },
    async doStoragePutJsonAsync(storage, key, jsonValue) {
      await storage.put(key, JSON.parse(jsonValue));
    },
    async doStorageDeleteAsync(storage, key) {
      return Boolean(await storage.delete(key));
    },
    async doStorageDeleteAllAsync(storage) {
      await storage.deleteAll();
    },
    async doStorageListJsonAsync(storage, prefix, limit, reverse) {
      const opts = {};
      if (prefix != null) opts.prefix = prefix;
      if (limit != null) opts.limit = limit;
      if (reverse) opts.reverse = true;
      const map = await storage.list(opts);
      const obj = Object.create(null);
      for (const [k, v] of map.entries()) {
        obj[k] = v;
      }
      return JSON.stringify(obj);
    },
    async doStorageGetAlarmAsync(storage) {
      const alarm = await storage.getAlarm();
      return alarm == null ? null : Number(alarm);
    },
    async doStorageSetAlarmAsync(storage, scheduledTimeMs) {
      await storage.setAlarm(scheduledTimeMs);
    },
    async doStorageDeleteAlarmAsync(storage) {
      await storage.deleteAlarm();
    },

    // --- Workers AI ---
    async aiRunJsonAsync(ai, model, inputJson) {
      const res = await ai.run(model, JSON.parse(inputJson));
      return JSON.stringify(res);
    },
    async aiRunBytesAsync(ai, model, inputJson) {
      const res = await ai.run(model, JSON.parse(inputJson));
      if (res instanceof Uint8Array) return res;
      if (res instanceof ArrayBuffer) return new Uint8Array(res);
      if (res instanceof ReadableStream) {
        return new Uint8Array(await new Response(res).arrayBuffer());
      }
      return new TextEncoder().encode(JSON.stringify(res));
    },

    // --- Vectorize ---
    async vectorizeQueryJsonAsync(index, vector, optionsJson) {
      const opts = optionsJson != null ? JSON.parse(optionsJson) : undefined;
      const res = await index.query(Array.from(vector), opts);
      return JSON.stringify(res);
    },
    async vectorizeInsertJsonAsync(index, vectorsJson) {
      const res = await index.insert(JSON.parse(vectorsJson));
      return JSON.stringify(res);
    },
    async vectorizeUpsertJsonAsync(index, vectorsJson) {
      const res = await index.upsert(JSON.parse(vectorsJson));
      return JSON.stringify(res);
    },
    async vectorizeGetByIdsJsonAsync(index, ids) {
      const res = await index.getByIds(ids);
      return JSON.stringify(res);
    },
    async vectorizeDeleteByIdsJsonAsync(index, ids) {
      const res = await index.deleteByIds(ids);
      return JSON.stringify(res);
    },

    // --- Hyperdrive ---
    hyperdriveGetInfoJson(hyperdrive) {
      return JSON.stringify({
        connectionString: hyperdrive.connectionString ?? "",
        host: hyperdrive.host ?? "",
        port: Number(hyperdrive.port ?? 0),
        user: hyperdrive.user ?? "",
        password: hyperdrive.password ?? "",
        database: hyperdrive.database ?? "",
      });
    },

    // --- WebSockets ---
    wsCreatePair() {
      const pair = new WebSocketPair();
      return [pair[0], pair[1]];
    },
    wsAccept(ws) {
      ws.accept();
    },
    wsSendText(ws, message) {
      ws.send(message);
    },
    wsSendBytes(ws, message) {
      ws.send(message);
    },
    wsClose(ws, code, reason) {
      if (code != null && reason != null) ws.close(code, reason);
      else if (code != null) ws.close(code);
      else ws.close();
    },
    wsOnMessage(ws, handler) {
      ws.addEventListener("message", (event) => {
        if (typeof event.data === "string") {
          handler(event.data, null);
        } else if (event.data instanceof ArrayBuffer) {
          handler(null, new Uint8Array(event.data));
        } else if (event.data instanceof Uint8Array) {
          handler(null, event.data);
        } else {
          handler(String(event.data), null);
        }
      });
    },
    wsOnClose(ws, handler) {
      ws.addEventListener("close", (event) => {
        handler(event.code ?? 1000, event.reason ?? "", Boolean(event.wasClean));
      });
    },
    wsOnError(ws, handler) {
      ws.addEventListener("error", (event) => {
        handler(String(event.message ?? event.error ?? "WebSocket error"));
      });
    },
  });
}
