// SharpFlare .NET 12 NativeAOT WASI Runtime Host for Cloudflare Workers (workerd)
// Bridges WASI Preview 2 core-module imports and SharpFlare's binary host ABI to sharpflare-host.mjs.

const utf8Decoder = new TextDecoder("utf-8");
const utf8Encoder = new TextEncoder();

const RETURN_ERROR = -1;
const RETURN_VOID = 0;
const RETURN_BOOL = 1;
const RETURN_INT32 = 2;
const RETURN_FLOAT64 = 3;
const RETURN_NULLABLE_FLOAT64 = 4;
const RETURN_HANDLE = 5;
const RETURN_STRING = 6;
const RETURN_BYTES = 7;
const RETURN_STRING_ARRAY = 8;
const RETURN_HANDLE_ARRAY = 9;

const CB_ONESHOT_HANDLE = 1;
const CB_WS_MESSAGE = 2;
const CB_WS_CLOSE = 3;
const CB_WS_ERROR = 4;

export function createConsoleChannel(writeFn) {
  let buffer = "";
  const sink = Object.freeze({
    write(bytes) {
      buffer += utf8Decoder.decode(bytes, { stream: true });
      const lines = buffer.split(/\r?\n/);
      buffer = lines.pop() ?? "";
      for (const line of lines) writeFn(line);
    },
  });
  return {
    sink,
    flush() {
      buffer += utf8Decoder.decode();
      if (buffer.length > 0) {
        const lines = buffer.split(/\r?\n/);
        buffer = "";
        for (const line of lines) {
          if (line.length > 0) writeFn(line);
        }
      }
    },
  };
}

function fillCryptoRandom(target) {
  const maxChunk = 65536;
  for (let offset = 0; offset < target.byteLength; offset += maxChunk) {
    const end = Math.min(offset + maxChunk, target.byteLength);
    crypto.getRandomValues(target.subarray(offset, end));
  }
}

