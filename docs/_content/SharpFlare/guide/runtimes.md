---
title: Choosing a Runtime
description: Compare SharpFlare's two AOT WebAssembly targets — net10.0-netwasm (NetWasm) and net12.0-wasi (.NET 12 NativeAOT WASI) — including reflection, NuGet libraries, SQLite, and Entity Framework Core.
---

SharpFlare supports **two** ahead-of-time WebAssembly runtimes behind the exact same C# API (`[Worker]`, `[DurableObject]`, `CfRouter`, `CfEnv`, and all Cloudflare bindings). You can switch between them at any time with a single `#:property` directive at the top of your file-based `Worker.cs`:

```csharp title="Worker.cs"
#:sdk SharpFlare.Sdk@0.2.1

// Option A (default): NetWasm (net10.0-netwasm) — no extra directive needed

// Option B (experimental): Official .NET 12 NativeAOT WASI (build with `dotnet publish Worker.cs`):
// #:property TargetFramework=net12.0-wasi
```

*(If you use a traditional `.csproj`, switch `<TargetFramework>net10.0-netwasm</TargetFramework>` to `<TargetFramework>net12.0-wasi</TargetFramework>` instead.)*

No changes to your C# code are required; `SharpFlare.Sdk` automatically reconfigures compilation, generates the matching Wrangler `shim.mjs`, and cleans stale build artifacts when switching in either direction. *(For file-based apps targeting `net12.0-wasi`, set `"command": "dotnet publish Worker.cs"` in `wrangler.jsonc` so NativeAOT WASI emits the bundle.)*

## Side-by-side comparison

