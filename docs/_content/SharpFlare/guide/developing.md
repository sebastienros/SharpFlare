---
title: Developing locally
description: Local development workflow with dotnet build, Wrangler dev, secrets, Cron testing, and multi-worker bindings.
---

SharpFlare integrates directly with Cloudflare's **Wrangler** CLI so your inner development loop stays fast and identical to TypeScript and Rust Workers.

## Project configuration (`wrangler.jsonc`)

Every SharpFlare project connects to Wrangler via a custom `build.command`:

```jsonc title="wrangler.jsonc"
{
  "name": "my-sharpflare-worker",
  "main": "build/worker/shim.mjs",
  "compatibility_date": "2026-01-01",
  "build": {
    "command": "dotnet build MyWorker.csproj -c Release"
  }
}
```

You can generate a starter `wrangler.jsonc` at any time with MSBuild:

```bash
dotnet build -t:GenerateWranglerConfig
```

## Running the local edge server

```bash
npx wrangler dev
# or via MSBuild:
dotnet build -t:WranglerDev
```

Wrangler runs `dotnet build -c Release`, bundles `build/worker/shim.mjs` + `.wasm`, and boots Cloudflare's local `workerd` runtime on `http://localhost:8787`.

:::tip[Fast Debug builds vs optimized Release builds]
Use `-c Release` whenever deploying or benchmarking so `wasm-opt -Oz` shrinks the `.wasm` binary. For rapid inner-loop edits, `dotnet build` (`Debug`) skips `wasm-opt` for faster rebuilds.
:::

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

Override `SharpFlareWorkerOutputDir` in your `.csproj` if you prefer a different output directory:

```xml title="MyWorker.csproj"
<PropertyGroup>
  <SharpFlareWorkerOutputDir>$(MSBuildProjectDirectory)/dist/worker</SharpFlareWorkerOutputDir>
</PropertyGroup>
```