function createWasiPreview2Imports(wasmModule, getInstance, stdoutSink, stderrSink) {
  let nextPollableId = 16;
  let disposed = false;
  const timerDeadlines = new Map();

  const memView = () => new DataView(getInstance().exports.memory.buffer);
  const memBytes = () => new Uint8Array(getInstance().exports.memory.buffer);
  const cabiRealloc = (oldPtr, oldSize, align, newSize) =>
    getInstance().exports.cabi_realloc(oldPtr, oldSize, align, newSize);
  const nowNs = () => BigInt(Math.round(performance.now() * 1e6));

  function scheduleTimerPollable(deadlineNs) {
    const id = nextPollableId++;
    const remainNs = deadlineNs - nowNs();
    const rawDelayMs = remainNs <= 0n ? 0 : Number((remainNs + 999999n) / 1000000n);
    let timeoutHandle = null;
    if (!disposed && rawDelayMs <= 2147483647) {
      timeoutHandle = setTimeout(() => {
        if (disposed) return;
        const inst = getInstance();
        const entry = timerDeadlines.get(id);
        if (inst && entry) {
          entry.timeoutHandle = null;
          inst.exports.sharpflare_pump?.();
        }
      }, rawDelayMs);
    }
    timerDeadlines.set(id, { deadlineNs, timeoutHandle });
    return id;
  }

  const handlers = {
    "[resource-drop]pollable": (id) => {
      const entry = timerDeadlines.get(id);
      if (entry) {
        if (entry.timeoutHandle !== null) {
          clearTimeout(entry.timeoutHandle);
        }
        timerDeadlines.delete(id);
      }
    },
    "get-environment": (retPtr) => {
      const dv = memView();
      dv.setInt32(retPtr, 0, true);
      dv.setInt32(retPtr + 4, 0, true);
    },
    "get-arguments": (retPtr) => {
      const dv = memView();
      dv.setInt32(retPtr, 0, true);
      dv.setInt32(retPtr + 4, 0, true);
    },
    "get-directories": (retPtr) => {
      const dv = memView();
      dv.setInt32(retPtr, 0, true);
      dv.setInt32(retPtr + 4, 0, true);
    },
    "exit": (status) => {
      throw new Error(`SharpFlare WASI guest exited unexpectedly (status=${status}).`);
    },
    "exit-with-code": (code) => {
      throw new Error(`SharpFlare WASI guest exited unexpectedly (code=${code}).`);
    },
    "get-stdin": () => 0,
    "get-stdout": () => 1,
    "get-stderr": () => 2,
    "get-terminal-stdin": (retPtr) => {
      memView().setUint8(retPtr, 0);
    },
    "get-terminal-stdout": (retPtr) => {
      memView().setUint8(retPtr, 0);
    },
    "get-terminal-stderr": (retPtr) => {
      memView().setUint8(retPtr, 0);
    },
    "[method]input-stream.subscribe": () => 1,
    "[method]output-stream.subscribe": () => 1,
    "[method]output-stream.check-write": (_self, retPtr) => {
      const dv = memView();
      dv.setUint8(retPtr, 0);
      dv.setBigUint64(retPtr + 8, 1048576n, true);
    },
    "[method]output-stream.write": (self, ptr, len, retPtr) => {
      const slice = memBytes().subarray(ptr, ptr + len);
      if (self === 2) stderrSink.write(slice);
      else stdoutSink.write(slice);
      memView().setUint8(retPtr, 0);
    },
    "[method]output-stream.blocking-write-and-flush": (self, ptr, len, retPtr) => {
      const slice = memBytes().subarray(ptr, ptr + len);
      if (self === 2) stderrSink.write(slice);
      else stdoutSink.write(slice);
      memView().setUint8(retPtr, 0);
    },
    "[method]output-stream.flush": (_self, retPtr) => {
      memView().setUint8(retPtr, 0);
    },
    "[method]output-stream.blocking-flush": (_self, retPtr) => {
      memView().setUint8(retPtr, 0);
    },
    "subscribe-instant": (instantNs) => scheduleTimerPollable(BigInt.asUintN(64, instantNs)),
    "subscribe-duration": (durNs) => scheduleTimerPollable(nowNs() + BigInt.asUintN(64, durNs)),
    "[method]pollable.ready": (id) => {
      const entry = timerDeadlines.get(id);
      return entry === undefined || nowNs() >= entry.deadlineNs ? 1 : 0;
    },
    "[method]pollable.block": () => {},
    "poll": (listPtr, listLen, retPtr) => {
      const dv = memView();
      const current = nowNs();
      const ready = [];
      for (let i = 0; i < listLen; i++) {
        const pid = dv.getInt32(listPtr + i * 4, true);
        const entry = timerDeadlines.get(pid);
        if (entry === undefined || current >= entry.deadlineNs) {
          ready.push(i);
        }
      }
      const outPtr = ready.length > 0 ? cabiRealloc(0, 0, 4, ready.length * 4) : 0;
      const dvAfter = memView();
      for (let i = 0; i < ready.length; i++) {
        dvAfter.setUint32(outPtr + i * 4, ready[i], true);
      }
      dvAfter.setInt32(retPtr, outPtr, true);
      dvAfter.setInt32(retPtr + 4, ready.length, true);
    },
    "get-random-bytes": (lenBig, retPtr) => {
      const len = Number(lenBig);
      const outPtr = len > 0 ? cabiRealloc(0, 0, 1, len) : 0;
      if (len > 0) {
        fillCryptoRandom(memBytes().subarray(outPtr, outPtr + len));
      }
      const dvAfter = memView();
      dvAfter.setInt32(retPtr, outPtr, true);
      dvAfter.setInt32(retPtr + 4, len, true);
    },
    "get-random-u64": () => {
      const arr = new BigUint64Array(1);
      crypto.getRandomValues(arr);
      return arr[0];
    },
  };

  const imports = Object.create(null);
  for (const imp of WebAssembly.Module.imports(wasmModule)) {
    if (!imp.module.startsWith("wasi:")) continue;
    const modBag = (imports[imp.module] ??= Object.create(null));

    if (imp.name.startsWith("[resource-drop]")) {
      modBag[imp.name] = handlers[imp.name] ?? (() => {});
    } else if (imp.module.startsWith("wasi:clocks/monotonic-clock") && imp.name === "now") {
      modBag[imp.name] = nowNs;
    } else if (imp.module.startsWith("wasi:clocks/monotonic-clock") && imp.name === "resolution") {
      modBag[imp.name] = () => 1000000n;
    } else if (imp.module.startsWith("wasi:clocks/wall-clock") && imp.name === "now") {
      modBag[imp.name] = (retPtr) => {
        const ms = Date.now();
        const dv = memView();
        dv.setBigUint64(retPtr, BigInt(Math.floor(ms / 1000)), true);
        dv.setUint32(retPtr + 8, (ms % 1000) * 1_000_000, true);
      };
    } else if (imp.module.startsWith("wasi:clocks/wall-clock") && imp.name === "resolution") {
      modBag[imp.name] = (retPtr) => {
        const dv = memView();
        dv.setBigUint64(retPtr, 0n, true);
        dv.setUint32(retPtr + 8, 1_000_000, true);
      };
    } else if (handlers[imp.name]) {
      modBag[imp.name] = handlers[imp.name];
    } else {
      // Unreachable filesystem / socket imports return result::err discriminant 1
      modBag[imp.name] = (...args) => {
        const retPtr = args[args.length - 1];
        if (typeof retPtr === "number") {
          memView().setUint8(retPtr, 1);
        }
      };
    }
  }

  return {
    imports,
    dispose() {
      disposed = true;
      for (const [, entry] of timerDeadlines) {
        if (entry.timeoutHandle !== null) {
          clearTimeout(entry.timeoutHandle);
        }
      }
      timerDeadlines.clear();
    },
  };
}

