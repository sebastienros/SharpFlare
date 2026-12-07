![SharpFlare](assets/banner.png)

# SharpFlare

[![MIT License](https://img.shields.io/github/license/sebastienros/SharpFlare)](LICENSE)
[![Build](https://github.com/sebastienros/SharpFlare/actions/workflows/build.yml/badge.svg)](https://github.com/sebastienros/SharpFlare/actions/workflows/build.yml)
[![Docs](https://img.shields.io/badge/docs-GitHub%20Pages-f0521a)](https://sebastienros.github.io/SharpFlare/)

**Build [Cloudflare Workers](https://workers.cloudflare.com/) in C# / .NET with full [Rust (`workers-rs`)](https://developers.cloudflare.com/workers/languages/rust/) feature parity — powered by [NetWasm](https://www.netwasm.com/).**

SharpFlare compiles your C# Workers ahead-of-time into tiny, standalone WebAssembly modules (no Mono, no CoreCLR, no `dotnet.js`) and emits a zero-config, Wrangler-ready bundle on `dotnet build`.

---

## Why SharpFlare?

- **Tiny AOT Wasm binaries** via [NetWasm](https://www.netwasm.com/) + `wasm-opt -Oz` (~400 KB–2.1 MB uncompressed, ~140–450 KB gzipped — well under Cloudflare's 3 MB Free tier limit).
- **Zero-boilerplate MSBuild SDK (`SharpFlare.Sdk`)**: just `<Project Sdk="SharpFlare.Sdk">`.
- **Compile-time Roslyn Source Generator (`SharpFlare.SourceGenerator`)**: decorate classes with `[Worker]` and `[DurableObject]`; SharpFlare generates NetWasm `[JSExport]` entrypoints and the Wrangler `shim.mjs` (including ES6 Durable Object class exports!) automatically.
- **Full Cloudflare platform bindings** via `CfEnv` — Vars, Secrets, KV, R2, D1, Queues, Durable Objects (+ Alarms & Hibernatable WebSockets), Service Bindings, Workers AI, Vectorize, Hyperdrive, Cache API, Outbound Fetch, Cron Triggers, Tail Workers, WebSockets, and a raw `JSObject` escape hatch.
- **Native Wrangler workflow**: `wrangler dev`, `wrangler deploy`, `wrangler secret put`, multi-worker service bindings, and `--test-scheduled` work out of the box.

---

## Feature Parity with Rust (`workers-rs`)

| Capability | Rust (`workers-rs`) | SharpFlare (C# / NetWasm) |
| :--- | :--- | :--- |
| HTTP `fetch` handler | `#[event(fetch)]` | `[Worker]` + `FetchAsync` |
| Built-in HTTP Router | `Router` | `CfRouter` (`:param`, `{param}`, `*wildcard`, middleware) |
| Cron Triggers (`scheduled`) | `#[event(scheduled)]` | `[Worker]` + `ScheduledAsync` |
| Queues Producer & Consumer | `env.queue(...)` / `#[event(queue)]` | `env.GetQueue(...)` / `QueueAsync` |
| Durable Objects + Storage + Alarms | `#[durable_object]` | `[DurableObject]` + `DurableObjectBase` + `AlarmAsync` |
| Tail Workers | `tail` | `TailAsync` |
| Vars & Secrets | `env.var` / `env.secret` | `env.GetVar` / `env.GetSecret` |
| Workers KV | `env.kv(...)` | `env.GetKv(...)` |
| R2 Object Storage | `env.bucket(...)` | `env.GetBucket(...)` |
| D1 SQL Database | `env.d1(...)` | `env.GetD1(...)` |
| Service Bindings | `env.service(...)` | `env.GetService(...)` |
| Workers AI | `env.ai(...)` | `env.GetAi(...)` |
| Vectorize | `env.vectorize(...)` | `env.GetVectorize(...)` |
| Hyperdrive | `env.hyperdrive(...)` | `env.GetHyperdrive(...)` |
| Cache API & Outbound Fetch | `Cache` / `Fetch` | `CfCache` / `CfFetch` |
| WebSockets | `WebSocketPair` | `CfWebSocketPair` / `CfWebSocket` |
| ExecutionContext (`waitUntil`) | `ctx.wait_until(...)` | `ctx.WaitUntil(Task)` |
| Custom Build SDK & CLI Templates | `worker-build` + `cargo-generate` | `SharpFlare.Sdk` + `dotnet new sharpflare-*` |

---

## Quick Start

### Prerequisites

- [.NET 10 SDK (10.0.3xx+ or .NET 11)](https://dotnet.microsoft.com/download)
- [Node.js 20+](https://nodejs.org/) (for running Cloudflare `wrangler`)

### 1. Build & Pack Locally (from this repo)

```bash
./scripts/pack.sh
```

This creates three NuGet packages in `artifacts/packages/`:
- `SharpFlare` — core C# runtime library + bundled Roslyn source generator
- `SharpFlare.Sdk` — custom MSBuild SDK wrapping `NetWasm.Sdk`
- `SharpFlare.Templates` — `dotnet new` project templates

### 2. Create a Worker from Templates

```bash
dotnet new install ./artifacts/packages/SharpFlare.Templates.0.1.0-preview.1.nupkg

dotnet new sharpflare-http -n MyApiWorker
# Also available: sharpflare-scheduled, sharpflare-durable, sharpflare-queue
```

### 3. Write Your Worker (`Worker.cs`)

```csharp
using System.Text.Json.Serialization;
using SharpFlare;

public sealed record Greeting(string Message, string? Environment);

[JsonSerializable(typeof(Greeting))]
internal partial class AppJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Get("/", ctx => CfResponse.Json(
            new Greeting("Hello from C# on Cloudflare Workers!", ctx.Env.TryGetVar("ENVIRONMENT")),
            AppJsonContext.Default.Greeting))
        .Get("/hello/:name", ctx => CfResponse.OkText($"Hello, {ctx.GetRequiredParam("name")}!"));

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
```

Your entire `.csproj` is just 5 lines:

```xml
<Project Sdk="SharpFlare.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-netwasm</TargetFramework>
  </PropertyGroup>
</Project>
```

### 4. Build & Run Locally with Wrangler (`workerd`)

```bash
dotnet build -c Release
npx wrangler dev
```

Or deploy directly to Cloudflare:

```bash
npx wrangler deploy
# or: dotnet build -t:WranglerDeploy
```

---

## Samples

All samples build with `dotnet build -c Release` and run locally in Cloudflare's `workerd` runtime via `npx wrangler dev`:

| Sample | What It Demonstrates |
| :--- | :--- |
| [samples/HelloWorker](samples/HelloWorker) | HTTP `CfRouter`, middleware, `:param` & `*wildcard` routes, source-gen JSON, Secrets (`.dev.vars`), Vars, binary payloads, `ctx.WaitUntil` |
| [samples/ScheduledWorker](samples/ScheduledWorker) | Cron Triggers (`ScheduledAsync`) recording run history in Workers KV + HTTP status endpoint |
| [samples/StorageWorker](samples/StorageWorker) | Full REST CRUD API backed by **Workers KV**, **R2 Object Storage**, and **D1 SQL** |
| [samples/DurableObjectWorker](samples/DurableObjectWorker) | Stateful `[DurableObject]` Counter with transactional storage and scheduled **Alarms** (`AlarmAsync`) |
| [samples/QueueWorker](samples/QueueWorker) | **Cloudflare Queues** Producer (`POST /enqueue`) + Consumer (`QueueAsync` with `Ack()`) |
| [samples/ServiceBindingsWorker](samples/ServiceBindingsWorker) | Multi-worker **Service Bindings** (`FrontendWorker` -> `BackendWorker`) + **WebSocket** echo server |

---

## Running End-to-End Integration Tests

SharpFlare includes an automated end-to-end test suite that runs all 6 sample architectures live inside Cloudflare's `workerd` runtime via Wrangler (no Cloudflare account required):

```bash
./scripts/pack.sh
dotnet build SharpFlare.slnx -c Release
node tests/run-integration-tests.mjs
```

---

## Benchmarks (TypeScript vs Rust `workers-rs` 0.9 vs SharpFlare C# / NetWasm)

Measured inside Cloudflare's `workerd` runtime via Wrangler on `darwin-arm64` — see the **[full benchmark report & methodology](https://sebastienros.github.io/SharpFlare/benchmarks/)** on the docs site (raw data in [benchmarks/results.json](benchmarks/results.json)):

| Metric | TypeScript (V8 JS) | Rust (`workers-rs` 0.9) | SharpFlare (C# / NetWasm) |
| :--- | ---: | ---: | ---: |
| **Total bundle (gzip)** *(3 MB Free / 10 MB Paid)* | 2.9 KB | 161.7 KB | **616.4 KB** (434.8 KB Wasm) |
| **Cold 1st request (p50)** | 17.6 ms | 17.3 ms | **28.7 ms** |
| **Plaintext** (RPS / handler CPU) | 1,508 req/s · 0.008 ms | 1,645 req/s · 0.008 ms | **1,468 req/s · 0.015 ms** |
| **JSON POST** (RPS / handler CPU) | 1,529 req/s · 0.610 ms | 1,799 req/s · 0.873 ms | **1,409 req/s · 0.620 ms** |
| **CPU Sieve 100k** (RPS / handler CPU) | 339 req/s · 2.210 ms | 1,321 req/s · 0.150 ms | **1,193 req/s · 0.173 ms** (**3.5× TS**) |
| **KV Read** (RPS / handler CPU) | 1,131 req/s · 2.940 ms | 1,232 req/s · 2.820 ms | **1,064 req/s · 2.952 ms** |

- **3.5× higher throughput & 12.8× lower CPU time** than TypeScript on CPU-bound compute (~90% of Rust `workers-rs`).
- **Source-generated `System.Text.Json`** matches TypeScript handler CPU (`0.620 ms` vs `0.610 ms`).
- **616.4 KB gzipped** total upload — nearly **5× below** Cloudflare's 3 MB Free-tier limit.

Reproduce locally:
```bash
node benchmarks/run-benchmarks.mjs
```

---

## Documentation

Full guides, Cloudflare API references, Worker recipes, benchmarks, limitations, and licensing details live on the documentation website:

**https://sebastienros.github.io/SharpFlare/**

- [Getting Started](https://sebastienros.github.io/SharpFlare/guide/getting-started/)
- [Architecture](https://sebastienros.github.io/SharpFlare/guide/architecture/)
- [Developing Locally](https://sebastienros.github.io/SharpFlare/guide/developing/) & [Deploying to Cloudflare](https://sebastienros.github.io/SharpFlare/guide/deploying/)
- [Worker Types (HTTP, Cron, Durable Objects, Queues, Service Bindings, WebSockets, Tail)](https://sebastienros.github.io/SharpFlare/workers/)
- [Cloudflare APIs & Bindings (Env, Secrets, KV, R2, D1, Fetch, Cache, AI, Vectorize, Hyperdrive)](https://sebastienros.github.io/SharpFlare/bindings/)
- [Benchmarks](https://sebastienros.github.io/SharpFlare/benchmarks/)
- [Limitations](https://sebastienros.github.io/SharpFlare/guide/limitations/)
- [Licensing (MIT + NetWasm Community License 1.0)](https://sebastienros.github.io/SharpFlare/guide/licensing/)

Build or preview the Douze documentation site locally:

```bash
douze serve -s docs     # http://localhost:8080/SharpFlare/
douze -s docs --plain   # builds docs/_site/SharpFlare
```

---

## Licensing

- **SharpFlare** (`SharpFlare`, `SharpFlare.Sdk`, `SharpFlare.Templates`, samples, docs, and artwork) is licensed under the **[MIT License](LICENSE)**.
- **NetWasm** (the underlying WebAssembly compiler toolchain restored via `NetWasm.Sdk`) uses a **split license**:
  - **Compiler & build tooling (`NetWasm.Sdk`, `nwc`, `NetWasm.Toolchain`, `NetWasm.HostTools.*`)**: governed by the **[NetWasm Community License 1.0](https://github.com/zion-sati/netwasm)** — a **source-available** license (not an OSI-approved open-source license). It is free for personal/non-commercial use, education, OSI-licensed open-source work, 30-day non-production evaluation, and **Qualifying Organizations** (non-government, **< 250 employees** AND **< USD $10M annual revenue**, including affiliates). Larger organizations, government entities, and commercial offerings bundling/hosting the compiler require a commercial license or [GitHub Sponsors Commercial Grant](https://github.com/sponsors/zion-sati).
  - **Compiled output & runtime libraries**: NetWasm claims **no license inheritance** over compiled `.wasm` modules (you own and license your Workers under terms of your choice), and `NetWasm.CoreLib` / `NetWasm.Hosting` / runtime libraries carry **MIT** / **Apache 2.0** licenses.

See [Licensing](docs/_content/SharpFlare/guide/licensing.md) for the complete breakdown.
