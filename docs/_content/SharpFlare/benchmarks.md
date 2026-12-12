---
title: Benchmarks
description: Apples-to-apples benchmarks comparing SharpFlare (NetWasm and .NET 12 NativeAOT WASI), Rust, and TypeScript inside Cloudflare's workerd runtime.
---

To evaluate SharpFlare fairly against Cloudflare's primary runtimes — **TypeScript (V8 JS)** and **Rust (WebAssembly)** — across both of SharpFlare's AOT WebAssembly targets (**`net10.0-netwasm`** and **`net12.0-wasi`**), we built four functionally identical Workers implementing the exact same 4 endpoints and benchmarked them side-by-side inside Cloudflare's real `workerd` runtime via Wrangler.

## What metrics matter on Cloudflare Workers?

Cloudflare's Workers platform documentation emphasizes five operational metrics:

1. **Compressed bundle size (gzip)**: Cloudflare enforces a **3 MB** compressed upload limit on Workers Free and **10 MB** compressed on Workers Paid.
2. **Cold startup latency**: Isolates must initialize within Cloudflare's 1 s startup budget; Wasm instantiation overhead directly impacts cold first-request latency.
3. **Handler CPU time**: Cloudflare bills and enforces limits on **CPU time** (10 ms/request on Free; 30 s–5 min on Paid), not wall-clock I/O wait time.
4. **Warm latency & throughput (p50 / p95 / p99 / RPS)**: Steady-state latency across JS/Wasm boundary marshaling (HTTP, JSON, KV bindings) and CPU-bound compute.
5. **Memory footprint**: Every isolate operates under a **128 MB** RAM limit.

## Test environment & methodology

- **Hardware / OS**: Apple Silicon macOS (`darwin-arm64`)
- **Runtime**: Cloudflare `workerd` via `wrangler 4.171.0` (Node `v24.4.1`)
- **Toolchains**:
  - **SharpFlare (`net10.0-netwasm`)**: `NetWasm.Sdk 0.16.1` (`-c Release`, `wasm-opt -Oz`)
  - **SharpFlare (`net12.0-wasi`)**: `.NET 12.0.100-alpha.1` NativeAOT (`ilc`) + `wasi-sdk 34.0` (`clang -O2`, stripped)
  - **Rust**: `rustc 1.95.0` + `worker-build --release` (`opt-level = "s"`, `lto = true`, `wasm-opt`)
  - **TypeScript**: Bundled & minified by Wrangler esbuild
- **Workloads** (source in `benchmarks/`):
  - `GET /plaintext` — Minimal HTTP boundary overhead (`"Hello, World!"`), 600 requests @ concurrency 16
  - `POST /json` — Parse JSON payload (string + 100 ints), reverse string, sum ints, return JSON, 600 requests @ concurrency 16
  - `GET /compute?n=100000` — Pure CPU Sieve of Eratosthenes counting and summing all primes up to 100,000, 300 requests @ concurrency 8
  - `GET /kv/bench-key` — Async Workers KV read binding call, 500 requests @ concurrency 16
  - **Cold start** — 5 fresh `workerd` restarts per runtime, measuring first `GET /plaintext` wall-clock time
  - **Handler timing** — Measured inside each Worker via `Stopwatch.GetTimestamp()` / `performance.now()` (`server-timing` header)

## Results summary

### Bundle size & startup

| Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (`net10.0-netwasm`) | SharpFlare (`net12.0-wasi`) |
| :--- | ---: | ---: | ---: | ---: |
| **Total bundle (gzip)** *(CF upload limit: 3 MB Free / 10 MB Paid)* | **1.1 KB** | **151.2 KB** | **305.4 KB** | **730.9 KB** |
| Total bundle (uncompressed) | 2.7 KB | 408.6 KB | 1,041.9 KB | 2,083.9 KB |
| Wasm module (raw / gzip) | 0 KB / 0 KB | 370.5 KB / 143.7 KB | 864.7 KB / 257.3 KB | 2,055.4 KB / 722.3 KB |
| JS glue & hosting (raw / gzip) | 2.7 KB / 1.1 KB | 38.1 KB / 7.5 KB | 177.2 KB / 48.1 KB | 28.4 KB / **8.7 KB** |
| **Cold 1st request** (p50 / mean) | **16.0 ms** / 21.2 ms | **19.8 ms** / 21.5 ms | **25.3 ms** / 23.8 ms | **30.0 ms** / 26.9 ms |
| `workerd` process RSS (idle / peak) | 187.3 MB / 383.0 MB | 195.2 MB / 390.1 MB | 199.0 MB / 401.5 MB | 216.7 MB / 417.3 MB |

:::note[About `workerd` RSS numbers]
`ps` reports total RSS of the entire local `workerd` host process (including Miniflare inspector, KV SQLite store, and V8 runtime overhead). Compare the **delta** across runtimes: `net10.0-netwasm` adds only **~11.7 MB idle / ~18.5 MB peak** over baseline TypeScript (**~3.8–11.4 MB** over Rust), while `net12.0-wasi` adds **~29.4 MB idle / ~34.3 MB peak** over TypeScript (reflecting its 1 MB stack + 4 MB NativeAOT GC segment and V8 code cache for the 2.05 MB Wasm binary).
:::

### Warm throughput, latency, and handler CPU time