export function openSharpFlareWasiSession({ wasmModule, createSharpFlareHost, stdoutChannel, stderrChannel }) {
  const host = createSharpFlareHost();
  let instance = null;
  let closed = false;

  // 1-indexed free-list handle table storing live JS objects referenced by C# WasiJsHandles
  const handles = [null];
  const freeHandleIds = [];

  function allocHandle(obj) {
    if (obj === null || obj === undefined) return 0;
    const id = freeHandleIds.length > 0 ? freeHandleIds.pop() : handles.length;
    handles[id] = obj;
    return id;
  }

  function getHandle(id) {
    return id > 0 ? (handles[id] ?? null) : null;
  }

  function releaseHandle(id) {
    if (id > 0 && id < handles.length && handles[id] !== null) {
      handles[id] = null;
      freeHandleIds.push(id);
    }
  }

  const methodCache = new Map();
  function resolveHostMethod(methodPtr, methodLen) {
    let fn = methodCache.get(methodPtr);
    if (fn === undefined) {
      const u8 = new Uint8Array(instance.exports.memory.buffer);
      const name = utf8Decoder.decode(u8.subarray(methodPtr, methodPtr + methodLen));
      fn = host[name];
      if (typeof fn !== "function") {
        throw new Error(`SharpFlare WASI host method '${name}' is not defined.`);
      }
      methodCache.set(methodPtr, fn);
    }
    return fn;
  }

  function allocGuestBytes(bytes) {
    if (bytes.byteLength === 0) return 0;
    const ptr = instance.exports.sharpflare_alloc(bytes.byteLength);
    new Uint8Array(instance.exports.memory.buffer).set(bytes, ptr);
    return ptr;
  }

  function allocTempUtf8(str) {
    if (str === null || str === undefined) return { ptr: 0, len: -1 };
    if (str.length === 0) return { ptr: 0, len: 0 };
    const encoded = utf8Encoder.encode(str);
    return { ptr: allocGuestBytes(encoded), len: encoded.byteLength };
  }

  function freeTemp(ptr) {
    if (ptr !== 0) {
      instance.exports.sharpflare_free(ptr);
    }
  }

  function createCallbackBridge(callbackId, callbackKind) {
    switch (callbackKind) {
      case CB_ONESHOT_HANDLE:
        return (jsObj) => {
          if (closed) return;
          const h = allocHandle(jsObj);
          instance.exports.sharpflare_invoke_callback(callbackId, CB_ONESHOT_HANDLE, h, 0, 0, -1, 0, -1);
        };
      case CB_WS_MESSAGE:
        return (text, bytes) => {
          if (closed) return;
          const t = allocTempUtf8(text);
          let bPtr = 0;
          let bLen = -1;
          if (bytes !== null && bytes !== undefined) {
            bLen = bytes.byteLength;
            bPtr = bLen > 0 ? allocGuestBytes(bytes) : 0;
          }
          try {
            instance.exports.sharpflare_invoke_callback(callbackId, CB_WS_MESSAGE, 0, 0, t.ptr, t.len, bPtr, bLen);
          } finally {
            freeTemp(t.ptr);
            freeTemp(bPtr);
          }
        };
      case CB_WS_CLOSE:
        return (code, reason, wasClean) => {
          if (closed) return;
          const r = allocTempUtf8(reason ?? "");
          try {
            instance.exports.sharpflare_invoke_callback(
              callbackId,
              CB_WS_CLOSE,
              code | 0,
              wasClean ? 1 : 0,
              r.ptr,
              r.len,
              0,
              -1
            );
          } finally {
            freeTemp(r.ptr);
          }
        };
      case CB_WS_ERROR:
        return (errText) => {
          if (closed) return;
          const e = allocTempUtf8(String(errText ?? "WebSocket error"));
          try {
            instance.exports.sharpflare_invoke_callback(callbackId, CB_WS_ERROR, 0, 0, e.ptr, e.len, 0, -1);
          } finally {
            freeTemp(e.ptr);
          }
        };
      default:
        throw new Error(`Unsupported SharpFlare WASI callback kind '${callbackKind}'.`);
    }
  }

  function unpackArgs(argsPtr, argsLen) {
    if (argsLen <= 0 || argsPtr === 0) return [];
    const buf = instance.exports.memory.buffer;
    const u8 = new Uint8Array(buf);
    const dv = new DataView(buf);
    let pos = argsPtr;
    const count = u8[pos++];
    const args = new Array(count);

    for (let i = 0; i < count; i++) {
      const tag = u8[pos++];
      switch (tag) {
        case 0: // null
          args[i] = null;
          break;
        case 1: // bool
          args[i] = u8[pos++] !== 0;
          break;
        case 2: // int32
          args[i] = dv.getInt32(pos, true);
          pos += 4;
          break;
        case 3: // float64
          args[i] = dv.getFloat64(pos, true);
          pos += 8;
          break;
        case 4: { // handle
          const id = dv.getInt32(pos, true);
          pos += 4;
          args[i] = getHandle(id);
          break;
        }
        case 5: { // string
          const len = dv.getInt32(pos, true);
          pos += 4;
          args[i] = len === 0 ? "" : utf8Decoder.decode(u8.subarray(pos, pos + len));
          pos += len;
          break;
        }
        case 6: { // bytes (copied into standalone Uint8Array safe across async/memory.grow)
          const len = dv.getInt32(pos, true);
          pos += 4;
          args[i] = u8.slice(pos, pos + len);
          pos += len;
          break;
        }
        case 7: { // string[]
          const arrLen = dv.getInt32(pos, true);
          pos += 4;
          const arr = new Array(arrLen);
          for (let j = 0; j < arrLen; j++) {
            const sLen = dv.getInt32(pos, true);
            pos += 4;
            arr[j] = sLen === 0 ? "" : utf8Decoder.decode(u8.subarray(pos, pos + sLen));
            pos += sLen;
          }
          args[i] = arr;
          break;
        }
        case 8: { // handle[]
          const arrLen = dv.getInt32(pos, true);
          pos += 4;
          const arr = new Array(arrLen);
          for (let j = 0; j < arrLen; j++) {
            arr[j] = getHandle(dv.getInt32(pos, true));
            pos += 4;
          }
          args[i] = arr;
          break;
        }
        case 9: { // double[]
          const arrLen = dv.getInt32(pos, true);
          pos += 4;
          const arr = new Float64Array(arrLen);
          for (let j = 0; j < arrLen; j++) {
            arr[j] = dv.getFloat64(pos, true);
            pos += 8;
          }
          args[i] = arr;
          break;
        }
        case 10: { // callback
          const cbId = dv.getInt32(pos, true);
          pos += 4;
          const cbKind = u8[pos++];
          args[i] = createCallbackBridge(cbId, cbKind);
          break;
        }
        default:
          throw new Error(`Invalid SharpFlare WASI argument tag '${tag}'.`);
      }
    }
    return args;
  }

  function encodeError(err) {
    const msg = err instanceof Error ? (err.stack || err.message) : String(err ?? "Host error");
    const bytes = utf8Encoder.encode(msg);
    const ptr = allocGuestBytes(bytes);
    return { kind: RETURN_ERROR, aux: bytes.byteLength, ptr, f64: 0 };
  }

  function encodeReturnValue(expectedKind, value) {
    switch (expectedKind) {
      case RETURN_VOID:
        return { kind: RETURN_VOID, aux: 0, ptr: 0, f64: 0 };
      case RETURN_BOOL:
        return { kind: RETURN_BOOL, aux: value ? 1 : 0, ptr: 0, f64: 0 };
      case RETURN_INT32:
        return { kind: RETURN_INT32, aux: value | 0, ptr: 0, f64: 0 };
      case RETURN_FLOAT64:
        return { kind: RETURN_FLOAT64, aux: 0, ptr: 0, f64: Number(value ?? 0) };
      case RETURN_NULLABLE_FLOAT64:
        return value === null || value === undefined
          ? { kind: RETURN_NULLABLE_FLOAT64, aux: 0, ptr: 0, f64: 0 }
          : { kind: RETURN_NULLABLE_FLOAT64, aux: 1, ptr: 0, f64: Number(value) };
      case RETURN_HANDLE:
        return { kind: RETURN_HANDLE, aux: allocHandle(value), ptr: 0, f64: 0 };
      case RETURN_STRING: {
        if (value === null || value === undefined) {
          return { kind: RETURN_STRING, aux: -1, ptr: 0, f64: 0 };
        }
        const str = String(value);
        if (str.length === 0) {
          return { kind: RETURN_STRING, aux: 0, ptr: 0, f64: 0 };
        }
        const encoded = utf8Encoder.encode(str);
        const ptr = allocGuestBytes(encoded);
        return { kind: RETURN_STRING, aux: encoded.byteLength, ptr, f64: 0 };
      }
      case RETURN_BYTES: {
        if (value === null || value === undefined) {
          return { kind: RETURN_BYTES, aux: -1, ptr: 0, f64: 0 };
        }
        const bytes = value instanceof Uint8Array
          ? value
          : (value instanceof ArrayBuffer ? new Uint8Array(value) : new Uint8Array(0));
        if (bytes.byteLength === 0) {
          return { kind: RETURN_BYTES, aux: 0, ptr: 0, f64: 0 };
        }
        const ptr = allocGuestBytes(bytes);
        return { kind: RETURN_BYTES, aux: bytes.byteLength, ptr, f64: 0 };
      }
      case RETURN_STRING_ARRAY: {
        const list = Array.isArray(value) ? value : [];
        if (list.length === 0) {
          return { kind: RETURN_STRING_ARRAY, aux: 0, ptr: 0, f64: 0 };
        }
        const chunks = new Array(list.length);
        let total = 0;
        for (let i = 0; i < list.length; i++) {
          const b = utf8Encoder.encode(String(list[i] ?? ""));
          chunks[i] = b;
          total += 4 + b.byteLength;
        }
        const ptr = instance.exports.sharpflare_alloc(total);
        const buf = instance.exports.memory.buffer;
        const u8 = new Uint8Array(buf);
        const dv = new DataView(buf);
        let pos = ptr;
        for (let i = 0; i < chunks.length; i++) {
          const b = chunks[i];
          dv.setInt32(pos, b.byteLength, true);
          pos += 4;
          u8.set(b, pos);
          pos += b.byteLength;
        }
        return { kind: RETURN_STRING_ARRAY, aux: chunks.length, ptr, f64: 0 };
      }
      case RETURN_HANDLE_ARRAY: {
        const list = Array.isArray(value) ? value : [];
        if (list.length === 0) {
          return { kind: RETURN_HANDLE_ARRAY, aux: 0, ptr: 0, f64: 0 };
        }
        const ptr = instance.exports.sharpflare_alloc(list.length * 4);
        const dv = new DataView(instance.exports.memory.buffer);
        for (let i = 0; i < list.length; i++) {
          dv.setInt32(ptr + i * 4, allocHandle(list[i]), true);
        }
        return { kind: RETURN_HANDLE_ARRAY, aux: list.length, ptr, f64: 0 };
      }
      default:
        throw new Error(`Unsupported SharpFlare WASI return kind '${expectedKind}'.`);
    }
  }

  function writeReturnSlot(retSlotPtr, encoded) {
    const dv = new DataView(instance.exports.memory.buffer);
    dv.setInt32(retSlotPtr, encoded.kind, true);
    dv.setInt32(retSlotPtr + 4, encoded.aux, true);
    if (encoded.kind === RETURN_FLOAT64 || encoded.kind === RETURN_NULLABLE_FLOAT64) {
      dv.setFloat64(retSlotPtr + 8, encoded.f64, true);
    } else {
      dv.setInt32(retSlotPtr + 8, encoded.ptr, true);
      dv.setInt32(retSlotPtr + 12, 0, true);
    }
  }

  const pendingExports = new Map();
  let nextExportCallId = 1;

  const sharpflareHostImports = {
    invoke_sync(methodPtr, methodLen, expectedReturnKind, argsPtr, argsLen, retSlotPtr) {
      try {
        const fn = resolveHostMethod(methodPtr, methodLen);
        const args = unpackArgs(argsPtr, argsLen);
        const result = fn(...args);
        writeReturnSlot(retSlotPtr, encodeReturnValue(expectedReturnKind, result));
      } catch (err) {
        writeReturnSlot(retSlotPtr, encodeError(err));
      }
    },
    invoke_async(methodPtr, methodLen, expectedReturnKind, argsPtr, argsLen, promiseId) {
      let resultPromise;
      try {
        const fn = resolveHostMethod(methodPtr, methodLen);
        const args = unpackArgs(argsPtr, argsLen);
        resultPromise = Promise.resolve(fn(...args));
      } catch (syncErr) {
        resultPromise = Promise.reject(syncErr);
      }

      resultPromise.then(
        (value) => {
          if (closed) return;
          const encoded = encodeReturnValue(expectedReturnKind, value);
          instance.exports.sharpflare_complete_promise(
            promiseId,
            encoded.kind,
            encoded.aux,
            encoded.ptr,
            encoded.f64
          );
        },
        (err) => {
          if (closed) return;
          const encoded = encodeError(err);
          instance.exports.sharpflare_complete_promise(
            promiseId,
            encoded.kind,
            encoded.aux,
            encoded.ptr,
            0
          );
        }
      );
    },
    release_handle(handleId) {
      releaseHandle(handleId);
    },
    resolve_export(callId, handleId) {
      const entry = pendingExports.get(callId);
      if (!entry) return;
      pendingExports.delete(callId);
      entry.resolve(handleId > 0 ? getHandle(handleId) : undefined);
    },
    reject_export(callId, msgPtr, msgLen) {
      const entry = pendingExports.get(callId);
      if (!entry) return;
      pendingExports.delete(callId);
      const u8 = new Uint8Array(instance.exports.memory.buffer);
      const message = msgLen > 0 ? utf8Decoder.decode(u8.subarray(msgPtr, msgPtr + msgLen)) : "Managed Worker error";
      entry.reject(new Error(message));
    },
  };

  const wasi = createWasiPreview2Imports(
    wasmModule,
    () => instance,
    stdoutChannel.sink,
    stderrChannel.sink
  );

  const allImports = {
    ...wasi.imports,
    "sharpflare.host": sharpflareHostImports,
  };

  instance = new WebAssembly.Instance(wasmModule, allImports);
  if (typeof instance.exports._initialize === "function") {
    instance.exports._initialize();
  }

  function runExportCall(invoker) {
    if (closed) {
      return Promise.reject(new Error("SharpFlare WASI session is closed."));
    }
    const callId = nextExportCallId++;
    return new Promise((resolve, reject) => {
      pendingExports.set(callId, { resolve, reject });
      try {
        invoker(callId);
      } catch (err) {
        pendingExports.delete(callId);
        reject(err);
      }
    });
  }

  return Object.freeze({
    rawExports: instance.exports,
    close() {
      if (closed) return Promise.resolve();
      closed = true;
      wasi.dispose();
      for (const [, entry] of pendingExports) {
        entry.reject(new Error("SharpFlare WASI session was closed."));
      }
      pendingExports.clear();
      handles.length = 1;
      freeHandleIds.length = 0;
      return Promise.resolve();
    },
    fetch(request, env, ctx) {
      const reqH = allocHandle(request);
      const envH = allocHandle(env);
      const ctxH = allocHandle(ctx);
      return runExportCall((callId) => instance.exports.sharpflare_fetch(reqH, envH, ctxH, callId));
    },
    scheduled(controller, env, ctx) {
      const ctrlH = allocHandle(controller);
      const envH = allocHandle(env);
      const ctxH = allocHandle(ctx);
      return runExportCall((callId) => instance.exports.sharpflare_scheduled(ctrlH, envH, ctxH, callId));
    },
    queue(batch, env, ctx) {
      const batchH = allocHandle(batch);
      const envH = allocHandle(env);
      const ctxH = allocHandle(ctx);
      return runExportCall((callId) => instance.exports.sharpflare_queue(batchH, envH, ctxH, callId));
    },
    tail(events, env, ctx) {
      const eventsH = allocHandle(events);
      const envH = allocHandle(env);
      const ctxH = allocHandle(ctx);
      return runExportCall((callId) => instance.exports.sharpflare_tail(eventsH, envH, ctxH, callId));
    },
    createDurableObject(exportName, state, env) {
      const stateH = allocHandle(state);
      const envH = allocHandle(env);
      return instance.exports[exportName](stateH, envH);
    },
    releaseDurableObject(exportName, id) {
      instance.exports[exportName]?.(id);
    },
    durableObjectFetch(exportName, id, request) {
      const reqH = allocHandle(request);
      return runExportCall((callId) => instance.exports[exportName](id, reqH, callId));
    },
    durableObjectAlarm(exportName, id) {
      return runExportCall((callId) => instance.exports[exportName](id, callId));
    },
    durableObjectWsMessage(exportName, id, ws, message) {
      const wsH = allocHandle(ws);
      const text = typeof message === "string" ? allocTempUtf8(message) : { ptr: 0, len: -1 };
      let bPtr = 0;
      let bLen = -1;
      if (message instanceof ArrayBuffer) {
        const view = new Uint8Array(message);
        bLen = view.byteLength;
        bPtr = bLen > 0 ? allocGuestBytes(view) : 0;
      } else if (message instanceof Uint8Array) {
        bLen = message.byteLength;
        bPtr = bLen > 0 ? allocGuestBytes(message) : 0;
      }
      try {
        return runExportCall((callId) =>
          instance.exports[exportName](id, wsH, text.ptr, text.len, bPtr, bLen, callId)
        );
      } finally {
        freeTemp(text.ptr);
        freeTemp(bPtr);
      }
    },
    durableObjectWsClose(exportName, id, ws, code, reason, wasClean) {
      const wsH = allocHandle(ws);
      const r = allocTempUtf8(reason ?? "");
      try {
        return runExportCall((callId) =>
          instance.exports[exportName](id, wsH, code | 0, r.ptr, r.len, wasClean ? 1 : 0, callId)
        );
      } finally {
        freeTemp(r.ptr);
      }
    },
    durableObjectWsError(exportName, id, ws, error) {
      const wsH = allocHandle(ws);
      const e = allocTempUtf8(String(error ?? "WebSocket error"));
      try {
        return runExportCall((callId) =>
          instance.exports[exportName](id, wsH, e.ptr, e.len, callId)
        );
      } finally {
        freeTemp(e.ptr);
      }
    },
  });
}
