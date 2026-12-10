---
title: Workers AI, Vectorize & Hyperdrive
description: Run edge ML inference with CfAi, vector similarity search with CfVectorizeIndex, and pooled SQL with CfHyperdrive.
---

## Workers AI (`CfAi`)

Run serverless LLM, embedding, or image models directly on Cloudflare's GPU network:

```csharp
var ai = env.GetAi("AI");

// Raw JSON input & output
string resultJson = await ai.RunJsonAsync(
    "@cf/meta/llama-3.1-8b-instruct",
    """{"prompt":"Explain WebAssembly in one sentence."}""");

// Or strongly typed with source-generated JsonTypeInfo
var reply = await ai.RunAsync(
    "@cf/meta/llama-3.1-8b-instruct",
    new AiPrompt("Explain WebAssembly in one sentence."),
    AppJsonContext.Default.AiPrompt,
    AppJsonContext.Default.AiResponse);

// Streaming LLM token output directly to the HTTP response
using CfBodyStream aiStream = await ai.RunStreamAsync(
    "@cf/meta/llama-3.1-8b-instruct",
    """{"prompt":"Stream a haiku about Workers","stream":true}""");
return CfResponse.Stream(aiStream, contentType: "text/event-stream");
```

## Vectorize (`CfVectorizeIndex`)

Query, upsert, fetch, and delete vector embeddings using strongly typed DTOs (`CfVectorizeRecord`, `CfVectorizeQueryResult`, `CfVectorizeMutationResult`) or raw JSON:

```csharp
var index = env.GetVectorize("DOCS_INDEX");

CfVectorizeMutationResult mutation = await index.UpsertAsync([
    new CfVectorizeRecord
    {
        Id = "doc-1",
        Values = [0.12, 0.44, 0.91, -0.08],
        Metadata = new Dictionary<string, string> { ["category"] = "wasm" },
    },
]);

CfVectorizeQueryResult result = await index.QueryAsync(
    [0.12, 0.44, 0.91, -0.08],
    new CfVectorizeQueryOptions { TopK = 5, ReturnMetadata = "all" });
```

## Hyperdrive (`CfHyperdrive`) & TCP/TLS Sockets (`CfSocket`)

Open direct TCP/TLS connections using `CfSocket.ConnectAsync` (backed by `cloudflare:sockets`) or tunnel straight into Cloudflare Hyperdrive's local proxy via `ConnectSocketAsync`:

```csharp
var hd = env.GetHyperdrive("HYPERDRIVE");
await using var socket = await hd.ConnectSocketAsync();
// Read/write wire-level PostgreSQL/MySQL frames using socket.Readable & socket.WriteAsync(...)
```

:::note[Remote testing]
Workers AI, Vectorize, and Hyperdrive execute against Cloudflare's cloud network and require a Cloudflare account + deployed or remote binding to test end-to-end.
:::
