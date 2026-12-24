---
title: Benchmarks
description: Apples-to-apples benchmarks comparing SharpFlare (NetWasm and .NET 12 NativeAOT WASI), Rust, and TypeScript inside Cloudflare's workerd runtime.
---

To evaluate SharpFlare fairly against Cloudflare's primary runtimes — **TypeScript (V8 JS)** and **Rust (WebAssembly)** — across both of SharpFlare's AOT WebAssembly targets (**`net10.0-netwasm`** at both default `Oz` and speed-optimized `O3`, and **`net12.0-wasi`**), we built functionally identical Workers implementing the exact same 4 endpoints, bundled each with Wrangler (`wrangler deploy --dry-run --outdir`), and benchmarked them side-by-side directly on Cloudflare's `workerd` runtime (`workerd serve`, bypassing Wrangler's local dev/inspector proxy).

## What metrics matter on Cloudflare Workers?

Cloudflare's Workers platform documentation emphasizes five operational metrics:

1. **Compressed bundle size (gzip & Brotli-11)**: Cloudflare enforces a **3 MB** compressed (gzip) upload limit on Workers Free and **10 MB** compressed on Workers Paid. We also report **Brotli quality 11 (`brotli11`)** alongside gzip to compare Wasm compressibility across AOT toolchains.
2. **Cold startup latency**: Isolates must initialize within Cloudflare's 1 s startup budget; Wasm instantiation overhead directly impacts cold first-request latency.
3. **Handler CPU time**: Cloudflare bills and enforces limits on **CPU time** (10 ms/request on Free; 30 s–5 min on Paid), not wall-clock I/O wait time.
4. **Warm latency & throughput (p50 / p95 / p99 / RPS)**: Steady-state latency across JS/Wasm boundary marshaling (HTTP, JSON, KV bindings) and CPU-bound compute.
5. **Memory footprint**: Every isolate operates under a **128 MB** RAM limit.

## Test environment & methodology

- **Hardware / OS**: 4-vCPU Intel Xeon @ 2.30 GHz Linux (`linux-x64`)
- **Runtime**: Direct Cloudflare `workerd 2026-12-17` (`v8 16.0.141.12`) serving bundles produced by `wrangler 4.177.0` (Node `v22.23.5`) without DevTools Inspector attached
- **Toolchains**:
  - **SharpFlare (`net10.0-netwasm`, `Oz` default & `O3`)**: `NetWasm.Sdk 0.18.0-preview.1` (`-c Release`, Binaryen `wasm-opt -Oz` default and `-p:NetWasmOptimization=O3`, `"minify": true`)
  - **SharpFlare (`net12.0-wasi`)**: `.NET 12.0.100-alpha.1.26623.101` NativeAOT (`ilc -O`, stripped & `--compress-relocations`) + `wasi-sdk 34.0`, `"minify": true`
  - **Rust**: `rustc 1.100.0` + `worker-build 0.9.0 --release` (`worker 0.9.0`, `opt-level = "s"`, `lto = true`, `wasm-opt`)
  - **TypeScript**: Bundled by Wrangler `4.177.0` esbuild
- **Workloads** (source in `benchmarks/`):
  - `GET /plaintext` — Minimal HTTP boundary overhead (`"Hello, World!"`), 600 requests @ concurrency 16
  - `POST /json` — Parse JSON payload (string + 100 ints), reverse string, sum ints, return JSON, 600 requests @ concurrency 16
  - `GET /compute?n=100000` — Pure CPU Sieve of Eratosthenes counting and summing all primes up to 100,000, 300 requests @ concurrency 8 (80 warmup requests)
  - `GET /kv/bench-key` — Async Workers KV read binding call (`kvNamespace` backed by an in-process `workerd` service), 500 requests @ concurrency 16
  - **Cold start** — 5 fresh `workerd serve --control-fd 3` starts per runtime, measuring first `GET /plaintext` wall-clock time on an untouched isolate
  - **Handler timing** — Measured inside each Worker via `Stopwatch.GetTimestamp()` / `performance.now()` (`server-timing` header)

## Results summary

### Bundle size & startup

| Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (`net10.0-netwasm`, `Oz`) | SharpFlare (`net10.0-netwasm`, `O3`) | SharpFlare (`net12.0-wasi`) |
| :--- | ---: | ---: | ---: | ---: | ---: |
| **Total bundle (gzip)** *(CF limit: 3 MB Free / 10 MB Paid)* | **1.1 KB** | **153.0 KB** | **290.8 KB** | **391.4 KB** | **676.3 KB** |
| **Total bundle (Brotli-11)** | **1.0 KB** | **123.0 KB** | **229.7 KB** | **276.8 KB** | **505.1 KB** |
| Total bundle (uncompressed) | 2.7 KB | 439.9 KB | 997.9 KB | 1,778.0 KB | 1,997.3 KB |
| Wasm module (raw / gzip / brotli11) | 0 / 0 / 0 KB | 401.4 / 145.5 / 116.4 KB | **813.6 / 239.8 / 185.4 KB** | 1,593.6 / 340.5 / **232.6 KB** | 1,968.3 / 667.5 / 497.0 KB |
| JS glue & hosting (raw / gzip / brotli11) | 2.7 / 1.1 / 1.0 KB | 38.5 / 7.5 / 6.6 KB | 184.4 / 50.9 / 44.3 KB | 184.4 / 50.9 / 44.2 KB | 29.0 / **8.8 KB** / **8.0 KB** |
| **Cold 1st request** (p50 / mean) | **3.2 ms** / 3.4 ms | **9.6 ms** / 10.1 ms | **25.6 ms** / 26.9 ms | 29.5 ms / 30.5 ms | 34.4 ms / 33.2 ms |
| `workerd` process RSS (idle / peak) | 60.4 MB / 112.7 MB | 67.1 MB / 111.4 MB | 80.3 MB / 119.4 MB | 84.7 MB / 124.1 MB | 94.5 MB / 133.1 MB |

:::note[About `workerd` RSS numbers]
`ps` reports total RSS of the single `workerd` host process (including V8 runtime overhead and the in-process KV backing service). Compare the **delta** across runtimes: `net10.0-netwasm` (`Oz`) adds only **~19.9 MB idle / ~6.7 MB peak** over baseline TypeScript (**~13.2 MB idle / ~8.0 MB peak** over Rust), `net10.0-netwasm` (`O3`) adds **~24.3 MB idle / ~11.4 MB peak**, and `net12.0-wasi` adds **~34.1 MB idle / ~20.4 MB peak** over TypeScript (reflecting its 1 MB stack + 4 MB NativeAOT GC segment and V8 code cache for the 1.97 MB Wasm binary).
:::

### Warm throughput, latency, and handler CPU time

| Workload | Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (`net10.0-netwasm`, `Oz`) | SharpFlare (`net10.0-netwasm`, `O3`) | SharpFlare (`net12.0-wasi`) |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: |
| **Plaintext** | Throughput | 2,840 req/s | 2,544 req/s | **2,450 req/s** | 1,615 req/s | **2,412 req/s** |
| | Latency p50 / p95 / p99 | 4.7 / 11.7 / 17.3 ms | 4.8 / 13.2 / 17.6 ms | 5.5 / 10.0 / 26.1 ms | 9.0 / 16.1 / 29.7 ms | 5.9 / 11.0 / 21.3 ms |
| | Handler CPU (mean) | 0.015 ms | 0.035 ms | **0.035 ms** | 0.042 ms | **0.038 ms** |
| **JSON POST** | Throughput | 1,918 req/s | **2,153 req/s** | 1,633 req/s | 1,474 req/s | **2,134 req/s (1.1× TS)** |
| | Latency p50 / p95 / p99 | 7.4 / 13.8 / 16.1 ms | 6.2 / 14.1 / 15.2 ms | 8.7 / 19.3 / 25.6 ms | 9.7 / 21.5 / 23.6 ms | **6.1 / 14.1 / 15.2 ms** |
| | Handler CPU (mean) | 0.182 ms | 0.582 ms | 0.827 ms | 0.840 ms | **0.698 ms** |
| **CPU Sieve 100k** | Throughput | 977 req/s | **1,356 req/s** | **1,085 req/s** | **1,085 req/s** | **1,103 req/s** |
| | Latency p50 / p95 / p99 | 7.9 / 10.4 / 12.5 ms | 5.5 / 8.8 / 10.3 ms | 6.8 / 11.8 / 14.4 ms | 6.7 / 11.0 / 12.7 ms | **6.8 / 9.9 / 10.5 ms** |
| | Handler CPU (mean) | 0.830 ms | 0.463 ms | 0.670 ms | **0.633 ms** | **0.637 ms** |
| **KV Read** | Throughput | **3,202 req/s** | 2,251 req/s | 2,388 req/s | **2,529 req/s** | **2,687 req/s** |
| | Latency p50 / p95 / p99 | 4.2 / 9.2 / 11.8 ms | 5.7 / 16.7 / 22.2 ms | 6.2 / 10.7 / 12.3 ms | 5.9 / 9.6 / 10.2 ms | **5.2 / 11.4 / 12.6 ms** |
| | Handler CPU (mean) | 0.672 ms | 1.398 ms | 1.136 ms | **0.982 ms** | 1.140 ms |

