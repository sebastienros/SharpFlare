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

Create any KV namespaces, R2 buckets, D1 databases, or Queues referenced in your `wrangler.jsonc`:

```bash
npx wrangler kv namespace create APP_KV
npx wrangler r2 bucket create my-bucket
npx wrangler d1 create my-database
npx wrangler queues create my-jobs
```

Copy the returned IDs into `wrangler.jsonc`.

## 3. Upload production secrets

```bash
npx wrangler secret put API_SECRET
```

## 4. Deploy

```bash
npx wrangler deploy
# or via MSBuild:
dotnet build -t:WranglerDeploy
```

Wrangler runs `dotnet build <Project>.csproj` with `WRANGLER_COMMAND=deploy`, which `SharpFlare.Sdk` automatically compiles in `Release` mode (running `wasm-opt -Oz`), bundles `build/worker/shim.mjs` and `<AssemblyName>.wasm`, and uploads the Worker to Cloudflare's global network. During `wrangler dev`, `SharpFlare.Sdk` defaults to `Debug` for faster iteration.

## Dry-run bundle inspection

To inspect the exact compressed upload payload before deploying:

```bash
npx wrangler deploy --dry-run --outdir dist
```

:::note[Plan size limits]
Cloudflare enforces a **3 MB** compressed (gzip) upload limit on the Workers Free plan and **10 MB** compressed on the Workers Paid plan. Because `SharpFlare.Sdk` strips unused WASI modules automatically via binary Wasm import inspection, a minimal HTTP Worker compiles to **~165–295 KB uncompressed** (**~65–110 KB gzipped**), and a feature-rich Worker with `CfRouter` and multiple bindings typically uploads well under **500 KB gzipped**.
:::
