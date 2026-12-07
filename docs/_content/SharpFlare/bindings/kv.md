---
title: Workers KV
description: Read, write, list, and delete globally distributed key-value entries with CfKvNamespace.
---

Workers KV provides low-latency, globally replicated key-value storage. Obtain a `CfKvNamespace` via `env.GetKv("BINDING_NAME")`.

## Reading and writing values

```csharp
var kv = env.GetKv("APP_KV");

// Store text or bytes with optional TTL and JSON metadata
await kv.PutAsync("greeting", "Hello KV!", new CfKvPutOptions
{
    ExpirationTtl = 3600,
    MetadataJson = """{"createdBy":"sharpflare"}""",
});

// Store and retrieve typed JSON (AOT source-generated)
await kv.PutJsonAsync("user:42", new User("Alice"), AppJsonContext.Default.User);
User? user = await kv.GetJsonAsync("user:42", AppJsonContext.Default.User);

// Read plain text, raw bytes, or value + metadata
string? text = await kv.GetTextAsync("greeting");
byte[]? bytes = await kv.GetBytesAsync("binary:logo");
var withMeta = await kv.GetWithMetadataAsync("greeting");
```

## Listing and deleting keys

```csharp
var page = await kv.ListAsync(prefix: "user:", limit: 100);
foreach (var key in page.Keys)
{
    Console.WriteLine($"{key.Name} (exp: {key.Expiration})");
}

await kv.DeleteAsync("greeting");
```

See the full KV REST sample in `samples/StorageWorker`.
