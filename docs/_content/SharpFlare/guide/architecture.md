---
title: Architecture
description: How SharpFlare compiles C# to WebAssembly, generates Wrangler shims, and runs inside Cloudflare workerd.
---

SharpFlare combines three layers to deliver an idiomatic .NET authoring experience on Cloudflare's V8-based `workerd` edge runtime.

## Compilation pipeline

1. **Roslyn Source Generator (`SharpFlare.SourceGenerator`)**
   Scans your project at compile time for classes marked `[Worker]` (inheriting `WorkerEntrypoint`) and `[DurableObject]` (inheriting `DurableObjectBase`). On `net10.0-netwasm` it emits `[JSExport]` bridge methods; on `net12.0-wasi` it emits `[UnmanagedCallersOnly]` C-ABI exports (`sharpflare_fetch`, `sharpflare_scheduled`, `sharpflare_queue`, `sharpflare_tail`, and per-class `sharpflare_do_*` exports) **only for the handlers you actually override**.

2. **Selectable AOT WebAssembly Compiler (`net10.0-netwasm` or `net12.0-wasi`)**
   - **`net10.0-netwasm` (NetWasm Closed-World AOT)**: Compiles your C# IL + `SharpFlare.dll` + reachable `NetWasm.CoreLib` into an ultra-small standalone `wasm32` module (`wasm-opt -Oz` in `Release`: 152.0–813.6 KB raw / 54.0–239.8 KB gzipped `.wasm`, 98.3–290.8 KB total gzipped upload; or `-O3` for speed-oriented builds).
   - **`net12.0-wasi` (.NET 12 NativeAOT WASI, experimental)**: Uses Microsoft's official NativeAOT `ilc` compiler + `wasi-sdk` (`clang -mexec-model=reactor -Wl,--skip-wit-component`) with 1 MB stack and 4 MB GC segment defaults (~13.9 MB peak isolate memory, 865.1–1,968.3 KB raw / 305.4–667.5 KB gzipped `.wasm`, 314.2–676.3 KB total gzipped upload with 8.8 KB gzipped JS, full NativeAOT reflection and BCL compatibility). `SharpFlare.Sdk` auto-acquires `wasi-sdk` under `~/.wasi-sdk/` when `WASI_SDK_PATH` is unset.

3. **Custom MSBuild SDK (`SharpFlare.Sdk`)**
   After `dotnet build` or `dotnet publish`, `GenerateSharpFlareWorkerTask` emits a self-contained Cloudflare Worker bundle in `build/worker/`:
   - `<AssemblyName>.wasm` — standalone core WebAssembly module
   - `sharpflare-host.mjs` — shared JavaScript bridge mapping host calls to Cloudflare runtime APIs
   - Runtime adapter (`netwasm/*.mjs` + `*.raw-adapter.mjs` for `net10.0-netwasm`, or `sharpflare-wasi-runtime.mjs` WASI Preview 2 + binary handle-table host for `net12.0-wasi`)
   - `shim.mjs` — auto-generated Cloudflare Worker entrypoint with synchronous `new WebAssembly.Instance(module, imports)` instantiation and per-request console flushing (`createConsoleChannel` / `flushConsole()`)

## Multi-targeting (`net10.0`, `net10.0-netwasm`, `net12.0-wasi`)

The `SharpFlare` runtime package targets `net10.0`, `net10.0-netwasm`, and (when packed with a .NET 12+ SDK) `net12.0-wasi`. When referenced from a standard `net10.0` or `net12.0` unit test project (xUnit, NUnit, MSTest), the `SharpFlare.Testing` namespace provides pure managed test doubles backed by an abstract `HostHandle`, letting your Worker and Durable Object classes run natively on desktop .NET without compiling to WebAssembly.

## Why `shim.mjs` is `workerd`-compliant

Cloudflare Workers enforces two strict security rules for WebAssembly:

- **No dynamic compilation**: `WebAssembly.compile(bytes)` and `WebAssembly.instantiate(bytes)` are disallowed at runtime.
- **No top-level I/O**: `fetch()` cannot be called during module evaluation.

SharpFlare's generated `shim.mjs` satisfies both automatically:

```javascript title="Generated build/worker/shim.mjs (simplified)"
import wasmModule from "./MyWorker.wasm";
import * as adapter from "./MyWorker.raw-adapter.mjs";
import interopManifest from "./interop.json";
import runtimeLayout from "./runtime-layout.json";

// Instantiates the pre-compiled WebAssembly.Module synchronously once per isolate
const session = await openRawExportSession({
  module: wasmModule,
  instantiate: ({ module, imports }) => new WebAssembly.Instance(module, imports),
  /* ... */
});

export default {
  async fetch(request, env, ctx) {
    try {
      const s = await getSharpFlareSession();
      return await s.exports.sharpflare_fetch(request, env, ctx);
    } finally {
      flushConsole();
    }
  },
};
```

When Wrangler bundles `shim.mjs`, it recognizes `import wasmModule from "./MyWorker.wasm"` as a `CompiledWasm` module and uploads the pre-compiled `.wasm` alongside the tree-shaken JS bundle.

## Durable Object lifecycle and class exports

Cloudflare requires Durable Objects to be exported as named ES6 classes from the Worker's entrypoint. Because `GenerateSharpFlareWorkerTask` inspects exported functions for `sharpflare_do_create_<ClassName>`, `shim.mjs` emits `export class <ClassName>` wired to `DurableObjectRegistry`.

By default, each Durable Object instance instantiates its own WebAssembly session from the pre-compiled `wasmModule` so its managed memory, timers (`Task.Delay`), event pump, and I/O handles (`CfSocket`, streams, `CfFetch`, `State.Storage`) remain strictly bound to that Durable Object's `workerd` I/O context — even when multiple Durable Objects run concurrent or background work inside the same V8 isolate. Each JS wrapper registers with a `FinalizationRegistry` that invokes `sharpflare_do_release_<ClassName>` and closes the per-object session (`session.close()`) when evicted so managed state, timers, and Wasm linear memory are reclaimed cleanly. Workloads packing many short-lived Durable Objects per isolate without cross-turn I/O or timers can opt into sharing the isolate-level session via `<SharpFlareSharedDurableObjectSession>true</SharpFlareSharedDurableObjectSession>`.
