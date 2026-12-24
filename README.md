![SharpFlare](assets/banner.png)

# SharpFlare

[![NuGet](https://img.shields.io/nuget/v/SharpFlare.svg)](https://www.nuget.org/packages/SharpFlare)
[![Feedz preview version](https://img.shields.io/endpoint?url=https%3A%2F%2Ff.feedz.io%2Fsebastienros%2Fsharpflare%2Fshield%2FSharpFlare%2Flatest)](https://feedz.io/org/sebastienros/repository/sharpflare/packages/SharpFlare)
[![MIT License](https://img.shields.io/github/license/sebastienros/SharpFlare)](LICENSE)
[![Build](https://github.com/sebastienros/SharpFlare/actions/workflows/build.yml/badge.svg)](https://github.com/sebastienros/SharpFlare/actions/workflows/build.yml)
[![Docs](https://img.shields.io/badge/docs-GitHub%20Pages-f0521a)](https://sebastienros.github.io/SharpFlare/)

**Build [Cloudflare Workers](https://workers.cloudflare.com/) in C# / .NET — compiled ahead-of-time to standalone WebAssembly.**

SharpFlare compiles your C# Workers ahead-of-time into tiny, standalone WebAssembly modules (no Mono, no CoreCLR, no `dotnet.js`) and emits a zero-config, Wrangler-ready bundle on `dotnet build`.

---

## Why SharpFlare?

- **Tiny AOT Wasm binaries** (152.0–813.6 KB raw `.wasm` / 98.3–290.8 KB total gzipped upload on `net10.0-netwasm`, or 865.1–1,968.3 KB raw `.wasm` / 314.2–676.3 KB total gzipped upload on `net12.0-wasi` — 4.5–31× under Cloudflare's 3 MB Free tier limit, with automatic binary Wasm import tree-shaking for `wasi-filesystem.mjs`).
- **Zero-boilerplate SDK (`SharpFlare.Sdk`) & file-based apps**: just one line at the top of `Worker.cs` (`#:sdk SharpFlare.Sdk@0.2.1`) — **no `.csproj` required** (or `<Project Sdk="SharpFlare.Sdk">` when using a project file). Runs fast `Debug` builds during `wrangler dev` (with `watch_dir` hot-reload) and automatically switches to optimized `Release` (`wasm-opt -Oz`) on `wrangler deploy`.
- **Compile-time Roslyn Source Generator (`SharpFlare.SourceGenerator`)**: decorate classes with `[Worker]` / `[Worker(JsonContext = ...)]` and `[DurableObject]`; SharpFlare generates WebAssembly exports, compile-time `env.Typed()` bindings from `wrangler.jsonc`, diagnostics (`SF0001`–`SF0007`), and the Wrangler `shim.mjs` automatically.
- **Full Cloudflare platform bindings** via `CfEnv` — Vars, Secrets, KV, R2 (range/conditional & streaming), D1 (full 64-bit integer & `decimal` precision), Queues, Durable Objects (+ embedded SQLite `Storage.Sql`, Alarms & Hibernatable WebSockets), Service Bindings, Static Assets, Workers AI (including streaming), Vectorize, Hyperdrive, TCP/TLS `CfSocket` (`cloudflare:sockets`), Cache API, `HttpClient`, Cron Triggers, Tail Workers, WebSockets, and a raw `JSObject` escape hatch.
- **Built-in unit & integration testing (`SharpFlare.Testing`)**: `SharpFlare` multi-targets `net10.0;net10.0-netwasm`, providing in-memory test doubles for every binding so Workers test fast under `dotnet test` in addition to end-to-end `workerd` integration tests.

---

## Supported Cloudflare Workers Capabilities

| Capability | SharpFlare (C# / .NET) |
| :--- | :--- |
| HTTP `fetch` handler | `[Worker]` + `FetchAsync` (+ `[Worker(JsonContext = ...)]`) |
| Built-in HTTP Router | `CfRouter` (`:param`, `{param}`, `*wildcard`, `UseCors`, `CfAuthMiddleware`, `HEAD` fallback, RFC 9110 `Allow`) |
| Cookies, Forms & Streaming | `Request.Cookies` / `WithCookie`, `FormDataAsync()`, `CfBodyStream`, `CfResponse.ServerSentEvents` |
| Cron Triggers (`scheduled`) | `[Worker]` + `ScheduledAsync` |
| Queues Producer & Consumer | `env.GetQueue(...)` / `QueueAsync` |
| Durable Objects + SQLite + Alarms | `[DurableObject]` + `DurableObjectBase` + `State.Storage.Sql` + `AlarmAsync` |
| Tail Workers | `TailAsync` (`CfTailItem.Logs`, `Exceptions`, `Request`) |
| Typed `wrangler.jsonc` Bindings | `env.Typed()` (`CfTypedEnv`, `WranglerBindings`) |
| Vars, Secrets & Static Assets | `env.GetVar` / `env.GetSecret` / `env.GetAssets()` |
| Workers KV | `env.GetKv(...)` |
| R2 Object Storage | `env.GetBucket(...)` (`CfR2GetOptions`, `CfResponse.FromR2Object`) |
| D1 SQL Database | `env.GetD1(...)` |
| Service Bindings | `env.GetService(...)` |
| Workers AI & Vectorize | `env.GetAi(...)` (`RunStreamAsync`) / `env.GetVectorize(...)` |
| Hyperdrive & Edge Sockets | `env.GetHyperdrive(...)` / `CfSocket.ConnectAsync` (`cloudflare:sockets`) |
| Cache API & Outbound `HttpClient` | `CfCache` / `CfFetch` / `CfFetch.CreateHttpClient()` |
| WebSockets | `CfWebSocketPair` / `CfWebSocket` |
| Structured Logging | `CfLogger` (`Trace`..`Critical`, single-line JSON) |
| ExecutionContext (`waitUntil`) | `ctx.WaitUntil(Task)` |
| Unit Testing & Build SDK | `SharpFlare.Testing` (`net10.0`) + `SharpFlare.Sdk` + `dotnet new sharpflare-*` |

---

## Quick Start

### Prerequisites

- [.NET 10 SDK (10.0.3xx+ or .NET 11)](https://dotnet.microsoft.com/download)
- [Node.js 20+](https://nodejs.org/) (for running Cloudflare `wrangler`)

### 1. Build Locally (from this repo)

```bash
dotnet build
```

To pack the three NuGet packages (`SharpFlare`, `SharpFlare.Sdk`, and `SharpFlare.Templates`):

```bash
./scripts/pack.sh
```

This creates three NuGet packages in each project's `bin/Release/` directory:
- `SharpFlare` — core C# runtime library + bundled Roslyn source generator
- `SharpFlare.Sdk` — custom MSBuild SDK for building and bundling Cloudflare Workers
- `SharpFlare.Templates` — `dotnet new` file-based Worker templates

### 2. Create a Worker from Templates

```bash
dotnet new install ./src/SharpFlare.Templates/bin/Release/SharpFlare.Templates.0.2.1-preview.1.nupkg

dotnet new sharpflare-http -n MyApiWorker
# Also available: sharpflare-scheduled, sharpflare-durable, sharpflare-queue
```

Each template scaffolds a **file-based .NET 10 application** with just two files — `Worker.cs` and `wrangler.jsonc` — and **no `.csproj` required**.

### 3. Write Your Worker (`Worker.cs`)

```csharp
#:sdk SharpFlare.Sdk@0.2.1
// Switch to .NET 12 NativeAOT WASI (requires a daily .NET 12 SDK):
// #:property TargetFramework=net12.0-wasi

using System.Text.Json.Serialization;
using SharpFlare;

public sealed record Greeting(string Message, string? Environment);

[JsonSerializable(typeof(Greeting))]
internal partial class AppJsonContext : JsonSerializerContext;

[Worker(JsonContext = typeof(AppJsonContext))]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Get("/", ctx => CfResponse.Json(
            new Greeting("Hello from C# on Cloudflare Workers!", ctx.Env.TryGetVar("ENVIRONMENT"))))
        .Get("/hello/:name", ctx => CfResponse.OkText($"Hello, {ctx.GetRequiredParam("name")}!"));

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
```

Need extra source files? Include them with `#:include Helpers.cs` (`.NET 10.0.300+`). Need a traditional `.csproj` later (for example, to add the Worker to a solution or multi-target `net10.0` for desktop unit tests)? Run `dotnet project convert Worker.cs` at any time.

> **Note for `net12.0-wasi`:** Requires a daily [.NET 12 SDK](https://github.com/dotnet/sdk) and the `dotnet12` daily NuGet feed (`https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet12/nuget/v3/index.json`). `SharpFlare.Sdk` automatically configures NativeAOT WASI reactor linking, 1 MB stack / 4 MB GC segment tuning, and downloads/caches `wasi-sdk` under `~/.wasi-sdk/` if `WASI_SDK_PATH` is not set. For file-based apps targeting `net12.0-wasi`, build with `dotnet publish Worker.cs`.

### 4. Build & Run Locally with Wrangler (`workerd`)

```bash
npx wrangler dev      # fast Debug build + watch_dir on Worker.cs
```

Or deploy directly to Cloudflare (automatically switches to `Release` with `wasm-opt -Oz` / NativeAOT strip):

```bash
npx wrangler deploy
# or: dotnet build Worker.cs -t:WranglerDeploy
```

---

## Choosing a WebAssembly Runtime (`net10.0-netwasm` vs `net12.0-wasi`)

Both targets compile the exact same SharpFlare C# API (`[Worker]`, `[DurableObject]`, `CfRouter`, `CfEnv`, and all bindings) ahead-of-time to standalone WebAssembly — uncomment `#:property TargetFramework=net12.0-wasi` (or switch `<TargetFramework>` in a `.csproj`) anytime to pick the trade-off that fits your Worker:

| Capability | `net10.0-netwasm` (NetWasm `0.18.0-preview.1`, default) | `net12.0-wasi` (.NET 12 NativeAOT WASI) |
| :--- | :--- | :--- |
| **SDK & BCL** | .NET 10 GA + custom trimmed `NetWasm.CoreLib` (compression, crypto, `Guid.CreateVersion7()`, full `System.Data.Common`, `System.Text.Encodings.Web`, `System.Formats.Tar`, `System.Net.ServerSentEvents`, `System.Threading.Tasks.Dataflow`) | Daily .NET 12 SDK + official `dotnet/runtime` `System.Private.CoreLib` |
| **Gzipped / Brotli-11 upload size** | **`Oz`: 98.3–290.8 KB gzip** / 84.9–229.7 KB Brotli-11 (152.0–813.6 KB raw Wasm; >10–31× under 3 MB Free limit); **`O3`: 391.4 KB gzip** / 276.8 KB Brotli-11 | **314.2–676.3 KB gzip** / 248.4–505.1 KB Brotli-11 (865.1–1,968.3 KB raw Wasm + **8.8 KB** gzip JS; ~4.5–9.8× under 3 MB Free limit) |
| **Cold start / JSON & Sieve** | **`Oz`: 25.6 ms p50** · 1,633 req/s JSON · **1,085 req/s** Sieve (`0.670 ms` CPU; **`0.633 ms`** at `O3`) | **34.4 ms p50** · **2,134 req/s** JSON (**1.1× TS**) · **1,103 req/s** Sieve (`0.637 ms` CPU) |
| **Isolate memory** | ~6–8 MB (`Compact` GC default; opt-in `NetWasm` / `NetWasmGen`) | **~13.6–13.9 MB** (1 MB stack + 4 MB GC segment) |
| **Reflection (`System.Reflection`)** | Dynamic member enumeration (`GetProperties`, `GetMethods`, `GetFields`, `GetConstructors`) omitted by design; `Activator.CreateInstance<T>()`, `Enum.*`, constant-arg `typeof(T).GetMethod/GetProperty/GetField`, bounded & assembly custom attributes, and `Validator.TryValidateObject` supported | **Full NativeAOT reflection** (`GetProperties`, `Activator.CreateInstance(Type)`, member attributes, `[DynamicallyAccessedMembers]`) |
| **`Expression.Compile()`** | **Supported** via managed interpreter ([documented node set](https://github.com/zion-sati/NetWasm/blob/main/docs/expression-trees.md)) | **Supported** via full `System.Linq.Expressions` interpreter (`LightCompiler`) |
| **NuGet ecosystem** | Reflection-free packages (`Markdig`, `Parlot`, `FluentValidation`, `Polly` v8, `MessagePack`, `Microsoft.Extensions.Configuration` / `Caching.Memory`) + `NetWasm.Microsoft.Extensions.DI` / `Logging` / `Http` | **Standard NativeAOT NuGet libraries** (unmodified upstream `Microsoft.Extensions.DI/Options/Hosting/Logging`, `[DynamicallyAccessedMembers]` libraries, optional `libicu`) |
| **Static C / C++ `.a` linking** | **C ABI `.a` archives supported** via `[LibraryImport]` ([docs](https://github.com/zion-sati/NetWasm/blob/main/docs/static-native-interop.md)) | **C / C++ `.a` archives supported** via `wasi-sdk` (`<NativeLibrary Include="libfoo.a" />`) |
| **Release AOT build time** | ~10–46 s (`wasm-opt -Oz` / `-O3`) | **~6–15 s** (~1.7 s incremental) |
| **Toolchain license** | NetWasm Community License 1.0 (free < 250 employees & < $10M revenue) | **100% OSI open source** (`MIT` + `Apache-2.0 WITH LLVM-exception`) |

**What about SQLite and Entity Framework Core?**
- **On `net10.0-netwasm`:** NetWasm includes full `System.Data.Common`, an expression-tree interpreter, and C ABI `.a` archive linking via `[LibraryImport]`, so reflection-free ADO.NET wrappers and statically linked C `sqlite3` archives (`Data Source=:memory:`) are possible; however, EF Core and reflection-based ORMs cannot run because NetWasm deliberately omits dynamic runtime member enumeration (`GetProperties`, `GetMethods`, `GetFields`, `GetConstructors`).
- **On `net12.0-wasi`:**
  - **In-memory native C SQLite (`Microsoft.Data.Sqlite`)**: Because `net12.0-wasi` links via `wasi-sdk`, you can statically link a `wasm32-wasip2`-compiled `libe_sqlite3.a` (`<NativeLibrary>` + `<DirectPInvoke Include="e_sqlite3" />`) and run `Microsoft.Data.Sqlite` directly against `Data Source=:memory:` (e.g., querying embedded read-only lookup snapshots or per-request SQL transforms — note that Cloudflare `workerd` has no persistent POSIX disk).
  - **Persistent Cloudflare SQLite (D1 & Durable Objects SQLite)**: Persistent SQLite on Workers lives in Cloudflare's host bindings (`env.GetD1(...)` and `State.Storage.Sql`) rather than C `sqlite3*` file handles. While both runtimes ship `System.Data.Common` (`DbDataSource`, `DbBatch`, `DbConnection`, `DbCommand`, `DbDataReader`), `net12.0-wasi`'s NativeAOT member reflection additionally enables reflection-assisted ADO.NET data mappers and provides the runtime foundation for EF Core as EF Core 12's NativeAOT precompiled-query pipeline matures (EF Core's NativeAOT mode is currently experimental in EF Core 10 and targeted for production readiness in EF Core 12).

See **[Choosing a Runtime](docs/_content/SharpFlare/guide/runtimes.md)** for the complete feature & library compatibility guide.

---

## Samples

All in-repo samples live in `samples/` and run locally in Cloudflare's `workerd` runtime via `npx wrangler dev` *(in-repo samples keep a minimal `.csproj` to import the local source `src/SharpFlare.Sdk` directly inside `SharpFlare.slnx`, whereas `dotnet new sharpflare-*` templates and user projects use file-based `Worker.cs` with `#:sdk SharpFlare.Sdk@...`)*:

| Sample | What It Demonstrates |
| :--- | :--- |
| [samples/HelloWorker](samples/HelloWorker) | HTTP `CfRouter`, `UseCors`, middleware, `:param` & `*wildcard` routes, cookies, multipart `FormDataAsync`, SSE streaming, `[Worker(JsonContext = ...)]`, Secrets (`.dev.vars`), Vars, binary payloads, `ctx.WaitUntil` |
| [samples/ScheduledWorker](samples/ScheduledWorker) | Cron Triggers (`ScheduledAsync`) recording run history in Workers KV + HTTP status endpoint |
| [samples/StorageWorker](samples/StorageWorker) | Full REST CRUD API backed by **Workers KV**, **R2 Object Storage** (zero-copy `FromR2Object` + conditional `304`), and **D1 SQL** (including 64-bit integers) |
| [samples/DurableObjectWorker](samples/DurableObjectWorker) | Stateful `[DurableObject]` Counter with KV storage, embedded SQLite (`State.Storage.Sql`), and scheduled **Alarms** (`AlarmAsync`) |
| [samples/QueueWorker](samples/QueueWorker) | **Cloudflare Queues** Producer (`POST /enqueue`) + Consumer (`QueueAsync` with `Ack()`) |
| [samples/ServiceBindingsWorker](samples/ServiceBindingsWorker) | Multi-worker **Service Bindings** (`FrontendWorker` -> `BackendWorker`) + **WebSocket** echo server |

---

## Running Tests

Run the fast desktop xUnit unit test suite (source generator + `SF0001`–`SF0007` diagnostics, `wrangler.jsonc` typed env generation, MSBuild SDK task, SQL parameter serialization, HTTP router/middleware, and `SharpFlare.Testing` fakes):

```bash
dotnet test tests/SharpFlare.Tests/SharpFlare.Tests.csproj -c Release
```

Run the end-to-end package & template smoke test (`pack`, isolated install, scaffold all 4 templates, build Debug & Release to `.wasm`):

```bash
./scripts/verify-packages.sh
```

Run the end-to-end integration test suite across all 6 sample architectures live inside Cloudflare's `workerd` runtime via Wrangler (no Cloudflare account required):

```bash
dotnet build SharpFlare.slnx -c Release
node tests/run-integration-tests.mjs
```

---

## Benchmarks (TypeScript vs Rust vs SharpFlare C#)

Measured directly on Cloudflare's `workerd` runtime (`2026-12-17`, serving Wrangler `4.177.0` bundles without DevTools Inspector) on `linux-x64` — see the **[full benchmark report & methodology](https://sebastienros.github.io/SharpFlare/benchmarks/)** on the docs site (raw data in [benchmarks/results.json](benchmarks/results.json)):

| Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (`NetWasm Oz`) | SharpFlare (`NetWasm O3`) | SharpFlare (`.NET 12 WASI`) |
| :--- | ---: | ---: | ---: | ---: | ---: |
| **Total bundle (gzip)** *(3 MB Free / 10 MB Paid)* | 1.1 KB | 153.0 KB | **290.8 KB** (239.8 KB Wasm) | **391.4 KB** (340.5 KB Wasm) | **676.3 KB** (8.8 KB JS) |
| **Total bundle (Brotli-11)** | 1.0 KB | 123.0 KB | **229.7 KB** (185.4 KB Wasm) | **276.8 KB** (232.6 KB Wasm) | **505.1 KB** (497.0 KB Wasm) |
| **Cold 1st request (p50)** | 3.2 ms | 9.6 ms | **25.6 ms** | 29.5 ms | 34.4 ms |
| **Plaintext** (RPS / handler CPU) | 2,840 req/s · 0.015 ms | 2,544 req/s · 0.035 ms | **2,450 req/s · 0.035 ms** | 1,615 req/s · 0.042 ms | **2,412 req/s · 0.038 ms** |
| **JSON POST** (RPS / handler CPU) | 1,918 req/s · 0.182 ms | 2,153 req/s · 0.582 ms | 1,633 req/s · 0.827 ms | 1,474 req/s · 0.840 ms | **2,134 req/s · 0.698 ms** (**1.1× TS**) |
| **CPU Sieve 100k** (RPS / handler CPU) | 977 req/s · 0.830 ms | 1,356 req/s · 0.463 ms | **1,085 req/s · 0.670 ms** | **1,085 req/s · 0.633 ms** | **1,103 req/s · 0.637 ms** |
| **KV Read** (RPS / handler CPU) | 3,202 req/s · 0.672 ms | 2,251 req/s · 1.398 ms | **2,388 req/s · 1.136 ms** | **2,529 req/s · 0.982 ms** | **2,687 req/s · 1.140 ms** |

- **Rust-class JSON & KV throughput on `.NET 12` WASI**: `net12.0-wasi` (`.NET 12.0.100-alpha.1.26623.101`) delivers **2,134 req/s** on `POST /json` (matching Rust's `2,153 req/s` within **0.9%** and beating TypeScript's `1,918 req/s` by **1.11×**) and **2,687 req/s** on async `KV Read`.
- **Lower CPU time than V8 JS across all three C# AOT builds**: On 100k Sieve, `NetWasm O3` (`0.633 ms`), `.NET 12 WASI` (`0.637 ms` / `1,103 req/s`), and `NetWasm Oz` (`0.670 ms` / `1,085 req/s`) all beat TypeScript (`0.830 ms` / `977 req/s`) with zero JIT warmup variance, and all three outpace Rust on async `KV Read` (`2,388–2,687 req/s` vs `2,251 req/s`).
- **Compact gzip & Brotli-11 uploads**: **290.8 KB gzip / 229.7 KB Brotli-11** on `NetWasm 0.18.0-preview.1` (`Oz`, >10× below Cloudflare's 3 MB Free limit; **98.3 KB gzip / 152.0 KB raw Wasm** without `System.Text.Json`), **391.4 KB gzip / 276.8 KB Brotli-11** on `NetWasm O3` (only +47.2 KB Wasm under Brotli-11 despite ~2× raw size), and **676.3 KB gzip / 505.1 KB Brotli-11** on `net12.0-wasi` (~4.5× below the 3 MB Free limit; **314.2 KB gzip / 865.1 KB raw Wasm** without `System.Text.Json`, with only **8.8 KB** gzipped JS glue).

Reproduce locally:
```bash
node benchmarks/run-benchmarks.mjs
```

---

## Documentation

Full guides, Cloudflare API references, Worker recipes, benchmarks, limitations, and licensing details live on the documentation website:

**https://sebastienros.github.io/SharpFlare/**

- [Getting Started](https://sebastienros.github.io/SharpFlare/guide/getting-started/)
- [Choosing a Runtime (`net10.0-netwasm` vs `net12.0-wasi`)](https://sebastienros.github.io/SharpFlare/guide/runtimes/)
- [Architecture](https://sebastienros.github.io/SharpFlare/guide/architecture/)
- [Developing Locally](https://sebastienros.github.io/SharpFlare/guide/developing/), [Unit & Integration Testing](https://sebastienros.github.io/SharpFlare/guide/testing/), & [Deploying to Cloudflare](https://sebastienros.github.io/SharpFlare/guide/deploying/)
- [Worker Types (HTTP, Cron, Durable Objects, Queues, Service Bindings, WebSockets, Tail)](https://sebastienros.github.io/SharpFlare/workers/)
- [Cloudflare APIs & Bindings (Env, Secrets, KV, R2, D1, Fetch & HttpClient, Cache, AI, Vectorize, Hyperdrive & Sockets)](https://sebastienros.github.io/SharpFlare/bindings/)
- [API Reference](https://sebastienros.github.io/SharpFlare/api/)
- [Benchmarks](https://sebastienros.github.io/SharpFlare/benchmarks/)
- [Limitations](https://sebastienros.github.io/SharpFlare/guide/limitations/)
- [Licensing (MIT + NetWasm / .NET 12 WASI)](https://sebastienros.github.io/SharpFlare/guide/licensing/)

Build or preview the Douze documentation site (including the generated API reference) locally:

```bash
dotnet build src/SharpFlare/SharpFlare.csproj -c Release -f net10.0
mkdir -p docs/_api && cp src/SharpFlare/bin/Release/net10.0/SharpFlare.{dll,xml} docs/_api/
douze serve -s docs     # http://localhost:8080/SharpFlare/
douze -s docs --plain   # builds docs/_site/SharpFlare
```

---

## Licensing

- **SharpFlare** (`SharpFlare`, `SharpFlare.Sdk`, `SharpFlare.Templates`, samples, docs, and artwork) is licensed under the **[MIT License](LICENSE)**.
- **`.NET 12 NativeAOT WASI` (`net12.0-wasi`)**: uses the official `dotnet/runtime` NativeAOT toolchain and `wasi-sdk`, both of which are **100% OSI-approved open source (MIT / Apache 2.0 with LLVM Exceptions)** with no organization size or revenue restrictions.
- **NetWasm (`net10.0-netwasm`)**: uses a **split license**:
  - **Compiler & build tooling (`NetWasm.Sdk`, `nwc`, `NetWasm.Toolchain`, `NetWasm.HostTools.*`)**: governed by the **[NetWasm Community License 1.0](https://github.com/zion-sati/netwasm)** — a **source-available** license (not an OSI-approved open-source license). It is free for personal/non-commercial use, education, OSI-licensed open-source work, 30-day non-production evaluation, and **Qualifying Organizations** (non-government, **< 250 employees** AND **< USD $10M annual revenue**, including affiliates). Larger organizations, government entities, and commercial offerings bundling/hosting the compiler require a commercial license or [GitHub Sponsors Commercial Grant](https://github.com/sponsors/zion-sati).
  - **Compiled output & runtime libraries**: NetWasm claims **no license inheritance** over compiled `.wasm` modules (you own and license your Workers under terms of your choice), and `NetWasm.CoreLib` / `NetWasm.Hosting` / runtime libraries carry **MIT** / **Apache 2.0** licenses.

See [Licensing](docs/_content/SharpFlare/guide/licensing.md) for the complete breakdown.
