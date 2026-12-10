---
title: Service Bindings
description: Call one Cloudflare Worker directly from another with zero public network hops using env.GetService.
---

Service Bindings connect two Workers directly inside Cloudflare's edge with zero added network latency and without exposing the internal Worker on a public URL.

## Calling another Worker

```csharp title="FrontendWorker/Worker.cs"
#:sdk SharpFlare.Sdk@0.2.1

using SharpFlare;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    public override async Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        var backend = env.GetService("BACKEND");

        // Forward an entire request, or issue a custom internal fetch:
        var response = await backend.FetchAsync("https://backend.internal/api/quote");
        var body = await response.TextAsync();

        return CfResponse.Json(body, response.Status)
            .WithHeader("X-Gateway", "SharpFlare-Frontend");
    }
}
```

## Wrangler configuration

```jsonc title="FrontendWorker/wrangler.jsonc"
{
  "name": "sharpflare-frontend-worker",
  "main": "build/worker/shim.mjs",
  "compatibility_date": "2026-01-01",
  "services": [
    { "binding": "BACKEND", "service": "sharpflare-backend-worker" }
  ]
}
```

See the complete multi-worker sample in `samples/ServiceBindingsWorker`.
