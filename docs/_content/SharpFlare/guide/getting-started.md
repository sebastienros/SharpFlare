---
title: Getting started
description: Install SharpFlare templates, build your first C# Cloudflare Worker, and run it locally with Wrangler.
---

SharpFlare lets you author Cloudflare Workers in C# / .NET and deploy them with Cloudflare's standard **Wrangler** CLI.

## Prerequisites

- **.NET 10 SDK** (`10.0.3xx` or newer, or .NET 11)
- **Node.js 20+** (for running `wrangler`)

No separate LLVM, Emscripten, Python, or Rust toolchain is required. `SharpFlare.Sdk` pulls the pinned AOT WebAssembly compiler and `wasm-opt` automatically via NuGet.

:::caution[Licensing note]
SharpFlare itself is **MIT-licensed**, while the underlying NetWasm compiler toolchain uses the source-available **NetWasm Community License 1.0** (free for individuals, open-source, education, and qualifying organizations with fewer than 250 employees and under USD $10M annual revenue; commercial/enterprise license required above those thresholds). Compiled `.wasm` output and runtime libraries carry MIT/Apache-2.0 terms with no license inheritance. See [Licensing](licensing.md) for full details.
:::

## Install the templates

```bash
dotnet new install SharpFlare.Templates --prerelease
```

Available project templates:

| Template | Short name | Description |
| :--- | :--- | :--- |
| HTTP API Worker | `sharpflare-http` | `CfRouter`, JSON serialization, environment vars |
| Scheduled Worker | `sharpflare-scheduled` | Cron Trigger `ScheduledAsync` handler |
| Durable Object Worker | `sharpflare-durable` | Stateful `[DurableObject]` class + storage |
| Queue Worker | `sharpflare-queue` | Cloudflare Queues producer + consumer |

## Scaffold a new Worker

```bash
dotnet new sharpflare-http -n MyEdgeApi
cd MyEdgeApi
```

Inspect `MyEdgeApi.csproj`:

```xml title="MyEdgeApi.csproj"
<Project Sdk="SharpFlare.Sdk/0.2.0">
  <PropertyGroup>
    <!-- Switch to net12.0-wasi on a daily .NET 12 SDK to use official .NET NativeAOT WASI instead of NetWasm -->
    <TargetFramework>net10.0-netwasm</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
```

And `src/Worker.cs`:

```csharp title="src/Worker.cs"
using System.Text.Json.Serialization;
using SharpFlare;

namespace MyEdgeApi;

public sealed record HelloPayload(string Message, string Method, string Path, string? Environment);

[JsonSerializable(typeof(HelloPayload))]
internal partial class AppJsonContext : JsonSerializerContext;

[Worker(JsonContext = typeof(AppJsonContext))]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Get("/", ctx =>
        {
            var envName = ctx.Env.TryGetVar("ENVIRONMENT") ?? "development";
            var payload = new HelloPayload("Hello from SharpFlare!", ctx.Request.Method, ctx.Request.Path, envName);
            return CfResponse.Json(payload);
        })
        .Get("/hello/:name", ctx =>
        {
            var name = ctx.GetRequiredParam("name");
            return CfResponse.OkText($"Hello, {name}!");
        });

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
```

> **Tip:** `SharpFlare.SourceGenerator` also reads your `wrangler.jsonc` / `wrangler.json` automatically and generates `env.Typed()` (`CfTypedEnv`) and `WranglerBindings` constants so you can write `ctx.Env.Typed().ENVIRONMENT` with compile-time checking.

## Build and run locally

Run `npx wrangler dev` (which invokes `dotnet build` automatically in fast `Debug` mode and watches `src/` for changes, whereas `wrangler deploy` automatically builds in optimized `Release` mode), or use the MSBuild target directly:

```bash
npx wrangler dev
# or: dotnet build -t:WranglerDev
```

Test it in another terminal:

```bash
curl http://localhost:8787/
curl http://localhost:8787/hello/Cloudflare
```

:::tip[No Cloudflare account required locally]
`wrangler dev` executes your compiled C# WebAssembly module inside Cloudflare's real local `workerd` runtime — including Cron Triggers, KV, R2, D1, Queues, Durable Objects, Service Bindings, and WebSockets — with zero credentials.
:::

## Next steps

- Compare `net10.0-netwasm` and `net12.0-wasi` (reflection, NuGet packages, SQLite & EF Core) in [Choosing a Runtime](runtimes.md).
- Learn how the build pipeline works in [Architecture](architecture.md).
- Explore all supported [Worker types](../workers/index.md).
- Read the [Cloudflare APIs & Bindings](../bindings/index.md) reference.
- See how SharpFlare compares to Rust and TypeScript in [Benchmarks](../benchmarks.md).