## Key takeaways

1. **Bundle size & Brotli-11 compressibility**:
   - **`net10.0-netwasm` (`Oz`, default)**: **290.8 KB gzipped / 229.7 KB Brotli-11** (`813.6 KB` raw / `239.8 KB` gzip / `185.4 KB` Brotli-11 Wasm + `184.4 KB` raw / `50.9 KB` gzip minified JS) — **more than 10× below Cloudflare's 3 MB Free-tier limit** and **35× below the 10 MB Paid-tier limit**. Workers without `System.Text.Json` (such as `FrontendWorker`, with HTTP routing, Service Bindings, and WebSockets) compile down to **152.0 KB raw / 54.0 KB gzip / 46.2 KB Brotli-11 Wasm** (**98.3 KB** total gzipped upload, ~31× below the Free limit) — 2.6× smaller than Rust's 401.4 KB benchmark Wasm binary.
   - **`net10.0-netwasm` (`O3`)**: Switching to `-p:NetWasmOptimization=O3` nearly doubles raw `.wasm` (`1,593.6 KB` vs `813.6 KB`), yet compresses dramatically — adding only **47.2 KB under Brotli-11** (`232.6 KB` vs `185.4 KB` Wasm, **2.1× smaller than `.NET 12` WASI's `497.0 KB`**) and `100.7 KB` under gzip (`391.4 KB` total gzip, ~7.8× under the Free limit). On HTTP-heavy workloads, default `Oz` remains faster on Plaintext, JSON POST, and cold starts due to smaller code footprint, while `O3` trims CPU Sieve (`0.633 ms`) and KV Read (`0.982 ms`) handler CPU time.
   - **`net12.0-wasi` (.NET 12 NativeAOT WASI)**: Daily `.NET 12` builds (`12.0.100-alpha.1.26623.101`) bring the 4-endpoint JSON/KV bundle below 2 MB raw — **676.3 KB gzipped / 505.1 KB Brotli-11** (`1,968.3 KB` raw / `667.5 KB` gzip / `497.0 KB` Brotli-11 Wasm + `29.0 KB` raw / **8.8 KB** gzip JS — **5.8× smaller JS glue** than NetWasm), sitting **4.5× below the 3 MB Free-tier limit** and **15× below the 10 MB Paid-tier limit** while shipping the official `System.Private.CoreLib` and full NativeAOT reflection runtime. Without `System.Text.Json` (`FrontendWorker`), `net12.0-wasi` compiles down to **865.1 KB raw / 305.4 KB gzip / 240.4 KB Brotli-11 Wasm** (**314.2 KB** total gzipped upload, ~9.8× below the Free limit).
2. **CPU compute & async bindings**: On `GET /compute?n=100000` (Sieve of Eratosthenes), all three SharpFlare AOT builds beat TypeScript (`977 req/s`, `0.830 ms` handler CPU) — delivering **1,103 req/s / 0.637 ms** on `net12.0-wasi`, **1,085 req/s / 0.633 ms** on `net10.0-netwasm` (`O3`), and **1,085 req/s / 0.670 ms** on `net10.0-netwasm` (`Oz`) with predictable AOT execution and zero JIT warmup variance. On async `KV Read`, all three SharpFlare builds (`2,388–2,687 req/s`, `0.982–1.140 ms` CPU) outpace Rust (`2,251 req/s`, `1.398 ms` CPU).
3. **HTTP & JSON API throughput**: On `POST /json` (source-generated `System.Text.Json` parse + string reversal + array sum + serialize), `net12.0-wasi` delivers **2,134 req/s** (`6.1 ms` p50, `0.698 ms` handler CPU) — matching Rust (`2,153 req/s`, `6.2 ms` p50) within **0.9%** and outperforming TypeScript (`1,918 req/s`, `7.4 ms` p50) by **1.11×**. On `GET /plaintext`, `net10.0-netwasm` (`Oz`) (`2,450 req/s`, `0.035 ms` CPU) and `net12.0-wasi` (`2,412 req/s`, `0.038 ms` CPU) closely track Rust (`2,544 req/s`, `0.035 ms` CPU).
4. **Cold starts**: Cold first requests on an untouched `workerd` isolate complete in **25.6 ms p50** (`26.9 ms` mean) on `net10.0-netwasm` (`Oz`), **29.5 ms p50** (`30.5 ms` mean) on `net10.0-netwasm` (`O3`), and **34.4 ms p50** (`33.2 ms` mean) on `net12.0-wasi` — sitting **~30–40× below** Cloudflare's 1,000 ms startup budget.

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
