---
title: Developing locally
description: Local development workflow with dotnet build, Wrangler dev, secrets, Cron testing, and multi-worker bindings.
---

SharpFlare integrates directly with Cloudflare's **Wrangler** CLI so your inner development loop stays fast and identical to TypeScript and Rust Workers.

## Project configuration (`wrangler.jsonc`)

Every SharpFlare Worker connects to Wrangler via a custom `build.command` and `build.watch_dir`:

```jsonc title="wrangler.jsonc"
{
  "name": "my-sharpflare-worker",
  "main": "build/worker/shim.mjs",
  "compatibility_date": "2026-01-01",
  "minify": true,
  "build": {
    "command": "dotnet build Worker.cs",
    "watch_dir": ["Worker.cs"]
  }
}
```

You can generate a starter `wrangler.jsonc` at any time with MSBuild:

```bash
dotnet build Worker.cs -t:GenerateWranglerConfig
```

## Multi-file Workers & converting to `.csproj`

File-based apps require `.NET 10.0.300+` to include additional source files directly with `#:include` and add NuGet packages with `#:package`:

```csharp title="Worker.cs"
#:sdk SharpFlare.Sdk@0.2.0
#:include Routes/**/*.cs
#:package Some.AotPackage@1.0.0
```

Remember to add any included folders (such as `"Routes"`) to `build.watch_dir` in `wrangler.jsonc` — avoid watching `"."`, which would also watch `build/worker/` and trigger rebuild loops.

If you later want a traditional `.csproj` (for solution integration or desktop `net10.0` unit test references), convert in one command:

```bash
dotnet project convert Worker.cs
```

## Running the local edge server

```bash
npx wrangler dev
# or via MSBuild:
dotnet build Worker.cs -t:WranglerDev
```

Wrangler runs `dotnet build Worker.cs`, bundles `build/worker/shim.mjs` + `.wasm`, and boots Cloudflare's local `workerd` runtime on `http://localhost:8787`.

:::tip[Fast Debug builds vs optimized Release builds]
`SharpFlare.Sdk` inspects `WRANGLER_COMMAND` automatically: `wrangler dev` runs a fast `Debug` build (skipping `wasm-opt -Oz`), while `wrangler deploy` automatically compiles in `Release` mode with `wasm-opt -Oz`. Running `dotnet clean Worker.cs` removes both cached build artifacts and `build/worker/`.
:::

## Compile-time strongly-typed bindings (`env.Typed()`)

When a `wrangler.jsonc` or `wrangler.json` file sits in your project root, `SharpFlare.SourceGenerator` parses your bindings (including vars, KV, R2, D1, Durable Objects, Queues, Service Bindings, Assets, AI, Vectorize, and Hyperdrive) and emits `WranglerBindings` constants and `CfTypedEnv`:

```csharp
var typed = env.Typed();
var apiUrl = typed.PUBLIC_API_URL;
var value = await typed.CACHE.GetTextAsync("key");
```

## Structured JSON logging (`CfLogger`)

Use `CfLogger` (or `ctx.CreateLogger("MyRoute")` inside `CfRouter`) to emit single-line JSON logs compatible with Cloudflare Workers Logs and Tail Workers:

```csharp
var log = new CfLogger("Orders");
log.Info("Order created", ("orderId", 42), ("currency", "USD"));
```

## Analyzer diagnostics (`SF0001`–`SF0007`)

`SharpFlare.SourceGenerator` catches common configuration mistakes at compile time:

- `SF0001`–`SF0005`: Invalid `[Worker]` / `[DurableObject]` base class, multiple `[Worker]` classes, uninstantiable constructor, or invalid/duplicate Durable Object export name.
- `SF0006` (warning): Method named `FetchAsync`, `ScheduledAsync`, `QueueAsync`, `TailAsync`, `AlarmAsync`, or `WebSocket*` declared without `override` / matching signature.
- `SF0007` (warning): `[DurableObject]` class not listed under `durable_objects.bindings` in `wrangler.jsonc`.

## Local secrets (`.dev.vars`)

Never commit secrets into `wrangler.jsonc`. Create a gitignored `.dev.vars` file next to `wrangler.jsonc`:

```dotenv title=".dev.vars"
API_SECRET=super-secret-dev-key
STRIPE_WEBHOOK_SECRET=whsec_local_123
```

Read them in C# with `env.GetSecret("API_SECRET")` or `env.TryGetSecret("API_SECRET")`.

## Testing Cron Triggers locally

Pass `--test-scheduled` to `wrangler dev` to expose the local `/__scheduled` trigger endpoint:

```bash
npx wrangler dev --test-scheduled
curl "http://localhost:8787/__scheduled?cron=*/5+*+*+*+*"
```

## Multi-worker Service Bindings locally

Run each Worker in its own terminal; Wrangler's shared local dev registry links Service Bindings automatically by worker name:

```bash
# Terminal 1: Backend worker
cd samples/ServiceBindingsWorker/BackendWorker && npx wrangler dev --port 8788

# Terminal 2: Frontend worker referencing BACKEND
cd samples/ServiceBindingsWorker/FrontendWorker && npx wrangler dev --port 8787
```

## Customizing the Worker output path

Override `SharpFlareWorkerOutputDir` with a `#:property` directive in `Worker.cs` (or inside `<PropertyGroup>` if using a `.csproj`):

```csharp title="Worker.cs"
#:sdk SharpFlare.Sdk@0.2.0
#:property SharpFlareWorkerOutputDir=$(MSBuildProjectDirectory)/dist/worker
```
