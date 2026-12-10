---
title: Outbound Fetch & Cache API
description: Make outbound HTTP requests with CfFetch and read or write Cloudflare edge caches with CfCache.
---

## Outbound HTTP (`CfFetch`)

Use `CfFetch` to call upstream APIs through Cloudflare's native global `fetch()`, with optional Cloudflare caching directives (`CacheTtl`, `CacheEverything`, `CacheKey`):

```csharp
var headers = new CfHeaders();
headers.Set("Accept", "application/json");
headers.Set("User-Agent", "SharpFlare/0.1");

var response = await CfFetch.FetchAsync("https://api.github.com/zen", new CfFetchInit
{
    Method = "GET",
    Headers = headers,
    CacheTtl = 60,
    CacheEverything = true,
});

if (response.Ok)
{
    string body = await response.TextAsync();
}
```

## Standard `HttpClient` integration (`CfFetchHttpMessageHandler`)

Use `CfFetch.CreateHttpClient()` (or pass `new CfFetchHttpMessageHandler()` to libraries that accept `HttpMessageHandler`) to make outbound HTTP calls using standard `System.Net.Http.HttpClient` over Cloudflare's global `fetch()`:

```csharp
using var http = CfFetch.CreateHttpClient(new Uri("https://api.example.com"));
var statusJson = await http.GetStringAsync("/v1/status");
```

On desktop .NET unit tests, `FakeCfFetch.Intercept(...)` intercepts both `CfFetch` and `CfFetchHttpMessageHandler`.

## Edge Cache (`CfCache`)

Use `CfCache.Default` or named caches via `CfCache.OpenAsync("my-cache")`:

```csharp
var cache = CfCache.Default;
var cached = await cache.MatchAsync(request);
if (cached is not null)
{
    return cached;
}

var fresh = CfResponse.OkText($"Generated at {DateTimeOffset.UtcNow:O}")
    .WithHeader("Cache-Control", "public, max-age=60");

ctx.ExecutionContext.WaitUntil(cache.PutAsync(request, fresh.Clone()));
return fresh;
```
