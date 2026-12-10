---
title: Environment variables & secrets
description: Read Wrangler vars, encrypted secrets, inspect bindings, and access custom JS bindings via CfEnv.
---

## Plain-text variables (`vars`)

Configure non-sensitive values in `wrangler.jsonc`:

```jsonc title="wrangler.jsonc"
{
  "vars": {
    "ENVIRONMENT": "production",
    "PUBLIC_BASE_URL": "https://api.example.com"
  }
}
```

Read them in C#:

```csharp
string environment = env.GetVar("ENVIRONMENT");        // Throws SharpFlareException if missing
string? optionalFlag = env.TryGetVar("FEATURE_FLAG");  // Returns null if missing
```

## Encrypted secrets

Upload secrets with `npx wrangler secret put API_SECRET` or `npx cf workers secrets update API_SECRET --worker <WORKER_NAME>` (or place them in `.dev.vars` locally):

```csharp
string apiSecret = env.GetSecret("API_SECRET");
string? optionalKey = env.TryGetSecret("SECONDARY_KEY");
```

## Compile-time strongly-typed bindings (`env.Typed()`)

`SharpFlare.SourceGenerator` inspects your `wrangler.jsonc` / `wrangler.json` file at build time and generates `CfTypedEnv` and `WranglerBindings`:

```csharp
var typed = env.Typed();
string environment = typed.ENVIRONMENT;
var cached = await typed.APP_KV.GetTextAsync("key");
```

## Static Assets (`ASSETS`)

Serve static files configured via Wrangler's `"assets": { "binding": "ASSETS", "directory": "./public" }` setting directly or fall back after API routes:

```csharp
return await env.GetAssets().FetchAsync(request);
```

## Inspecting bindings & raw escape hatch

```csharp
bool hasKv = env.HasBinding("APP_KV");
string[] bindingNames = env.GetBindingNames();

// Access any newly released or custom Cloudflare JS binding directly:
JSObject? raw = env.GetRawBinding("RATE_LIMITER");
```
