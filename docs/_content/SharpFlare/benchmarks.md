---
title: Benchmarks
description: Apples-to-apples benchmarks comparing SharpFlare (NetWasm and .NET 12 NativeAOT WASI), Rust, and TypeScript inside Cloudflare's workerd runtime.
---

To evaluate SharpFlare fairly against Cloudflare's primary runtimes — **TypeScript (V8 JS)** and **Rust (WebAssembly)** — across both of SharpFlare's AOT WebAssembly targets (**`net10.0-netwasm`** and **`net12.0-wasi`**), we built four functionally identical Workers implementing the exact same 4 endpoints, bundled each with Wrangler (`wrangler deploy --dry-run --outdir`), and benchmarked them side-by-side directly on Cloudflare's `workerd` runtime (`workerd serve`, bypassing Wrangler's local dev/inspector proxy).

## What metrics matter on Cloudflare Workers?

Cloudflare's Workers platform documentation emphasizes five operational metrics:

1. **Compressed bundle size (gzip)**: Cloudflare enforces a **3 MB** compressed upload limit on Workers Free and **10 MB** compressed on Workers Paid.
2. **Cold startup latency**: Isolates must initialize within Cloudflare's 1 s startup budget; Wasm instantiation overhead directly impacts cold first-request latency.
3. **Handler CPU time**: Cloudflare bills and enforces limits on **CPU time** (10 ms/request on Free; 30 s–5 min on Paid), not wall-clock I/O wait time.
4. **Warm latency & throughput (p50 / p95 / p99 / RPS)**: Steady-state latency across JS/Wasm boundary marshaling (HTTP, JSON, KV bindings) and CPU-bound compute.
5. **Memory footprint**: Every isolate operates under a **128 MB** RAM limit.

## Test environment & methodology

- **Hardware / OS**: 4-vCPU Intel Xeon Platinum 8581C @ 2.10 GHz Linux (`linux-x64`)
- **Runtime**: Direct Cloudflare `workerd 2026-12-17` (`v8 16.0.141.12`) serving bundles produced by `wrangler 4.176.2` (Node `v22.23.5`) without DevTools Inspector attached
- **Toolchains**:
  - **SharpFlare (`net10.0-netwasm`)**: `NetWasm.Sdk 0.17.1` on `.NET 10.0.405` (`-c Release`, `wasm-opt -Oz`, `"minify": true`)
  - **SharpFlare (`net12.0-wasi`)**: `.NET 12.0.100-alpha.1` NativeAOT (`ilc`) + `wasi-sdk 34.0` (`clang -O2`, stripped, `"minify": true`)
  - **Rust**: `rustc 1.100.0` + `worker-build 0.9.0 --release` (`worker 0.9.0`, `opt-level = "s"`, `lto = true`, `wasm-opt`)
  - **TypeScript**: Bundled by Wrangler `4.176.2` esbuild
- **Workloads** (source in `benchmarks/`):
  - `GET /plaintext` — Minimal HTTP boundary overhead (`"Hello, World!"`), 600 requests @ concurrency 16
  - `POST /json` — Parse JSON payload (string + 100 ints), reverse string, sum ints, return JSON, 600 requests @ concurrency 16
  - `GET /compute?n=100000` — Pure CPU Sieve of Eratosthenes counting and summing all primes up to 100,000, 300 requests @ concurrency 8
  - `GET /kv/bench-key` — Async Workers KV read binding call (`kvNamespace` backed by an in-process `workerd` service), 500 requests @ concurrency 16
  - **Cold start** — 5 fresh `workerd serve --control-fd 3` starts per runtime, measuring first `GET /plaintext` wall-clock time on an untouched isolate
  - **Handler timing** — Measured inside each Worker via `Stopwatch.GetTimestamp()` / `performance.now()` (`server-timing` header)

## Results summary

### Bundle size & startup

| Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (`net10.0-netwasm`) | SharpFlare (`net12.0-wasi`) |
| :--- | ---: | ---: | ---: | ---: |
| **Total bundle (gzip)** *(CF upload limit: 3 MB Free / 10 MB Paid)* | **1.1 KB** | **153.0 KB** | **298.1 KB** | **739.3 KB** |
| Total bundle (uncompressed) | 2.7 KB | 439.9 KB | 1,026.1 KB | 2,029.6 KB |
| Wasm module (raw / gzip) | 0 KB / 0 KB | 401.4 KB / 145.5 KB | 841.8 KB / 247.2 KB | 2,000.6 KB / 730.5 KB |
| JS glue & hosting (raw / gzip) | 2.7 KB / 1.1 KB | 38.5 KB / 7.5 KB | 184.3 KB / 50.9 KB | 29.0 KB / **8.8 KB** |
| **Cold 1st request** (p50 / mean) | **2.4 ms** / 3.0 ms | **6.4 ms** / 6.1 ms | **16.5 ms** / 16.1 ms | **16.7 ms** / 16.6 ms |
| `workerd` process RSS (idle / peak) | 60.8 MB / 111.6 MB | 67.3 MB / 110.5 MB | 80.3 MB / 118.7 MB | 96.3 MB / 132.9 MB |

:::note[About `workerd` RSS numbers]
`ps` reports total RSS of the single `workerd` host process (including V8 runtime overhead and the in-process KV backing service). Compare the **delta** across runtimes: `net10.0-netwasm` adds only **~19.5 MB idle / ~7.1 MB peak** over baseline TypeScript (**~13.0 MB idle / ~8.2 MB peak** over Rust), while `net12.0-wasi` adds **~35.5 MB idle / ~21.3 MB peak** over TypeScript (reflecting its 1 MB stack + 4 MB NativeAOT GC segment and V8 code cache for the 2.00 MB Wasm binary).
:::

### Warm throughput, latency, and handler CPU time

| Workload | Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (`net10.0-netwasm`) | SharpFlare (`net12.0-wasi`) |
| :--- | :--- | ---: | ---: | ---: | ---: |
| **Plaintext** | Throughput | 3,695 req/s | 4,624 req/s | **4,988 req/s** | 3,833 req/s |
| | Latency p50 / p95 / p99 | 3.9 / 9.1 / 16.5 ms | 2.7 / 6.2 / 19.1 ms | **2.2 / 7.5 / 21.1 ms** | 3.2 / 9.9 / 18.5 ms |
| | Handler CPU (mean) | 0.010 ms | 0.010 ms | 0.012 ms | 0.020 ms |
| **JSON POST** | Throughput | 2,410 req/s | 4,222 req/s | **3,092 req/s (1.3× TS)** | **3,815 req/s (1.6× TS)** |
| | Latency p50 / p95 / p99 | 6.3 / 11.1 / 12.1 ms | 3.0 / 7.5 / 9.4 ms | **4.6 / 10.5 / 12.0 ms** | **2.9 / 8.2 / 10.5 ms** |
| | Handler CPU (mean) | 0.150 ms | 0.367 ms | 0.497 ms | **0.393 ms** |
| **CPU Sieve 100k** | Throughput | 1,968 req/s | 2,538 req/s | 1,826 req/s | **2,076 req/s** |
| | Latency p50 / p95 / p99 | 3.7 / 7.3 / 9.4 ms | 2.8 / 4.5 / 6.4 ms | 4.1 / 5.3 / 8.9 ms | **3.7 / 4.9 / 6.5 ms** |
| | Handler CPU (mean) | 0.367 ms | 0.217 ms | **0.343 ms** | **0.317 ms** |
| **KV Read** | Throughput | 6,313 req/s | 4,469 req/s | **4,408 req/s** | **4,448 req/s** |
| | Latency p50 / p95 / p99 | 2.0 / 6.0 / 7.6 ms | 3.0 / 7.2 / 10.7 ms | **3.3 / 5.5 / 6.8 ms** | **3.1 / 6.5 / 7.8 ms** |
| | Handler CPU (mean) | 0.462 ms | 0.666 ms | 0.736 ms | **0.688 ms** |

