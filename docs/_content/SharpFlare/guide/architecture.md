---
title: Architecture
description: How SharpFlare compiles C# to WebAssembly, generates Wrangler shims, and runs inside Cloudflare workerd.
---

SharpFlare combines three layers to deliver an idiomatic .NET authoring experience on Cloudflare's V8-based `workerd` edge runtime.

## Compilation pipeline

1. **Roslyn Source Generator (`SharpFlare.SourceGenerator`)**
   Scans your project at compile time for classes marked `[Worker]` (inheriting `WorkerEntrypoint`) and `[DurableObject]` (inheriting `DurableObjectBase`). It emits `[JSExport]` bridge methods (`sharpflare_fetch`, `sharpflare_scheduled`, `sharpflare_queue`, `sharpflare_tail`, and per-class `sharpflare_do_*` exports) **only for the handlers you actually override**.

2. **NetWasm Closed-World AOT Compiler (`NetWasm.Sdk`)**
   Compiles your C# IL + `SharpFlare.dll` + reachable `NetWasm.CoreLib` into a single standalone `wasm32` module with a precise linear-memory garbage collector (no Mono, no CoreCLR, no `dotnet.js`). In `Release` builds, `wasm-opt -Oz` strips unreachable code and compacts the module.

3. **Custom MSBuild SDK (`SharpFlare.Sdk`)**
   After `dotnet build` or `dotnet publish`, `GenerateSharpFlareWorkerTask` reads NetWasm's `interop.json` and inspects the compiled `.wasm` binary import section:
   - `<AssemblyName>.wasm` — WebAssembly module (`wasm-opt -Oz` in `Release`)
   - `<AssemblyName>.raw-adapter.mjs` — WASI 0.3 canonical ABI adapter
   - `interop.json` & `runtime-layout.json` — NetWasm interop manifests
   - `netwasm/*.mjs` — portable edge NetWasm hosting modules (`Node.js` / local launcher modules excluded automatically; `wasi-filesystem.mjs` is only imported by `shim.mjs` when the `.wasm` binary actually imports `wasi:filesystem/*`)
   - `sharpflare-host.mjs` — JavaScript bridge mapping `[JSImport(..., "sharpflare.host")]` calls to Cloudflare runtime APIs
   - `shim.mjs` — auto-generated Cloudflare Worker entrypoint with synchronous `new WebAssembly.Instance(module, imports)` instantiation and per-request console flushing (`createConsoleChannel` / `flushConsole()`)

## Desktop unit-testing multi-targeting

The `SharpFlare` runtime package targets both `net10.0-netwasm` and `net10.0`. When referenced from a standard `net10.0` unit test project (xUnit, NUnit, MSTest), the `SharpFlare.Testing` namespace provides pure managed test doubles backed by an abstract `HostHandle`, letting your Worker and Durable Object classes run natively on desktop .NET without compiling to WebAssembly.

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

Cloudflare requires Durable Objects to be exported as named ES6 classes from the Worker's entrypoint. Because `GenerateSharpFlareWorkerTask` inspects `interop.json` for `sharpflare_do_create_<ClassName>` exports, `shim.mjs` emits `export class <ClassName>` wired to `DurableObjectRegistry` inside the NetWasm isolate and registers each JS wrapper with a `FinalizationRegistry` that invokes `sharpflare_do_release_<ClassName>` so evicted Durable Objects release their managed C# instances and host handles cleanly.
