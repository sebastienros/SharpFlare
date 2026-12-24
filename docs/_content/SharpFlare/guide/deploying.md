---
title: Deploying to Cloudflare
description: Authenticate Wrangler, provision bindings, upload production secrets, and deploy SharpFlare Workers to Cloudflare's global edge.
---

Deploying a SharpFlare Worker uses the standard Wrangler deployment flow.

## 1. Authenticate with Cloudflare

For interactive local deploys:

```bash
npx wrangler login
```

For CI/CD (GitHub Actions, etc.), create a scoped Cloudflare API Token (`CLOUDFLARE_API_TOKEN`) and export your Account ID (`CLOUDFLARE_ACCOUNT_ID`):

- **Required permission**: `Account -> Workers Scripts: Edit`
- **Optional permissions** (only if your Worker uses those bindings):
  - `Workers KV Storage: Edit`
  - `D1: Edit`
  - `Workers R2 Storage: Edit`
  - `Queues: Edit` (Workers Paid plan)
  - `Workers AI: Read`

## 2. Provision bindings

Create any KV namespaces, R2 buckets, D1 databases, or Queues referenced in your `wrangler.jsonc`. You can use either Wrangler or Cloudflare's unified **`cf`** CLI for account and resource management:

```bash
# Using Wrangler:
npx wrangler kv namespace create APP_KV
npx wrangler r2 bucket create my-bucket
npx wrangler d1 create my-database
npx wrangler queues create my-jobs

# Or using the Cloudflare CLI (cf) — sign in with `npx cf auth login` or set CLOUDFLARE_API_TOKEN:
npx cf kv namespaces create --title APP_KV
npx cf r2 buckets create --name my-bucket
npx cf d1 create --name my-database
npx cf queues create --queue-name my-jobs
```

Copy the returned IDs into `wrangler.jsonc`.

## 3. Upload production secrets

```bash
npx wrangler secret put API_SECRET
# Or with cf:
npx cf workers secrets update API_SECRET --worker my-sharpflare-worker
```

## 4. Deploy

```bash
npx wrangler deploy
# or via MSBuild:
dotnet build Worker.cs -t:WranglerDeploy
```

Wrangler runs `dotnet build Worker.cs` (or `dotnet build <Project>.csproj`) with `WRANGLER_COMMAND=deploy`, which `SharpFlare.Sdk` automatically compiles in `Release` mode (running `wasm-opt -Oz`), bundles `build/worker/shim.mjs` and `<AssemblyName>.wasm`, and uploads the Worker to Cloudflare's global network. During `wrangler dev`, `SharpFlare.Sdk` defaults to `Debug` for faster iteration.

:::note[Why Wrangler for `dev` and `deploy`?]
Cloudflare's unified `cf` CLI works great alongside `wrangler.jsonc` for account and resource management (`cf kv`, `cf r2`, `cf d1`, `cf queues`, `cf workers secrets`, `cf observability tail`). For local development and deployment (`cf dev` / `cf deploy`), `cf` currently delegates non-Vite custom-build Wasm Workers back to a local `wrangler` package in each Worker's `node_modules` alongside `cloudflare.config.ts` and an experimental `wrangler.config.ts`. SharpFlare keeps `wrangler.jsonc` and `npx wrangler dev`/`deploy` so your Workers need zero `package.json`, zero `node_modules`, and continue to support compile-time `env.Typed()` binding generation.
:::

## Dry-run bundle inspection

To inspect the exact compressed upload payload before deploying:

```bash
npx wrangler deploy --dry-run --outdir dist
```

:::note[Plan size limits]
Cloudflare enforces a **3 MB** compressed (gzip) upload limit on the Workers Free plan and **10 MB** compressed on the Workers Paid plan. Because `SharpFlare.Sdk` strips unused WASI modules automatically via binary Wasm import inspection, a minimal HTTP Worker without `System.Text.Json` compiles to **152.0 KB raw Wasm / 98.3 KB total gzipped upload** on `net10.0-netwasm` (**865.1 KB raw Wasm / 314.2 KB total gzipped upload** on `net12.0-wasi`), and a feature-rich API Worker with `CfRouter`, `System.Text.Json`, and KV bindings uploads at **290.8 KB gzipped** on `net10.0-netwasm` (`Oz`; **391.4 KB** at `O3`) and **676.3 KB gzipped** on `net12.0-wasi`.
:::