## Key takeaways

1. **HTTP & JSON API throughput**: Bypassing Wrangler's multi-process dev/inspector proxy reveals `workerd`'s true steady-state throughput. `net10.0-netwasm` leads Plaintext HTTP at **4,988 req/s** (`2.2 ms` p50), while on `POST /json` (source-generated `System.Text.Json` parse + string reversal + array sum + serialize) both SharpFlare targets outperform TypeScript (`2,410 req/s`): `net12.0-wasi` delivers **3,815 req/s** (**1.58× TypeScript**, `0.393 ms` handler CPU, right behind Rust's `4,222 req/s` / `0.367 ms`) and `net10.0-netwasm` delivers **3,092 req/s** (**1.28× TypeScript**, `0.497 ms` handler CPU).
2. **CPU compute & async bindings**: Without V8 DevTools Inspector attached, V8's TurboFan JIT optimizes TypeScript's `Uint8Array` Sieve loop to `0.367 ms` (`1,968 req/s`), while both SharpFlare AOT targets still edge out V8 in handler CPU time — **0.317 ms** (**2,076 req/s**) on `net12.0-wasi` and **0.343 ms** (`1,826 req/s`) on `net10.0-netwasm` — approaching Rust (`0.217 ms` / `2,538 req/s`) with predictable AOT execution and zero JIT warmup variance. On async `KV Read`, all three WebAssembly runtimes perform within **1.4%** of one another (`4,408–4,469 req/s`, `~0.67–0.74 ms` handler CPU).
3. **Bundle size**:
   - **`net10.0-netwasm` (default)**: **298.1 KB gzipped** (`841.8 KB` raw / `247.2 KB` gzipped Wasm + `184.3 KB` raw / `50.9 KB` gzipped minified JS) — **more than 10× below Cloudflare's 3 MB Free-tier limit** and **34× below the 10 MB Paid-tier limit**. Workers without `System.Text.Json` (such as `FrontendWorker`, with HTTP routing, Service Bindings, and WebSockets) compile down to **157.4 KB raw / 55.4 KB gzipped Wasm** (**99.7 KB** total gzipped upload, ~31× below the Free limit) — 2.5× smaller than Rust's 401.4 KB benchmark Wasm binary.
   - **`net12.0-wasi` (.NET 12 NativeAOT WASI)**: **739.3 KB gzipped** (`2,000.6 KB` raw / `730.5 KB` gzipped Wasm + `29.0 KB` raw / **8.8 KB** gzipped JS — **5.8× smaller JS glue** than NetWasm), sitting **4.2× below the 3 MB Free-tier limit** and **14× below the 10 MB Paid-tier limit** while shipping the official `System.Private.CoreLib` and full NativeAOT reflection runtime. Without `System.Text.Json` (`FrontendWorker`), `net12.0-wasi` compiles down to **868.3 KB raw / 322.1 KB gzipped Wasm** (**330.9 KB** total gzipped upload, ~9.3× below the Free limit).
4. **Cold starts**: Cold first requests on an untouched `workerd` isolate complete in **16.5 ms p50** (`16.1 ms` mean) on `net10.0-netwasm` and **16.7 ms p50** (`16.6 ms` mean) on `net12.0-wasi` — adding only ~10 ms over Rust (`6.4 ms` p50 / `6.1 ms` mean) and sitting ~60× below Cloudflare's 1,000 ms startup budget.

See [Choosing a Runtime](guide/runtimes.md) for guidance on picking between `net10.0-netwasm` and `net12.0-wasi`.

## Reproducing the benchmarks

```bash
./scripts/pack.sh
cd benchmarks/rust-worker && worker-build --release && cd ../..
dotnet build benchmarks/csharp-worker/BenchCSharpWorker.csproj -c Release
dotnet build benchmarks/csharp-wasi-worker/BenchCSharpWasiWorker.csproj -c Release
node benchmarks/run-benchmarks.mjs
```

Raw output is written to `benchmarks/results.json`.
