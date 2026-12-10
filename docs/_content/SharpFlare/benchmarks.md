---
title: Benchmarks
description: Apples-to-apples benchmarks comparing SharpFlare (C#), Rust, and TypeScript inside Cloudflare's workerd runtime.
---

To evaluate SharpFlare fairly against Cloudflare's primary runtimes — **TypeScript (V8 JS)** and **Rust (WebAssembly)** — we built three functionally identical Workers implementing the exact same 4 endpoints and benchmarked them side-by-side inside Cloudflare's real `workerd` runtime via Wrangler.

## What metrics matter on Cloudflare Workers?

Cloudflare's Workers platform documentation emphasizes five operational metrics:

1. **Compressed bundle size (gzip)**: Cloudflare enforces a **3 MB** compressed upload limit on Workers Free and **10 MB** compressed on Workers Paid.
2. **Cold startup latency**: Isolates must initialize within Cloudflare's 1 s startup budget; Wasm instantiation overhead directly impacts cold first-request latency.
3. **Handler CPU time**: Cloudflare bills and enforces limits on **CPU time** (10 ms/request on Free; 30 s–5 min on Paid), not wall-clock I/O wait time.
4. **Warm latency & throughput (p50 / p95 / p99 / RPS)**: Steady-state latency across JS/Wasm boundary marshaling (HTTP, JSON, KV bindings) and CPU-bound compute.
5. **Memory footprint**: Every isolate operates under a **128 MB** RAM limit.

## Test environment & methodology

- **Hardware / OS**: Apple Silicon macOS (`darwin-arm64`)
- **Runtime**: Cloudflare `workerd` via `wrangler 4.169.1`
- **Toolchains**: `.NET 11.0.100` + `SharpFlare.Sdk` (`-c Release`, `wasm-opt -Oz`), `rustc 1.95.0` (`opt-level = "s"`, `lto = true`, `wasm-opt`), TypeScript bundled by Wrangler esbuild
- **Workloads** (source in `benchmarks/`):
  - `GET /plaintext` — Minimal HTTP boundary overhead (`"Hello, World!"`), 600 requests @ concurrency 16
  - `POST /json` — Parse JSON payload (string + 100 ints), reverse string, sum ints, return JSON, 600 requests @ concurrency 16
  - `GET /compute?n=100000` — Pure CPU Sieve of Eratosthenes counting and summing all primes up to 100,000, 300 requests @ concurrency 8
  - `GET /kv/bench-key` — Async Workers KV read binding call, 500 requests @ concurrency 16
  - **Cold start** — 5 fresh `workerd` restarts per runtime, measuring first `GET /plaintext` wall-clock time
  - **Handler timing** — Measured inside each Worker via `performance.now()` (or `Stopwatch` / `Date.now()` where monotonic sub-ms timers apply) and Wrangler trace timings

## Results summary

### Bundle size & startup

| Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (C# Wasm) |
| :--- | ---: | ---: | ---: |
| **Total bundle (gzip)** *(CF upload limit: 3 MB Free / 10 MB Paid)* | **1.0 KB** | **151.2 KB** | **292.4 KB** |
| Total bundle (uncompressed) | 2.6 KB | 408.6 KB | 1,037.5 KB |
| Wasm module (raw / gzip) | 0 KB / 0 KB | 370.4 KB / 143.7 KB | 878.9 KB / 249.8 KB |
| JS glue & hosting (raw / gzip) | 2.6 KB / 1.0 KB | 38.1 KB / 7.5 KB | 158.6 KB / 42.6 KB |
| **Cold 1st request** (p50 / mean) | **13.5 ms** / 19.0 ms | **20.9 ms** / 22.1 ms | **28.1 ms** / 28.0 ms |
| `workerd` process RSS (idle / peak) | 186.8 MB / 370.3 MB | 195.2 MB / 386.5 MB | 198.7 MB / 394.9 MB |

:::note[About `workerd` RSS numbers]
`ps` reports total RSS of the entire local `workerd` host process (including Miniflare inspector, KV SQLite store, and V8 runtime overhead). Compare the **delta** across runtimes: SharpFlare adds only **~11.9 MB idle / ~24.6 MB peak** over baseline TypeScript, and **~3.5–8.4 MB** over Rust.
:::

### Warm throughput, latency, and handler CPU time

| Workload | Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (C# Wasm) |
| :--- | :--- | ---: | ---: | ---: |
| **Plaintext** | Throughput | 1,483 req/s | 1,575 req/s | **1,607 req/s** |
| | Latency p50 / p95 / p99 | 10.6 / 13.7 / 16.8 ms | 10.0 / 14.1 / 17.3 ms | **9.6 / 15.0 / 17.1 ms** |
| | Handler CPU (mean) | 0.005 ms | 0.012 ms | **0.008 ms** |
| **JSON POST** | Throughput | 1,398 req/s | 1,387 req/s | **1,468 req/s** |
| | Latency p50 / p95 / p99 | 11.3 / 14.5 / 15.4 ms | 11.3 / 15.1 / 16.8 ms | **10.6 / 14.1 / 16.0 ms** |
| | Handler CPU (mean) | 0.668 ms | 1.117 ms | **0.653 ms** |
| **CPU Sieve 100k** | Throughput | 327 req/s | 1,103 req/s | **1,350 req/s (4.1× TS)** |
| | Latency p50 / p95 / p99 | 24.2 / 27.1 / 29.3 ms | 6.8 / 9.9 / 11.7 ms | **5.7 / 8.5 / 9.6 ms** |
| | Handler CPU (mean) | 2.273 ms | 0.133 ms | **0.163 ms (13.9× less CPU than TS)** |
| **KV Read** | Throughput | 1,071 req/s | 1,012 req/s | **993 req/s** |
| | Latency p50 / p95 / p99 | 14.7 / 17.9 / 18.6 ms | 15.5 / 18.5 / 20.4 ms | **15.9 / 19.0 / 21.2 ms** |
| | Handler CPU (mean) | 3.182 ms | 3.508 ms | **3.114 ms** |

## Key takeaways

1. **CPU-bound edge compute**: SharpFlare executes the 100k Sieve of Eratosthenes in **0.163 ms** of handler CPU (**1,350 req/s**), delivering **4.1× higher throughput** and **13.9× lower CPU time** than TypeScript (2.273 ms / 327 req/s) — matching Rust-class performance (0.133 ms / 1,103 req/s). On Cloudflare's CPU-billed pricing model, lower CPU time directly translates to lower cost and higher headroom under the 10 ms Free-tier ceiling.
2. **JSON & KV workloads**: Source-generated `System.Text.Json` in SharpFlare matches TypeScript's handler CPU time (**0.653 ms** vs 0.668 ms) and outperforms `serde_json` over `wasm-bindgen` (1.117 ms). Async KV reads are I/O-bound (~3.1 ms across all three runtimes).
3. **Bundle size**: At **292.4 KB gzipped** (249.8 KB Wasm + 42.6 KB minified JS), SharpFlare sits over **10× below Cloudflare's 3 MB Free-tier limit** and **34× below the 10 MB Paid-tier limit**. Workers that don't pull in `System.Text.Json` (such as `FrontendWorker`, with HTTP routing, Service Bindings, and WebSockets) compile down to just **141 KB uncompressed Wasm** — smaller than Rust's 370 KB benchmark binary.
4. **Cold starts**: SharpFlare's cold first request adds ~7 ms over Rust (28.1 ms vs 20.9 ms p50; 28.0 ms vs 22.1 ms mean) due to initializing the Wasm module and JS hosting session — well inside Cloudflare's 1,000 ms startup limit.

## Reproducing the benchmarks

```bash
./scripts/pack.sh
cd benchmarks/rust-worker && worker-build --release && cd ../..
dotnet build benchmarks/csharp-worker/BenchCSharpWorker.csproj -c Release
dotnet build benchmarks/csharp-wasi-worker/BenchCSharpWasiWorker.csproj -c Release
node benchmarks/run-benchmarks.mjs
```

Raw output is written to `benchmarks/results.json`.
