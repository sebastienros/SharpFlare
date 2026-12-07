---
title: Limitations
description: Known constraints of AOT WebAssembly and Cloudflare Workers (reflection, bundle sizes, single-threading, streaming, and sandbox rules).
---

SharpFlare builds on **NetWasm** (closed-world AOT .NET-to-WebAssembly) and **Cloudflare Workers (`workerd`)**. Understand these constraints before choosing SharpFlare for a workload.

## 1. No dynamic reflection or runtime codegen

NetWasm performs closed-world static analysis and strips runtime reflection metadata:

- `System.Reflection.Emit`, `Expression.Compile()`, and `dynamic` are unsupported.
- Reflection-based `JsonSerializer.Serialize(obj)` is unsupported. Always define a compile-time `JsonSerializerContext`:

```csharp
[JsonSerializable(typeof(MyPayload))]
internal partial class AppJsonContext : JsonSerializerContext;

return CfResponse.Json(payload, AppJsonContext.Default.MyPayload);
```

- NuGet packages that rely on runtime reflection (e.g., Newtonsoft.Json, EF Core, reflection-based DI containers) will not compile or run under NetWasm. Prefer source-generated libraries.

## 2. Bundle size limits

Cloudflare Workers limits total compressed (gzip) upload size to **3 MB** (Free plan) or **10 MB** (Paid plan).

- Always build with `-c Release` so `wasm-opt -Oz` runs, and keep `"minify": true` in `wrangler.jsonc`.
- A minimal SharpFlare Worker without `System.Text.Json` (such as `FrontendWorker` with HTTP routing, Service Bindings, and WebSockets) compiles to ~141 KB uncompressed Wasm.
- A full HTTP Router + source-generated `System.Text.Json` Worker compiles to ~880 KB uncompressed Wasm (~250 KB wasm gzipped / ~292 KB total upload gzipped).
- Pulling in large BCL subsystems or many `JsonSerializerContext` DTOs increases binary size (consider `Utf8JsonReader`/`Utf8JsonWriter` when optimizing for minimal Wasm size).

## 3. Single-threaded Wasm isolate

- Cloudflare Workers executes WebAssembly single-threaded (`wasm32`; no OS threads or `SharedArrayBuffer`).
- Asynchronous `Task` / `async` / `await` concurrency works natively over the V8 event loop.
- Never call `.Result` or `.Wait()` on an incomplete `Task` — it will deadlock the event loop.

## 4. Cloudflare sandbox rules

- **No host filesystem**: `System.IO.File` cannot read host files in production. Use KV, R2, D1, or Durable Object Storage.
- **No raw OS sockets**: `System.Net.Sockets` is unavailable. Use `CfFetch` for HTTP(S), `CfWebSocketPair` for WebSockets, or `CfHyperdrive` for pooled SQL databases.
- **No cross-request I/O handles**: Do not cache a request-scoped `JSObject` (`CfRequest` / `CfResponse`) in a `static` field and read it in a subsequent request.
- **Per-isolate memory**: 128 MB RAM ceiling across all plans.
- **CPU time limits**: 10 ms CPU time per request on Free plan; up to 30 s (configurable to 5 min) on Paid plans.

## 5. WebAssembly `exnref` and SIMD requirement

NetWasm 0.16 emits standardized WebAssembly Exception Handling (`exnref` / `try_table`) and SIMD instructions. Cloudflare's `workerd` runtime supports both natively; use `compatibility_date` `2025-06-01` or newer (e.g. `2026-01-01`).

## 6. Large body streaming

`CfRequest.TextAsync()`, `BytesAsync()`, and `CfR2Object.BytesAsync()` currently buffer payloads across linear memory. For multi-hundred-megabyte pass-through streams, forward the underlying `JSObject` handle directly so bytes stay inside `workerd` without entering Wasm memory.

## 7. Durable Object hibernation

In-memory C# fields on a `[DurableObject]` class live only as long as the isolate stays resident. Always persist durable state in `State.Storage` so hibernation or eviction never loses data.

## 8. NetWasm compiler licensing

While SharpFlare itself is MIT-licensed and compiled `.wasm` output carries no license inheritance, NetWasm's compiler tooling (`NetWasm.Sdk`, `nwc`) is governed by the source-available **NetWasm Community License 1.0** (not an OSI-approved open-source license). Organizations with 250+ employees, USD $10M+ annual revenue, or Government Entities require a commercial license or Sponsors Commercial Grant. See [Licensing](licensing.md) for details.