| Workload | Metric | TypeScript (V8 JS) | Rust (Wasm) | SharpFlare (`net10.0-netwasm`) | SharpFlare (`net12.0-wasi`) |
| :--- | :--- | ---: | ---: | ---: | ---: |
| **Plaintext** | Throughput | 1,743 req/s | 1,652 req/s | **1,719 req/s** | 1,631 req/s |
| | Latency p50 / p95 / p99 | 9.1 / 11.3 / 14.7 ms | 9.4 / 12.5 / 16.5 ms | **9.1 / 12.0 / 14.3 ms** | 9.7 / 12.4 / 16.0 ms |
| | Handler CPU (mean) | <0.001 ms | 0.003 ms | 0.022 ms | **0.012 ms** |
| **JSON POST** | Throughput | 1,739 req/s | 1,642 req/s | **1,817 req/s** | 1,601 req/s |
| | Latency p50 / p95 / p99 | 9.0 / 11.9 / 13.3 ms | 9.5 / 13.0 / 14.0 ms | **8.4 / 11.3 / 14.4 ms** | 9.8 / 13.4 / 15.0 ms |
| | Handler CPU (mean) | 0.413 ms | 0.970 ms | **0.498 ms** | 1.163 ms |
| **CPU Sieve 100k** | Throughput | 359 req/s | 1,389 req/s | **1,484 req/s (4.1× TS)** | **1,114 req/s (3.1× TS)** |
| | Latency p50 / p95 / p99 | 22.2 / 24.1 / 24.9 ms | 5.5 / 7.2 / 8.4 ms | **5.2 / 7.4 / 7.9 ms** | **7.0 / 9.5 / 12.1 ms** |
| | Handler CPU (mean) | 2.127 ms | 0.143 ms | **0.113 ms (18.8× less CPU)** | **0.177 ms (12.0× less CPU)** |
| **KV Read** | Throughput | 1,393 req/s | 1,148 req/s | **1,235 req/s** | 1,111 req/s |
| | Latency p50 / p95 / p99 | 11.3 / 14.3 / 15.3 ms | 13.6 / 17.1 / 18.5 ms | **12.7 / 15.6 / 16.7 ms** | 14.2 / 16.7 / 17.4 ms |
| | Handler CPU (mean) | 2.496 ms | 3.044 ms | **2.364 ms** | 3.210 ms |

## Key takeaways

1. **CPU-bound edge compute**: Both SharpFlare targets deliver Rust-class CPU speed (`0.143 ms` / `1,389 req/s`). `net10.0-netwasm` executes the 100k Sieve of Eratosthenes in **0.113 ms** (**1,484 req/s** — **4.1× higher throughput** and **18.8× lower CPU time** than TypeScript's `2.127 ms` / `359 req/s`), while `net12.0-wasi` runs it in **0.177 ms** (**1,114 req/s** — **3.1× higher throughput** and **12.0× lower CPU time** than TypeScript). On Cloudflare's CPU-billed pricing model, lower CPU time directly translates to lower cost and higher headroom under the 10 ms Free-tier ceiling.
2. **JSON & KV workloads**: Source-generated `System.Text.Json` on `net10.0-netwasm` (**0.498 ms** / **1,817 req/s**) matches TypeScript (`0.413 ms` / `1,739 req/s`) and outperforms `serde_json` over `wasm-bindgen` (`0.970 ms` / `1,642 req/s`). `net12.0-wasi` clocks **1.163 ms** (`1,601 req/s`) across its C-ABI WASI handle bridge while unlocking full `.NET 12` NativeAOT reflection, expression interpretation, and BCL parity. Async KV reads are I/O-bound (`~2.4–3.2 ms` across all four runtimes).
3. **Bundle size**:
   - **`net10.0-netwasm` (default)**: **305.4 KB gzipped** (`864.7 KB` raw / `257.3 KB` gzipped Wasm + `177.2 KB` raw / `48.1 KB` gzipped minified JS) — nearly **10× below Cloudflare's 3 MB Free-tier limit** and **33× below the 10 MB Paid-tier limit**. Workers without `System.Text.Json` (such as `FrontendWorker`, with HTTP routing, Service Bindings, and WebSockets) compile down to **149.8 KB raw / 53.9 KB gzipped Wasm** (**95.4 KB** total gzipped upload, ~32× below the Free limit) — smaller than Rust's 370.5 KB benchmark binary.
   - **`net12.0-wasi` (.NET 12 NativeAOT WASI)**: **730.9 KB gzipped** (`2,055.4 KB` raw / `722.3 KB` gzipped Wasm + `28.4 KB` raw / **8.7 KB** gzipped JS — **5.5× smaller JS glue** than NetWasm), sitting **4.2× below the 3 MB Free-tier limit** and **14× below the 10 MB Paid-tier limit** while shipping the official `System.Private.CoreLib` and full NativeAOT reflection runtime. Without `System.Text.Json` (`FrontendWorker`), `net12.0-wasi` compiles down to **885.1 KB raw / 319.6 KB gzipped Wasm** (**328.3 KB** total gzipped upload, ~9.4× below the Free limit).
4. **Cold starts**: Cold first requests complete in **25.3 ms p50** (`23.8 ms` mean) on `net10.0-netwasm` and **30.0 ms p50** (`26.9 ms` mean) on `net12.0-wasi` — adding only ~5–10 ms over Rust (`19.8 ms` p50 / `21.5 ms` mean) and sitting well inside Cloudflare's 1,000 ms startup limit.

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
