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

- **Tiny AOT Wasm binaries** (~140 KB–1.2 MB uncompressed, ~55–290 KB gzipped — over 10× under Cloudflare's 3 MB Free tier limit).
- **Zero-boilerplate MSBuild SDK (`SharpFlare.Sdk`)**: just `<Project Sdk="SharpFlare.Sdk">`.
- **Compile-time Roslyn Source Generator (`SharpFlare.SourceGenerator`)**: decorate classes with `[Worker]` and `[DurableObject]`; SharpFlare generates WebAssembly exports and the Wrangler `shim.mjs` (including ES6 Durable Object class exports!) automatically.
- **Full Cloudflare platform bindings** via `CfEnv` — Vars, Secrets, KV, R2, D1, Queues, Durable Objects (+ Alarms & Hibernatable WebSockets), Service Bindings, Workers AI, Vectorize, Hyperdrive, Cache API, Outbound Fetch, Cron Triggers, Tail Workers, WebSockets, and a raw `JSObject` escape hatch.
- **Native Wrangler workflow**: `wrangler dev`, `wrangler deploy`, `wrangler secret put`, multi-worker service bindings, and `--test-scheduled` work out of the box.

---

## Supported Cloudflare Workers Capabilities

| Capability | SharpFlare (C# / .NET) |
| :--- | :--- |
| HTTP `fetch` handler | `[Worker]` + `FetchAsync` |
| Built-in HTTP Router | `CfRouter` (`:param`, `{param}`, `*wildcard`, middleware) |
| Cron Triggers (`scheduled`) | `[Worker]` + `ScheduledAsync` |
| Queues Producer & Consumer | `env.GetQueue(...)` / `QueueAsync` |
| Durable Objects + Storage + Alarms | `[DurableObject]` + `DurableObjectBase` + `AlarmAsync` |
| Tail Workers | `TailAsync` |
| Vars & Secrets | `env.GetVar` / `env.GetSecret` |
| Workers KV | `env.GetKv(...)` |
| R2 Object Storage | `env.GetBucket(...)` |
| D1 SQL Database | `env.GetD1(...)` |
| Service Bindings | `env.GetService(...)` |
| Workers AI | `env.GetAi(...)` |
| Vectorize | `env.GetVectorize(...)` |
| Hyperdrive | `env.GetHyperdrive(...)` |
| Cache API & Outbound Fetch | `CfCache` / `CfFetch` |
| WebSockets | `CfWebSocketPair` / `CfWebSocket` |
| ExecutionContext (`waitUntil`) | `ctx.WaitUntil(Task)` |
| Custom Build SDK & CLI Templates | `SharpFlare.Sdk` + `dotnet new sharpflare-*` |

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
- `SharpFlare.Templates` — `dotnet new` project templates

### 2. Create a Worker from Templates

```bash
dotnet new install ./src/SharpFlare.Templates/bin/Release/SharpFlare.Templates.0.1.0-preview.1.nupkg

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

## Running Tests

Run the fast xUnit unit test suite (source generator, MSBuild SDK task, JSON helpers, and route matcher):

```bash
dotnet test tests/SharpFlare.Tests/SharpFlare.Tests.csproj -c Release
```

Run the end-to-end integration test suite across all 6 sample architectures live inside Cloudflare's `workerd` runtime via Wrangler (no Cloudflare account required):

```bash
dotnet build SharpFlare.slnx -c Release
node tests/run-integration-tests.mjs
```

---

## Benchmarks (TypeScript vs Rust vs SharpFlare C#)

Measured inside Cloudflare's `workerd` runtime via Wrangler on `darwin-arm64` — see the **[full benchmark report & methodology](https://sebastienros.github.io/SharpFlare/benchmarks/)** on the docs site (raw data in [benchmarks/results.json](benchmarks/results.json)):

| Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (C# Wasm) |
| :--- | ---: | ---: | ---: |
| **Total bundle (gzip)** *(3 MB Free / 10 MB Paid)* | 1.0 KB | 151.2 KB | **292.4 KB** (249.8 KB Wasm) |
| **Cold 1st request (p50)** | 13.5 ms | 20.9 ms | **28.1 ms** |
| **Plaintext** (RPS / handler CPU) | 1,483 req/s · 0.005 ms | 1,575 req/s · 0.012 ms | **1,607 req/s · 0.008 ms** |
| **JSON POST** (RPS / handler CPU) | 1,398 req/s · 0.668 ms | 1,387 req/s · 1.117 ms | **1,468 req/s · 0.653 ms** |
| **CPU Sieve 100k** (RPS / handler CPU) | 327 req/s · 2.273 ms | 1,103 req/s · 0.133 ms | **1,350 req/s · 0.163 ms** (**4.1× TS**) |
| **KV Read** (RPS / handler CPU) | 1,071 req/s · 3.182 ms | 1,012 req/s · 3.508 ms | **993 req/s · 3.114 ms** |

- **4.1× higher throughput & 13.9× lower CPU time** than TypeScript on CPU-bound compute (on par with Rust).
- **Source-generated `System.Text.Json`** matches TypeScript handler CPU (`0.653 ms` vs `0.668 ms`).
- **292.4 KB gzipped** total upload — over **10× below** Cloudflare's 3 MB Free-tier limit (and Workers without `System.Text.Json` compile down to **~141 KB raw Wasm**).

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
- [API Reference](https://sebastienros.github.io/SharpFlare/api/)
- [Benchmarks](https://sebastienros.github.io/SharpFlare/benchmarks/)
- [Limitations](https://sebastienros.github.io/SharpFlare/guide/limitations/)
- [Licensing (MIT + NetWasm Community License 1.0)](https://sebastienros.github.io/SharpFlare/guide/licensing/)

Build or preview the Douze documentation site (including the generated API reference) locally:

```bash
dotnet build src/SharpFlare/SharpFlare.csproj -c Release
mkdir -p docs/_api && cp src/SharpFlare/bin/Release/net10.0-netwasm/SharpFlare.{dll,xml} docs/_api/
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
