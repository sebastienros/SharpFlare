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

// Binary output (e.g. image generation or TTS models)
byte[] imageBytes = await ai.RunBytesAsync(
    "@cf/stabilityai/stable-diffusion-xl-base-1.0",
    """{"prompt":"a lighthouse on a glowing edge"}""");
```

## Vectorize (`CfVectorizeIndex`)

Query, upsert, and manage vector embeddings:

```csharp
var index = env.GetVectorize("DOCS_INDEX");

string matchesJson = await index.QueryJsonAsync(
    new[] { 0.12, 0.44, 0.91, -0.08 },
    new CfVectorizeQueryOptions { TopK = 5, ReturnMetadata = "all" });

await index.UpsertJsonAsync("""[{"id":"doc-1","values":[0.12,0.44,0.91,-0.08]}]""");
```

## Hyperdrive (`CfHyperdrive`)

Access pooled PostgreSQL / MySQL connection properties accelerated by Cloudflare Hyperdrive:

```csharp
var hd = env.GetHyperdrive("HYPERDRIVE");
string connString = hd.ConnectionString;
string host = hd.Host;
int port = hd.Port;
```

:::note[Remote testing]
Workers AI, Vectorize, and Hyperdrive execute against Cloudflare's cloud network and require a Cloudflare account + deployed or remote binding to test end-to-end.
:::