| Dimension | `net10.0-netwasm` (NetWasm) | `net12.0-wasi` (.NET 12 NativeAOT WASI) |
| :--- | :--- | :--- |
| **Required .NET SDK** | **.NET 10 GA** (`10.0.3xx+` or .NET 11) | **Daily .NET 12 SDK** (pre-alpha) + `dotnet12` NuGet feed |
| **AOT compiler & linker** | NetWasm (`nwc`) + Binaryen `wasm-opt -Oz` | Official Microsoft `ILCompiler` (`ilc`) + `wasi-sdk` (`clang -O2`) |
| **Core library (BCL)** | Custom trimmed `NetWasm.CoreLib` | Official upstream `dotnet/runtime` `System.Private.CoreLib` |
| **Bundle size (JSON API Worker)** | **305.4 KB gzipped** (864.7 KB raw / 257.3 KB gzip Wasm + 48.1 KB gzip JS) | **730.9 KB gzipped** (2,055.4 KB raw / 722.3 KB gzip Wasm + **8.7 KB** gzip JS) |
| **Bundle size (minimal Worker, no JSON)** | **95.4 KB gzipped** (149.8 KB raw / 53.9 KB gzip Wasm + 41.5 KB gzip JS) | **328.3 KB gzipped** (885.1 KB raw / 319.6 KB gzip Wasm + **8.7 KB** gzip JS) |
| **Cold 1st request (p50) / 100k Sieve** | **25.3 ms** · **1,484 req/s** (`0.113 ms` CPU, **4.1× TS**) | **30.0 ms** · **1,114 req/s** (`0.177 ms` CPU, **3.1× TS**) |
| **Isolate linear memory** | ~6–8 MB | **~13.6–13.9 MB** (1 MB stack + 4 MB GC segment) |
| **Release AOT build time** | ~10–29 s (`wasm-opt -Oz` convergence) | **~11–15 s** (~1.7 s incremental) |
| **Runtime reflection (`System.Reflection`)** | Stripped / unsupported | **Full NativeAOT reflection** (everything valid under `PublishAot=true`) |
| **LINQ Expression trees (`Expression.Compile`)** | Unsupported | **Supported via built-in expression interpreter** (when members aren't trimmed) |
| **Roslyn AOT / trimming analyzers** | Closed-world compiler errors | Standard first-party **`IL2xxx` / `IL3xxx`** NativeAOT diagnostics |
| **Static C / C++ library linking (`.a`)** | Unsupported | **Supported** via `wasi-sdk` (`<NativeLibrary Include="libfoo.a" />`) |
| **Compiler & toolchain license** | NetWasm Community License 1.0 (source-available; free for < 250 employees & < $10M revenue) | **100% OSI open source** (`MIT` + `Apache-2.0 WITH LLVM-exception`) |

## What `net12.0-wasi` unlocks over `net10.0-netwasm`

### 1. Standard NativeAOT reflection & runtime metadata

NetWasm strips reflection metadata aggressively, so code that inspects types at runtime fails even when the types are statically reachable. Because `net12.0-wasi` compiles with Microsoft's official `ILCompiler` and `System.Private.CoreLib`, **any code that works in a standard desktop or server `.NET` NativeAOT app (`dotnet publish -r linux-x64 /p:PublishAot=true`) works identically in `net12.0-wasi`**:

- `typeof(T).GetProperties()`, `GetMethods()`, `GetFields()`, and `GetCustomAttributes()`
- `Activator.CreateInstance<T>()` and `[DynamicallyAccessedMembers]`-annotated factories
- `Enum.GetValues<T>()`, `Enum.GetNames<T>()`, and `Enum.TryParse<T>()`
- `Delegate.CreateDelegate` and reflection-invoked callbacks
- `Expression.Compile()`, which automatically falls back to `System.Linq.Expressions`'s built-in **expression interpreter** (`LightCompiler`) on NativeAOT instead of throwing `PlatformNotSupportedException`

*(Note: for `System.Text.Json`, you should still use a compile-time `[JsonSerializable]` `JsonSerializerContext` on both runtimes, just as on desktop NativeAOT.)*

### 2. Broad NuGet ecosystem compatibility

Because `net10.0-netwasm` uses a custom `CoreLib`, third-party NuGet libraries often hit missing BCL surface area or stripped reflection tables. Under `net12.0-wasi`, AOT-compatible NuGet packages run against the real `.NET 12` BCL:

- **`Microsoft.Extensions.*`**: `DependencyInjection`, `Options`, `Configuration`, `Logging`, and `Caching.Memory`
- **Validation, resilience & parsing**: `FluentValidation`, `Polly`, `Markdig`, `Parlot`, `YamlDotNet` (static AOT context), `MessagePack` / `Protobuf` (source-generated / AOT)
- **Built-in native compression & cryptography**: `GZipStream`, `BrotliStream`, `ZLibStream`, `DeflateStream` (backed by `libz`, `libbrotli`, and `libzstd` in the WASI runtime pack), plus `SHA256`, `HMACSHA256`, `RandomNumberGenerator`, and `Guid.CreateVersion7()`
- **Optional full ICU globalization**: defaults to `InvariantGlobalization=true` for ~2 MB binaries, or set `#:property InvariantGlobalization=false` (or `<InvariantGlobalization>false</InvariantGlobalization>` in a `.csproj`) to link full `libicu` culture data when locale-specific collation/formatting is required

### 3. Static C / C++ WebAssembly library linking (`wasi-sdk`)

Because `net12.0-wasi` links with `clang --target=wasm32-wasip2` from `wasi-sdk`, you can compile C or C++ libraries to `wasm32-wasip2` static archives (`.a`) and call them directly via `[LibraryImport]` / `[DllImport]`:

```xml
<ItemGroup>
  <NativeLibrary Include="native/libmycodec.a" />
  <DirectPInvoke Include="libmycodec" />
</ItemGroup>
```

### 4. 100% MIT / Apache-2.0 toolchain

`net12.0-wasi` uses only `dotnet/runtime` (MIT) and `wasi-sdk` (Apache 2.0 with LLVM Exceptions), removing the 250-employee / USD $10M revenue threshold of the NetWasm Community License.

---

## FAQ: Would SQLite and Entity Framework Core work on `net12.0-wasi`?

This is a common question with **three distinct layers** on Cloudflare Workers:

### 1. Entity Framework Core + NativeAOT (`PublishAot=true`)

- **On `net10.0-netwasm`:** **No** — EF Core relies heavily on reflection, expression trees, and `System.Data.Common` internals that NetWasm does not support.
- **On `net12.0-wasi`:** EF Core's NativeAOT support (`dotnet ef dbcontext optimize --precompile-queries --nativeaot`, using compiled models and precompiled query interceptors) is currently **experimental** in EF Core 10, with full production NativeAOT query pipeline support actively targeted for **EF Core 12** (the same `.NET 12` wave as `net12.0-wasi`). Dynamic runtime-composed `IQueryable` queries that cannot be statically intercepted still hit EF Core's general NativeAOT limitations today, whereas compiled models and static/AOT data access layers now have the full `.NET` BCL and `System.Data.Common` (`DbConnection`, `DbCommand`, `DbDataReader`) available.

### 2. Bundling native C SQLite (`Microsoft.Data.Sqlite` / `e_sqlite3`)

- The default `SQLitePCLRaw.bundle_e_sqlite3` NuGet package only ships prebuilt native binaries for desktop/mobile OSes (`.dll`, `.so`, `.dylib`), not a `wasi-wasm` static `.a` archive.
- However, on `net12.0-wasi`, you **can** compile `sqlite3.c` with `wasi-sdk` (`-DSQLITE_THREADSAFE=0`) into `libe_sqlite3.a` and link it via `<NativeLibrary>` + `<DirectPInvoke Include="e_sqlite3" />` so `Microsoft.Data.Sqlite` runs directly inside WebAssembly.
- **Important Cloudflare storage caveat:** Cloudflare Workers (`workerd`) has **no persistent local POSIX filesystem** (`wasi:filesystem` is absent and isolates are ephemeral). An embedded C `libe_sqlite3.a` inside Wasm therefore works great for **in-memory SQLite** (`Data Source=:memory:` — e.g., querying an embedded read-only lookup database loaded via `sqlite3_deserialize`, or complex per-request relational transforms), **not** for persisting a `.db` file on disk across requests.

### 3. Persistent SQLite on Cloudflare Workers (Cloudflare D1 & Durable Objects SQLite)

On Cloudflare Workers, persistent edge SQLite is built directly into the host platform rather than accessed over POSIX files:

- **Cloudflare D1** (`env.GetD1("DB")` -> `CfD1Database`) — serverless distributed SQLite accessed via async host bindings.
- **Durable Objects SQLite** (`State.Storage.Sql` -> `CfDurableObjectSqlStorage`) — zero-latency, co-located transactional SQLite embedded directly inside a stateful `[DurableObject]`.

Because D1 and Durable Objects SQLite execute SQL through Cloudflare's JavaScript bindings rather than exposing raw C `sqlite3*` pointers:

- Out-of-the-box `Microsoft.EntityFrameworkCore.Sqlite` (which calls C `sqlite3_*` P/Invokes) does not talk to D1 or Durable Object SQLite directly without a custom `DbConnection` / EF provider or custom SQLite VFS.
- **What `net12.0-wasi` enables here:** Because `net12.0-wasi` includes the complete `System.Data.Common` (`DbConnection`, `DbCommand`, `DbDataReader`, `DbTransaction`) stack and NativeAOT reflection, wrapping `CfD1Database` or `CfDurableObjectSqlStorage` in an ADO.NET `DbConnection` enables AOT-ready ADO.NET micro-ORMs / source-generated object mappers today — and lays the foundation for plugging a D1/Durable-Object ADO.NET connection into EF Core as EF Core 12's NativeAOT pipeline matures.

---

## What still applies to *both* runtimes (Cloudflare `workerd` boundaries)

Switching to `net12.0-wasi` lifts NetWasm's managed runtime constraints, but your code still executes inside a **Cloudflare Workers WebAssembly isolate**:

- **No JIT / `System.Reflection.Emit`**: WebAssembly disallows generating executable machine/Wasm code on the fly without compiling a new module.
- **Single-threaded isolate**: `wasm32` runs on a single thread (`Thread.Start` / `Parallel.For` OS threads are unavailable); use `async` / `await` (`Task`) concurrency.
- **No POSIX filesystem or BSD sockets**: `File.ReadAllText` and `System.Net.Sockets.Socket` cannot access host files or raw OS sockets; use `CfKvNamespace`, `CfR2Bucket`, `CfD1Database`, `State.Storage`, `CfFetch` / `CfFetch.CreateHttpClient()`, `CfSocket` (`cloudflare:sockets`), and `CfHyperdrive`.
- **128 MB isolate RAM limit & 3 MB / 10 MB gzipped upload limit**: `net12.0-wasi` sits comfortably inside both (~13.9 MB linear memory heap; 730.9 KB gzipped upload).

## When to pick each target

- **Choose `net10.0-netwasm` (default)** when you want the **smallest possible bundles** (95.4–305.4 KB gzipped upload; 149.8–864.7 KB raw `.wasm`), fastest cold starts (`25.3 ms` p50) and peak throughput (`1,484 req/s` on 100k Sieve), and want to build on the stable **.NET 10 GA SDK** today with clean, source-generated C# Worker code.
- **Choose `net12.0-wasi`** when you want **full .NET NativeAOT compatibility** (reflection, `Expression.Compile()` interpretation, existing NuGet libraries, `System.Data.Common`, static C `.a` linking), **Rust-class NativeAOT CPU compute** (**3.1× faster** and **12.0× less CPU** than TypeScript), **fast ~1.7 s incremental NativeAOT builds**, or an **exclusively MIT / Apache-2.0 open-source toolchain**.
