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

Upload secrets with `npx wrangler secret put API_SECRET` (or place them in `.dev.vars` locally):

```csharp
string apiSecret = env.GetSecret("API_SECRET");
string? optionalKey = env.TryGetSecret("SECONDARY_KEY");
```

## Inspecting bindings & raw escape hatch

```csharp
bool hasKv = env.HasBinding("APP_KV");
string[] bindingNames = env.GetBindingNames();

// Access any newly released or custom Cloudflare JS binding directly:
JSObject? raw = env.GetRawBinding("RATE_LIMITER");
```
