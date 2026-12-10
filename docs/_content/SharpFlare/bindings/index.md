---
title: Cloudflare APIs & bindings
description: Strongly typed access to every Cloudflare Workers environment binding via CfEnv.
---

All Cloudflare platform resources configured in `wrangler.jsonc` are accessed through `CfEnv` (either dynamically via `env.Get*("...")` or strongly typed via `env.Typed()`, generated at compile time from `wrangler.jsonc`).

| Binding | `CfEnv` / Static Method | Return Type | Guide |
| :--- | :--- | :--- | :--- |
| Environment Variables | `env.GetVar(name)` / `TryGetVar(name)` | `string` / `string?` | [Env & Secrets](env-and-secrets.md) |
| Encrypted Secrets | `env.GetSecret(name)` / `TryGetSecret(name)` | `string` / `string?` | [Env & Secrets](env-and-secrets.md) |
| Workers KV | `env.GetKv(name)` | `CfKvNamespace` | [Workers KV](kv.md) |
| R2 Object Storage | `env.GetBucket(name)` | `CfR2Bucket` | [R2 Storage](r2.md) |
| D1 SQL Database | `env.GetD1(name)` | `CfD1Database` | [D1 SQL](d1.md) |
| Queues Producer | `env.GetQueue(name)` | `CfQueue` | [Queues](../workers/queues.md) |
| Durable Objects | `env.GetDurableObject(name)` | `CfDurableObjectNamespace` | [Durable Objects](../workers/durable-objects.md) |
| Service Bindings | `env.GetService(name)` | `CfServiceFetcher` | [Service Bindings](../workers/service-bindings.md) |
| Static Assets | `env.GetAssets(name = "ASSETS")` | `CfServiceFetcher` | [Env & Secrets](env-and-secrets.md) |
| Workers AI | `env.GetAi(name = "AI")` | `CfAi` | [AI, Vectorize & Hyperdrive](ai-vectorize-hyperdrive.md) |
| Vectorize | `env.GetVectorize(name)` | `CfVectorizeIndex` | [AI, Vectorize & Hyperdrive](ai-vectorize-hyperdrive.md) |
| Hyperdrive | `env.GetHyperdrive(name)` | `CfHyperdrive` | [AI, Vectorize & Hyperdrive](ai-vectorize-hyperdrive.md) |
| Outbound Fetch & Cache | `CfFetch` / `CfFetch.CreateHttpClient()` / `CfCache.Default` | `CfResponse` / `HttpClient` / `CfCache` | [Fetch & Cache](fetch-and-cache.md) |
| Outbound TCP/TLS Sockets | `CfSocket.ConnectAsync(...)` | `CfSocket` | [AI, Vectorize & Hyperdrive](ai-vectorize-hyperdrive.md) |
| Raw JS Escape Hatch | `env.GetRawBinding(name)` | `JSObject?` | [Env & Secrets](env-and-secrets.md) |
