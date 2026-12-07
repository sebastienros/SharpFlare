---
title: Benchmarks
description: Apples-to-apples benchmarks comparing SharpFlare (C# / NetWasm), Rust (workers-rs 0.9), and TypeScript inside Cloudflare's workerd runtime.
---

To evaluate SharpFlare fairly against Cloudflare's primary runtimes — **TypeScript (V8 JS)** and **Rust (`workers-rs` 0.9)** — we built three functionally identical Workers implementing the exact same 4 endpoints and benchmarked them side-by-side inside Cloudflare's real `workerd` runtime via Wrangler.

## What metrics matter on Cloudflare Workers?

Cloudflare's Workers platform and Rust (`workers-rs`) documentation emphasize five operational metrics:

1. **Compressed bundle size (gzip)**: Cloudflare enforces a **3 MB** compressed upload limit on Workers Free and **10 MB** compressed on Workers Paid.
2. **Cold startup latency**: Isolates must initialize within Cloudflare's 1 s startup budget; Wasm instantiation overhead directly impacts cold first-request latency.
3. **Handler CPU time**: Cloudflare bills and enforces limits on **CPU time** (10 ms/request on Free; 30 s–5 min on Paid), not wall-clock I/O wait time.
4. **Warm latency & throughput (p50 / p95 / p99 / RPS)**: Steady-state latency across JS/Wasm boundary marshaling (HTTP, JSON, KV bindings) and CPU-bound compute.
5. **Memory footprint**: Every isolate operates under a **128 MB** RAM limit.

## Test environment & methodology

- **Hardware / OS**: Apple Silicon macOS (`darwin-arm64`)
- **Runtime**: Cloudflare `workerd` via `wrangler 4.169.1`
- **Toolchains**: `.NET 11.0.100` + `NetWasm.Sdk 0.16.0` (`-c Release`, `wasm-opt -Oz`), `rustc 1.95.0` + `worker 0.9.0` + `worker-build 0.9.0` (`opt-level = "s"`, `lto = true`, `wasm-opt`), TypeScript bundled by Wrangler esbuild
- **Workloads** (source in `benchmarks/`):
  - `GET /plaintext` — Minimal HTTP boundary overhead (`"Hello, World!"`), 600 requests @ concurrency 16
  - `POST /json` — Parse JSON payload (string + 100 ints), reverse string, sum ints, return JSON, 600 requests @ concurrency 16
  - `GET /compute?n=100000` — Pure CPU Sieve of Eratosthenes counting and summing all primes up to 100,000, 300 requests @ concurrency 8
  - `GET /kv/bench-key` — Async Workers KV read binding call, 500 requests @ concurrency 16
  - **Cold start** — 5 fresh `workerd` restarts per runtime, measuring first `GET /plaintext` wall-clock time

## Results summary

### Bundle size & startup

| Metric | TypeScript (V8 JS) | Rust (`workers-rs` 0.9) | SharpFlare (C# / NetWasm) |
| :--- | ---: | ---: | ---: |
| **Total bundle (gzip)** *(CF upload limit: 3 MB Free / 10 MB Paid)* | **2.9 KB** | **161.7 KB** | **616.4 KB** |
| Total bundle (uncompressed) | 7.5 KB | 458.1 KB | 3,057.8 KB |
| Wasm module (raw / gzip) | 0 KB / 0 KB | 370.4 KB / 143.7 KB | 2,144.7 KB / 434.8 KB |
| JS glue & hosting (raw / gzip) | 7.5 KB / 2.9 KB | 87.7 KB / 18.0 KB | 913.1 KB / 181.6 KB |
| **Cold 1st request** (p50 / mean) | **17.6 ms** / 19.7 ms | **17.3 ms** / 21.1 ms | **28.7 ms** / 31.9 ms |
| `workerd` process RSS (idle / peak) | 187.2 MB / 370.9 MB | 195.4 MB / 383.0 MB | 205.8 MB / 395.7 MB |

:::note[About `workerd` RSS numbers]
`ps` reports total RSS of the entire local `workerd` host process (including Miniflare inspector, KV SQLite store, and V8 runtime overhead). Compare the **delta** across runtimes: SharpFlare adds only **~18.6 MB idle / ~24.8 MB peak** over baseline TypeScript, and **~10–13 MB** over Rust.
:::

### Warm throughput, latency, and handler CPU time

| Workload | Metric | TypeScript (V8 JS) | Rust (`workers-rs` 0.9) | SharpFlare (C# / NetWasm) |
| :--- | :--- | ---: | ---: | ---: |
| **Plaintext** | Throughput | 1,508 req/s | 1,645 req/s | **1,468 req/s** |
| | Latency p50 / p95 / p99 | 10.3 / 13.6 / 16.7 ms | 9.6 / 12.7 / 15.9 ms | **10.8 / 14.3 / 16.2 ms** |
| | Handler CPU (mean) | 0.008 ms | 0.008 ms | **0.015 ms** |
| **JSON POST** | Throughput | 1,529 req/s | 1,799 req/s | **1,409 req/s** |
| | Latency p50 / p95 / p99 | 10.5 / 13.7 / 14.6 ms | 8.7 / 11.6 / 12.4 ms | **11.1 / 14.4 / 17.5 ms** |
| | Handler CPU (mean) | 0.610 ms | 0.873 ms | **0.620 ms** |
| **CPU Sieve 100k** | Throughput | 339 req/s | 1,321 req/s | **1,193 req/s (3.5× TS)** |
| | Latency p50 / p95 / p99 | 23.5 / 25.3 / 25.7 ms | 5.9 / 8.0 / 8.6 ms | **6.6 / 8.5 / 9.0 ms** |
| | Handler CPU (mean) | 2.210 ms | 0.150 ms | **0.173 ms (12.8× less CPU than TS)** |
| **KV Read** | Throughput | 1,131 req/s | 1,232 req/s | **1,064 req/s** |
| | Latency p50 / p95 / p99 | 13.8 / 17.7 / 22.9 ms | 12.6 / 16.2 / 20.2 ms | **14.9 / 17.9 / 18.9 ms** |
| | Handler CPU (mean) | 2.940 ms | 2.820 ms | **2.952 ms** |

## Key takeaways

1. **CPU-bound edge compute**: SharpFlare executes the 100k Sieve of Eratosthenes in **0.173 ms** of handler CPU (**1,193 req/s**), delivering **3.5× higher throughput** and **12.8× lower CPU time** than TypeScript (2.210 ms / 339 req/s) — reaching **~90% of Rust's `workers-rs` performance** (0.150 ms / 1,321 req/s). On Cloudflare's CPU-billed pricing model, lower CPU time directly translates to lower cost and higher headroom under the 10 ms Free-tier ceiling.
2. **JSON & KV workloads**: Source-generated `System.Text.Json` in SharpFlare matches TypeScript's handler CPU time (**0.620 ms** vs 0.610 ms) and slightly edges out `serde_json` over `wasm-bindgen` (0.873 ms). Async KV reads are I/O-bound (~2.9 ms across all three runtimes).
3. **Bundle size**: At **616.4 KB gzipped** (434.8 KB Wasm + 181.6 KB JS), SharpFlare is larger than Rust (161.7 KB) and TypeScript (2.9 KB), yet sits nearly **5× below Cloudflare's 3 MB Free-tier limit** and **16× below the 10 MB Paid-tier limit**. Workers that don't pull in `System.Text.Json` (like `FrontendWorker`) are even smaller (~400 KB raw / ~140 KB Wasm gzipped).
4. **Cold starts**: SharpFlare's cold first request adds ~11 ms over TypeScript and Rust (28.7 ms vs ~17.5 ms p50) due to initializing the larger `.wasm` module and NetWasm hosting session — still well inside Cloudflare's 1,000 ms startup limit.

## Reproducing the benchmarks

```bash
./scripts/pack.sh
cd benchmarks/rust-worker && worker-build --release && cd ../..
dotnet build benchmarks/csharp-worker/BenchCSharpWorker.csproj -c Release
node benchmarks/run-benchmarks.mjs
```

Raw output is written to `benchmarks/results.json`.
