---
title: Limitations
description: Known constraints of AOT WebAssembly and Cloudflare Workers (reflection, bundle sizes, single-threading, streaming, and sandbox rules).
---

SharpFlare builds on **NetWasm** (closed-world AOT .NET-to-WebAssembly) and **Cloudflare Workers (`workerd`)**. Understand these constraints before choosing SharpFlare for a workload.

## 1. No dynamic reflection or runtime codegen

NetWasm performs closed-world static analysis and omits runtime member reflection metadata (`GetProperties`, `GetMethods`, `GetFields`, `GetConstructors`):

- `System.Reflection.Emit` and `dynamic` are unsupported (`Expression.Compile()` is supported via NetWasm's managed interpreter for a [documented set of expression nodes](https://github.com/zion-sati/NetWasm/blob/main/docs/expression-trees.md)).
- Reflection-based `JsonSerializer.Serialize(obj)` is unsupported. Always define a compile-time `JsonSerializerContext`:

```csharp
[JsonSerializable(typeof(MyPayload))]
internal partial class AppJsonContext : JsonSerializerContext;

return CfResponse.Json(payload, AppJsonContext.Default.MyPayload);
```

- NuGet packages that rely on dynamic runtime member enumeration (e.g., Newtonsoft.Json, AutoMapper, or upstream reflection-based DI containers) will not compile or run unchanged under `net10.0-netwasm` (for DI, logging, and `IHttpClientFactory`, NetWasm publishes drop-in builds such as `NetWasm.Microsoft.Extensions.DependencyInjection` and `NetWasm.Microsoft.Extensions.Logging`). Prefer reflection-free or source-generated libraries, or switch to `net12.0-wasi` (`#:property TargetFramework=net12.0-wasi` or `<TargetFramework>net12.0-wasi</TargetFramework>`, experimental .NET 12 NativeAOT WASI) when you need full NativeAOT member reflection, `[DynamicallyAccessedMembers]` support, or optional full `libicu` globalization (~1.97 MB raw / 676.3 KB gzipped upload, ~13.9 MB RAM). See [Choosing a Runtime](runtimes.md) for a detailed breakdown (including SQLite & Entity Framework Core).

## 2. Bundle size limits

Cloudflare Workers limits total compressed (gzip) upload size to **3 MB** (Free plan) or **10 MB** (Paid plan).

- Always build with `-c Release` so `wasm-opt -Oz` runs (or `-p:NetWasmOptimization=O3` for speed-oriented NetWasm builds), and keep `"minify": true` in `wrangler.jsonc`.
- A minimal SharpFlare Worker without `System.Text.Json` (such as `FrontendWorker` with HTTP routing, Service Bindings, and WebSockets) compiles to **152.0 KB raw / 54.0 KB gzipped Wasm** (**98.3 KB** total gzipped / **84.9 KB** Brotli-11 upload) on `net10.0-netwasm`, or **865.1 KB raw / 305.4 KB gzipped Wasm** (**314.2 KB** total gzipped / **248.4 KB** Brotli-11 upload) on `net12.0-wasi`.
- A full HTTP Router + source-generated `System.Text.Json` + KV Worker compiles to **813.6 KB raw / 239.8 KB gzipped Wasm** (**290.8 KB** total gzipped / **229.7 KB** Brotli-11 upload at `Oz`, or **391.4 KB** gzipped / **276.8 KB** Brotli-11 at `O3`) on `net10.0-netwasm`, or **1,968.3 KB raw / 667.5 KB gzipped Wasm** (**676.3 KB** total gzipped / **505.1 KB** Brotli-11 upload) on `net12.0-wasi`.
- Pulling in large BCL subsystems or many `JsonSerializerContext` DTOs increases binary size (consider `Utf8JsonReader`/`Utf8JsonWriter` when optimizing for minimal Wasm size).

## 3. Single-threaded Wasm isolate

- Cloudflare Workers executes WebAssembly single-threaded (`wasm32`; no OS threads or `SharedArrayBuffer`).
- Asynchronous `Task` / `async` / `await` concurrency works natively over the V8 event loop.
- Never call `.Result` or `.Wait()` on an incomplete `Task` — it will deadlock the event loop.

## 4. Cloudflare sandbox rules

- **No host filesystem**: `System.IO.File` cannot read host files in production. Use KV, R2, D1, or Durable Object Storage.
- **No POSIX OS sockets (`System.Net.Sockets`)**: Low-level BSD sockets are unavailable in Cloudflare's sandbox. Use `CfSocket` (`cloudflare:sockets`) for outbound TCP/TLS sockets, `CfHyperdrive.ConnectSocketAsync` for accelerated databases, `CfFetch` / `CfFetch.CreateHttpClient()` for HTTP(S), and `CfWebSocketPair` for WebSockets.
- **No cross-request I/O handles**: Do not cache a request-scoped `JSObject` (`CfRequest` / `CfResponse`) in a `static` field and read it in a subsequent request.
- **Per-isolate memory**: 128 MB RAM ceiling across all plans.
- **CPU time limits**: 10 ms CPU time per request on Free plan; up to 30 s (configurable to 5 min) on Paid plans.

## 5. WebAssembly `exnref` and SIMD requirement

NetWasm 0.18 emits standardized WebAssembly Exception Handling (`exnref` / `try_table`) and SIMD instructions. Cloudflare's `workerd` runtime supports both natively; use `compatibility_date` `2025-06-01` or newer (e.g. `2026-01-01`).

## 6. Large body streaming

`CfRequest.TextAsync()`, `BytesAsync()`, and `CfR2Object.BytesAsync()` buffer payloads in linear memory. For multi-hundred-megabyte payloads, use `CfBodyStream` (`request.BodyStream`, `response.BodyStream`, `r2Obj.BodyStream`) with `CfResponse.Stream(...)`, `CfResponse.FromR2Object(...)`, or `bucket.PutAsync(key, stream)` so data stays in `workerd` without entering Wasm memory.

## 7. Durable Object hibernation

In-memory C# fields on a `[DurableObject]` class live only as long as the isolate stays resident. Always persist durable state in `State.Storage` (KV or `State.Storage.Sql`) so hibernation or eviction never loses data.

## 8. Unit testing vs Wasm runtime

While `[Worker]` entrypoints deploy on `net10.0-netwasm`, `SharpFlare` also targets `net10.0` with in-memory fakes in `SharpFlare.Testing` (`TestCfRequest`, `FakeCfEnv`, `FakeCfKvNamespace`, `FakeCfR2Bucket`, `FakeCfD1Database`, `FakeCfQueue`, `FakeCfDurableObjectNamespace`, `FakeCfFetch`, `FakeCfCache`), so your business logic can be unit tested directly on desktop .NET. See [Unit & Integration Testing](testing.md).

## 9. NetWasm compiler licensing

While SharpFlare itself is MIT-licensed and compiled `.wasm` output carries no license inheritance, NetWasm's compiler tooling (`NetWasm.Sdk`, `nwc`) is governed by the source-available **NetWasm Community License 1.0** (not an OSI-approved open-source license). Organizations with 250+ employees, USD $10M+ annual revenue, or Government Entities require a commercial license or Sponsors Commercial Grant before commercial production deployment. See [Licensing](licensing.md) for details.
