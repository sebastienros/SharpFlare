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

| Dimension | `net10.0-netwasm` (NetWasm `0.18.0-preview.1`) | `net12.0-wasi` (.NET 12 NativeAOT WASI) |
| :--- | :--- | :--- |
| **Required .NET SDK** | **.NET 10 GA** (`10.0.3xx+` or .NET 11) | **Daily .NET 12 SDK** (pre-alpha) + `dotnet12` NuGet feed |
| **AOT compiler & linker** | NetWasm (`nwc`) + Binaryen `wasm-opt -Oz` (default) or `-O3` (`NetWasmOptimization=O3`) | Official Microsoft `ILCompiler` (`ilc -O`) + `wasi-sdk 34.0` (`clang`, stripped) |
| **Core library (BCL)** | Custom trimmed `NetWasm.CoreLib` (compression, crypto, `Guid.CreateVersion7()`, full `System.Data.Common`, `System.Text.Encodings.Web`, `System.Formats.Tar`, `System.Net.ServerSentEvents`, `System.Threading.Tasks.Dataflow`) | Official upstream `dotnet/runtime` `System.Private.CoreLib` |
| **Bundle size (JSON API Worker)** | **`Oz`: 290.8 KB gzip / 229.7 KB Brotli-11** (813.6 KB raw Wasm + 50.9 KB gzip JS)<br>**`O3`: 391.4 KB gzip / 276.8 KB Brotli-11** (1,593.6 KB raw Wasm) | **676.3 KB gzip / 505.1 KB Brotli-11** (1,968.3 KB raw / 667.5 KB gzip Wasm + **8.8 KB** gzip JS) |
| **Bundle size (minimal Worker, no JSON)** | **98.3 KB gzip / 84.9 KB Brotli-11** (152.0 KB raw / 54.0 KB gzip Wasm + 44.3 KB gzip JS) | **314.2 KB gzip / 248.4 KB Brotli-11** (865.1 KB raw / 305.4 KB gzip Wasm + **8.8 KB** gzip JS) |
| **Cold 1st request (p50) / JSON & Sieve** | **`Oz`: 25.6 ms** · 1,633 req/s JSON · **1,085 req/s** Sieve (`0.670 ms` CPU; **`0.633 ms`** at `O3`) | **34.4 ms** · **2,134 req/s** JSON (**1.1× TS**) · **1,103 req/s** Sieve (`0.637 ms` CPU) |
| **Isolate linear memory** | ~6–8 MB (`Compact` GC default; opt-in `NetWasm` / `NetWasmGen` GC) | **~13.6–13.9 MB** (1 MB stack + 4 MB GC segment) |
| **Release AOT build time** | ~10–46 s (`wasm-opt -Oz` / `-O3` convergence) | **~6–15 s** (~1.7 s incremental) |
| **Runtime reflection (`System.Reflection`)** | Dynamic member enumeration (`GetProperties`, `GetMethods`, `GetFields`, `GetConstructors`) omitted by design; `Activator.CreateInstance<T>()`, `Enum.*`, constant-arg `typeof(T).GetMethod/GetProperty/GetField`, bounded & assembly custom attributes, and `Validator.TryValidateObject` supported | **Full NativeAOT reflection** (everything valid under `PublishAot=true`, including `[DynamicallyAccessedMembers]`) |
| **LINQ Expression trees (`Expression.Compile`)** | **Supported via managed interpreter** for a [documented set of nodes](https://github.com/zion-sati/NetWasm/blob/main/docs/expression-trees.md) | **Supported via full `System.Linq.Expressions` interpreter** (`LightCompiler`, when members aren't trimmed) |
| **Roslyn AOT / trimming analyzers** | Closed-world compiler errors | Standard first-party **`IL2xxx` / `IL3xxx`** NativeAOT diagnostics |
| **Static C / C++ library linking (`.a`)** | **C ABI `.a` archives supported** via `[LibraryImport]` ([docs](https://github.com/zion-sati/NetWasm/blob/main/docs/static-native-interop.md); not C++ ABI directly) | **C / C++ `.a` archives supported** via `wasi-sdk` (`<NativeLibrary Include="libfoo.a" />`) |
| **Compiler & toolchain license** | NetWasm Community License 1.0 (source-available; free for < 250 employees & < $10M revenue) | **100% OSI open source** (`MIT` + `Apache-2.0 WITH LLVM-exception`) |

## Feature & ecosystem comparison

### 1. Reflection, metadata & expression trees

NetWasm deliberately omits **dynamic runtime member enumeration** (`GetProperties()`, `GetMethods()`, `GetFields()`, `GetConstructors()`) so closed-world compilation only ships reachable code, while supporting common compile-time-bounded operations out of the box (expanded further in `NetWasm 0.18.0-preview.1`):

- **Supported on both `net10.0-netwasm` and `net12.0-wasi`:**
  - `Activator.CreateInstance<T>()`
  - `Enum.GetNames`, `Enum.GetValues`, and `Enum.TryParse` (generic and non-generic)
  - Compile-time-resolved `typeof(T).GetMethod`, `GetProperty`, and `GetField` with constant arguments
  - Bounded custom attribute queries (`GetCustomAttribute<T>()`, `GetCustomAttributes(typeof(T))`, and `IsDefined`) on compile-time-known types, modules, and runtime `Assembly` instances filtered by a sealed attribute type ([NetWasm docs](https://github.com/zion-sati/NetWasm/blob/main/docs/custom-attributes.md))
  - `DataAnnotations` validation (`Validator.TryValidateObject`, `ValidateObject`, `TryValidateProperty`, `ValidateProperty`, and async forms)
  - `Expression.Compile()` via a managed expression interpreter ([supported node profile on NetWasm](https://github.com/zion-sati/NetWasm/blob/main/docs/expression-trees.md); full `LightCompiler` on `net12.0-wasi`)
- **Unlocked by `net12.0-wasi`:** Because `net12.0-wasi` compiles with Microsoft's official `ILCompiler` and `System.Private.CoreLib`, **any code that works in a standard desktop or server `.NET` NativeAOT app (`dotnet publish -r linux-x64 /p:PublishAot=true`) works identically in `net12.0-wasi`**, including:
  - Dynamic runtime member lookup and enumeration (`type.GetProperties()`, `GetMethods()`, `GetFields()`, `GetConstructors()`) and unbounded member/parameter `GetCustomAttributes()`
  - Runtime `Type`-driven activation (`Activator.CreateInstance(Type)`) and `[DynamicallyAccessedMembers]`-annotated factories
  - `Delegate.CreateDelegate` and reflection-invoked callbacks

*(Note: for `System.Text.Json`, you should still use a compile-time `[JsonSerializable]` `JsonSerializerContext` on both runtimes, just as on desktop NativeAOT.)*

### 2. BCL surface area & NuGet ecosystem compatibility

- **Built into both runtimes:**
  - **Compression & cryptography:** `GZipStream`, `BrotliStream`, `DeflateStream`, `ZLibStream`, `SHA256`, `HMACSHA256`, `RandomNumberGenerator`, and `Guid.CreateVersion7()`
  - **Data access & web/streaming primitives:** `System.Data.Common` (`DbDataSource`, `DbBatch`, `DbConnection`, `DbCommand`, `DbDataReader`, `DbTransaction`), `System.Text.Encodings.Web` (`HtmlEncoder`, `UrlEncoder`, `JavaScriptEncoder`, all `UnicodeRanges`), `System.Net.ServerSentEvents`, `System.Formats.Tar`, and `System.Threading.Tasks.Dataflow`
- **NuGet libraries on `net10.0-netwasm`:**
  - Packages whose reachable code avoids dynamic member enumeration run unchanged — including `Markdig`, `Parlot`, `FluentValidation`, `Polly` v8 (`AddRetry` / resilience pipelines, unlocked in NetWasm `0.18`), `MessagePack` (source-generated / AOT), `Microsoft.Extensions.Configuration`, `Microsoft.Extensions.Caching.Memory`, `YamlDotNet` (static generator), `Humanizer.Core`, `OpenTelemetry.Api`, and `Grpc.Net.Client`.
  - For packages whose upstream builds discover constructors via `Type.GetConstructors()`, NetWasm publishes drop-in builds of the same code (`NetWasm.Microsoft.Extensions.DependencyInjection`, `NetWasm.Microsoft.Extensions.Logging`, and `NetWasm.Microsoft.Extensions.Http` — see [NetWasm package compatibility](https://github.com/zion-sati/NetWasm/blob/main/docs/package-compatibility.md)), alongside source-generated alternatives such as `Jab` and `Mapperly`.
  - **Optimization & GC tuning:** `SharpFlare.Sdk` defaults to NetWasm's `Oz` size-first optimization (`wasm-opt -Oz`) and `Compact` GC in Release. For compute-heavy or allocation-heavy Workers, you can opt into `#:property NetWasmOptimization=O3` and/or `#:property NetWasmGarbageCollector=NetWasm` (or `NetWasmGen`) in `Worker.cs` (or as MSBuild properties in a `.csproj`).
- **What `net12.0-wasi` adds:**
  - Runs unmodified upstream NativeAOT-compatible packages that rely on dynamic runtime member reflection (`Type.GetConstructors`, `GetProperties`) — including upstream `Microsoft.Extensions.DependencyInjection`, `Options`, `Hosting`, and `Logging` (without replacement packages), and `[DynamicallyAccessedMembers]`-annotated libraries.
  - **Optional full ICU globalization:** defaults to `InvariantGlobalization=true` for ~1.97 MB binaries, or set `#:property InvariantGlobalization=false` (or `<InvariantGlobalization>false</InvariantGlobalization>` in a `.csproj`) to link full `libicu` culture data when locale-specific collation or formatting is required.

### 3. Static native WebAssembly library linking (`.a`)

Both targets can statically link WebAssembly `.a` archives and invoke native symbols via `[LibraryImport]`:

- **On `net10.0-netwasm`:** Links `wasm32` **C ABI** static archives (e.g. compiled with Emscripten or `clang`; C++ libraries require an `extern "C"` boundary — see [NetWasm static native interop](https://github.com/zion-sati/NetWasm/blob/main/docs/static-native-interop.md)):

```xml
<ItemGroup>
  <NativeLibrary Include="native/wasm32/libmycodec.a"
                 NetWasmLibraryName="mycodec"
                 WasmTarget="wasm32" />
</ItemGroup>
```

- **On `net12.0-wasi`:** Links `wasm32-wasip2` C or C++ static archives compiled with `wasi-sdk` (`clang --target=wasm32-wasip2`) via `[LibraryImport]` / `[DllImport]`:

```xml
<ItemGroup>
  <NativeLibrary Include="native/libmycodec.a" />
  <DirectPInvoke Include="libmycodec" />
</ItemGroup>
```

### 4. 100% MIT / Apache-2.0 toolchain (`net12.0-wasi`)

`net12.0-wasi` uses only `dotnet/runtime` (MIT) and `wasi-sdk` (Apache 2.0 with LLVM Exceptions), removing the 250-employee / USD $10M revenue threshold of the NetWasm Community License.

---

## FAQ: How do SQLite and Entity Framework Core work across both runtimes?

This is a common question with **three distinct layers** on Cloudflare Workers:

### 1. Entity Framework Core + NativeAOT (`PublishAot=true`)

- **On `net10.0-netwasm`:** **No** — although NetWasm provides `System.Data.Common` and an expression-tree interpreter, EF Core relies heavily on dynamic runtime member reflection (`GetProperties`, `GetMethods`, `GetFields`, `GetConstructors`) that NetWasm deliberately omits.
- **On `net12.0-wasi`:** EF Core's NativeAOT support (`dotnet ef dbcontext optimize --precompile-queries --nativeaot`, using compiled models and precompiled query interceptors) is currently **experimental** in EF Core 10, with full production NativeAOT query pipeline support actively targeted for **EF Core 12** (the same `.NET 12` wave as `net12.0-wasi`). Dynamic runtime-composed `IQueryable` queries that cannot be statically intercepted still hit EF Core's general NativeAOT limitations today, whereas compiled models and static/AOT data access layers have the full `.NET` BCL, `System.Data.Common`, and NativeAOT reflection available.

### 2. Bundling native C SQLite (`sqlite3.c` / `Microsoft.Data.Sqlite`)

- The default `SQLitePCLRaw.bundle_e_sqlite3` NuGet package only ships prebuilt native binaries for desktop/mobile OSes (`.dll`, `.so`, `.dylib`), not a WebAssembly static `.a` archive.
- However, you **can** compile `sqlite3.c` (`-DSQLITE_THREADSAFE=0`) to a WebAssembly static archive and link it on either target — as a `wasm32` C ABI `.a` archive via `[LibraryImport]` on `net10.0-netwasm`, or with `wasi-sdk` into `libe_sqlite3.a` (`<NativeLibrary>` + `<DirectPInvoke Include="e_sqlite3" />`) on `net12.0-wasi` so `Microsoft.Data.Sqlite` runs directly inside WebAssembly.
- **Important Cloudflare storage caveat:** Cloudflare Workers (`workerd`) has **no persistent local POSIX filesystem** (`wasi:filesystem` is absent on the host and isolates are ephemeral). An embedded C `sqlite3` archive inside Wasm therefore works great for **in-memory SQLite** (`Data Source=:memory:` — e.g., querying an embedded read-only lookup database loaded via `sqlite3_deserialize`, or complex per-request relational transforms), **not** for persisting a `.db` file on disk across requests.

### 3. Persistent SQLite on Cloudflare Workers (Cloudflare D1 & Durable Objects SQLite)

On Cloudflare Workers, persistent edge SQLite is built directly into the host platform rather than accessed over POSIX files:

- **Cloudflare D1** (`env.GetD1("DB")` -> `CfD1Database`) — serverless distributed SQLite accessed via async host bindings.
- **Durable Objects SQLite** (`State.Storage.Sql` -> `CfDurableObjectSqlStorage`) — zero-latency, co-located transactional SQLite embedded directly inside a stateful `[DurableObject]`.

Because D1 and Durable Objects SQLite execute SQL through Cloudflare's JavaScript bindings rather than exposing raw C `sqlite3*` pointers:

- Out-of-the-box `Microsoft.EntityFrameworkCore.Sqlite` (which calls C `sqlite3_*` P/Invokes) does not talk to D1 or Durable Object SQLite directly without a custom `DbConnection` / EF provider or custom SQLite VFS.
- **ADO.NET & ORM layers:** Because **both** `net10.0-netwasm` and `net12.0-wasi` ship `System.Data.Common` (`DbDataSource`, `DbBatch`, `DbConnection`, `DbCommand`, `DbDataReader`, `DbTransaction`), wrapping `CfD1Database` or `CfDurableObjectSqlStorage` in an ADO.NET `DbConnection` supports reflection-free / source-generated data mappers on either runtime today — while `net12.0-wasi`'s NativeAOT member reflection additionally lays the foundation for reflection-assisted micro-ORMs and plugging a D1/Durable-Object ADO.NET connection into EF Core as EF Core 12's NativeAOT pipeline matures.

---

## What still applies to *both* runtimes (Cloudflare `workerd` boundaries)

Switching to `net12.0-wasi` lifts NetWasm's runtime member reflection constraints, but your code still executes inside a **Cloudflare Workers WebAssembly isolate**:

- **No JIT / `System.Reflection.Emit`**: WebAssembly disallows generating executable machine/Wasm code on the fly without compiling a new module.
- **Single-threaded isolate**: `wasm32` runs on a single thread (`Thread.Start` / `Parallel.For` OS threads are unavailable); use `async` / `await` (`Task`) concurrency.
- **No POSIX filesystem or BSD sockets**: `File.ReadAllText` and `System.Net.Sockets.Socket` cannot access host files or raw OS sockets; use `CfKvNamespace`, `CfR2Bucket`, `CfD1Database`, `State.Storage`, `CfFetch` / `CfFetch.CreateHttpClient()`, `CfSocket` (`cloudflare:sockets`), and `CfHyperdrive`.
- **128 MB isolate RAM limit & 3 MB / 10 MB gzipped upload limit**: `net12.0-wasi` sits comfortably inside both (~13.9 MB linear memory heap; 676.3 KB gzipped / 505.1 KB Brotli-11 upload).

## When to pick each target

- **Choose `net10.0-netwasm` (default)** when you want the **smallest possible bundles** (98.3–290.8 KB gzipped / 84.9–229.7 KB Brotli-11 upload at `Oz`, or 391.4 KB gzip / 276.8 KB Brotli-11 at `O3`), fastest cold starts (`25.6 ms` p50) and strong Plaintext HTTP & CPU compute (`2,450 req/s` Plaintext; `0.633 ms` Sieve CPU at `O3`), and want to build on the stable **.NET 10 GA SDK** today — with built-in compression/crypto, full `System.Data.Common` & `System.Text.Encodings.Web`, `Validator`, interpreted expression trees, C ABI `.a` linking, and compatibility with reflection-free NuGet packages (including Polly v8).
- **Choose `net12.0-wasi`** when you need **full .NET NativeAOT member reflection** (`GetProperties` / `GetMethods` / `GetConstructors`, `[DynamicallyAccessedMembers]`, unmodified reflection-dependent NuGet libraries), **optional full `libicu` globalization**, **Rust-class NativeAOT JSON & KV throughput** (**2,134 req/s** JSON — within **0.9%** of Rust and **1.1× TypeScript**; **2,687 req/s** KV Read; **1,103 req/s** / `0.637 ms` CPU on 100k Sieve), **fast ~1.7 s incremental NativeAOT builds**, or an **exclusively MIT / Apache-2.0 open-source toolchain**.
