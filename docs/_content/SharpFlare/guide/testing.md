---
title: Unit & Integration Testing
description: Test Cloudflare Workers in-process on desktop .NET with SharpFlare.Testing fakes and end-to-end under workerd.
---

SharpFlare multi-targets both **`net10.0-netwasm`** (for Cloudflare Workers) and **`net10.0`** (for standard desktop .NET). When running on desktop .NET (`net10.0`), the `SharpFlare.Testing` namespace provides in-memory test doubles for every Cloudflare runtime primitive and binding, so your `WorkerEntrypoint` and `DurableObjectBase` classes execute at native speed under **xUnit**, **NUnit**, or **MSTest** with zero WebAssembly compilation or JavaScript runtime required.

## Setting Up a Unit Test Project

Add a standard `net10.0` test project alongside your Worker project (or reference a shared Worker library that targets `<TargetFrameworks>net10.0;net10.0-netwasm</TargetFrameworks>`):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.13.0" />
    <PackageReference Include="xunit" Version="2.9.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
    <ProjectReference Include="..\MyWorker\MyWorker.csproj" />
  </ItemGroup>
</Project>
```

> **Tip:** File-based Workers (`Worker.cs`) can be converted to a `.csproj` with `dotnet project convert Worker.cs` (or keep shared handlers in a multi-targeted library with `<TargetFrameworks>net10.0;net10.0-netwasm</TargetFrameworks>` referenced via `#:project` in `Worker.cs`) so desktop test projects can reference them directly. Note that `SharpFlare.Sdk` only emits the `build/worker/` JS/Wasm bundle when building for `net10.0-netwasm` (or `net12.0-wasi`), leaving normal `net10.0` desktop builds unaffected.

## Testing an HTTP Worker (`TestCfRequest` & `FakeCfEnv`)

Use [`TestCfRequest`](/SharpFlare/api/) and [`FakeCfEnv`](/SharpFlare/api/) to invoke `FetchAsync` directly:

```csharp
using SharpFlare;
using SharpFlare.Testing;
using Xunit;

public class MyWorkerTests
{
    [Fact]
    public async Task CreateItem_PersistsToKvAndQueuesNotification()
    {
        var kv = new FakeCfKvNamespace();
        var queue = new FakeCfQueue();
        using var env = new FakeCfEnv()
            .WithVar("ENVIRONMENT", "test")
            .WithSecret("API_KEY", "secret-token")
            .WithKv("ITEMS", kv)
            .WithQueue("JOBS", queue)
            .Build();

        var ctx = new FakeCfExecutionContext();
        var headers = new CfHeaders().Set("Authorization", "Bearer secret-token");
        using var req = TestCfRequest.PostJson(
            "https://example.com/items",
            new { Id = "42", Name = "Widget" },
            headers: headers);

        var worker = new MyWorker();
        using var res = await worker.FetchAsync(req, env, ctx);
        await ctx.DrainWaitUntilAsync();

        Assert.Equal(201, res.Status);
        Assert.Equal("Widget", await kv.GetTextAsync("item:42"));
        Assert.Single(queue.SentMessages);
    }
}
```

### `TestCfRequest` Factory Helpers

- `TestCfRequest.Get(url, headers?, cf?)`
- `TestCfRequest.Delete(url, headers?, cf?)`
- `TestCfRequest.Post(url, textBody, contentType?, headers?)`
- `TestCfRequest.Put(url, textBody, contentType?, headers?)`
- `TestCfRequest.PutBytes(url, bytesBody, contentType?, headers?)`
- `TestCfRequest.PostJson<T>(url, value, jsonTypeInfo?, headers?)`
- `TestCfRequest.PostForm(url, fields?, files?, headers?)` (populates `Request.FormDataAsync()` with `FakeFormFile` entries)
- `TestCfRequest.Create(url, method, headers?, textBody?, bytesBody?, bodyStream?, cf?)`

## Faking Storage & AI Bindings

### KV (`FakeCfKvNamespace`)

`FakeCfKvNamespace` supports pre-seeding, inspecting counts/keys, metadata JSON, and paginated prefix listing:

```csharp
var kv = new FakeCfKvNamespace();
kv.PutText("config:theme", "dark", metadataJson: "{\"v\":1}");
var value = await env.GetKv("KV").GetWithMetadataAsync("config:theme");
```

### R2 (`FakeCfR2Bucket`)

`FakeCfR2Bucket` supports HTTP/custom metadata, byte ranges (`CfR2Range`), conditional `onlyIf` matching (`EtagMatches`, `EtagDoesNotMatch`, `UploadedBefore`, `UploadedAfter`), delimiter prefix listing, and streaming:

```csharp
var bucket = new FakeCfR2Bucket();
using var env = new FakeCfEnv().WithBucket("ASSETS", bucket).Build();

await env.GetBucket("ASSETS").PutAsync("hello.txt", "Hello R2", new CfR2PutOptions { ContentType = "text/plain" });
using var obj = await env.GetBucket("ASSETS").GetAsync("hello.txt", new CfR2GetOptions
{
    Range = new CfR2Range { Offset = 6, Length = 2 },
});

Assert.True(obj!.HasBody);
Assert.Equal("R2", await obj.TextAsync());
```

### D1 (`FakeCfD1Database`)

Configure predicate or substring SQL handlers with `OnRows` / `OnQuery`, and inspect every query and bound parameter via `ExecutedStatements`:

```csharp
var d1 = new FakeCfD1Database()
    .OnRows("SELECT * FROM users WHERE id =", new Dictionary<string, object?>
    {
        ["id"] = 7L,
        ["email"] = "ada@example.com",
    });

using var env = new FakeCfEnv().WithD1("DB", d1).Build();
var row = await env.GetD1("DB").Prepare("SELECT * FROM users WHERE id = ?").Bind(7L).FirstAsync<UserDto>();

Assert.Equal("ada@example.com", row!.Email);
Assert.Single(d1.ExecutedStatements);
```

### Vectorize (`FakeCfVectorizeIndex`)

`FakeCfVectorizeIndex` stores vectors in memory and ranks `QueryAsync` results by cosine similarity with namespace and metadata filtering.

## Testing Durable Objects (`FakeCfDurableObjectNamespace`)

`FakeCfDurableObjectNamespace.For<T>(env, configureState)` instantiates your real `DurableObjectBase` subclass on demand for each ID/name, wires its `State` and `Env`, supports KV + `State.Storage.Sql` rules, and lets you invoke `TriggerAlarmAsync(name)` directly:

```csharp
var ns = FakeCfDurableObjectNamespace.For<CounterDurableObject>(
    configureState: state => state.OnSqlExec("INSERT INTO events", (_, p) => new FakeD1Response { Changes = 1 }));

using var env = new FakeCfEnv().WithDurableObject("COUNTER", ns).Build();
var stub = env.GetDurableObject("COUNTER").GetByName("room-1");

using var res = await stub.FetchAsync(TestCfRequest.Post("https://do/increment", ""));
Assert.Equal("1", await res.TextAsync());

await ns.TriggerAlarmAsync("room-1");
```

## Intercepting Outbound `CfFetch`, `HttpClient`, and Cache

`FakeCfFetch.Intercept(...)` uses an `AsyncLocal` scope so parallel tests stay completely isolated. Both `CfFetch.FetchAsync(...)` and `HttpClient` instances created via `CfFetch.CreateHttpClient()` (using `CfFetchHttpMessageHandler`) automatically route through the active interceptor on desktop .NET:

```csharp
using var _ = FakeCfFetch.Intercept(req =>
    req.Url.Contains("api.example.com")
        ? CfResponse.Json(new ApiDto("ok"))
        : CfResponse.NotFound());

using var http = CfFetch.CreateHttpClient();
var text = await http.GetStringAsync("https://api.example.com/status");
```

Similarly, `new FakeCfCache().UseAsDefault()` installs an isolated `AsyncLocal` backing store for `CfCache.Default` during the test scope.

## Testing Scheduled, Queue, and Service Bindings

- **Scheduled:** Pass `new FakeCfScheduledEvent("0 * * * *")` to `await worker.ScheduledAsync(evt, env, ctx)`.
- **Queues:** Pass `FakeCfQueue.CreateBatch("my-queue", new FakeQueueIncomingMessage { TextBody = "..." })` to `await worker.QueueAsync(batch, env, ctx)`. Verify `msg.Acked` / `msg.Retried`.
- **Service Bindings & Static Assets:** Register handlers with `fakeEnv.WithService("AUTH", req => ...)` or `fakeEnv.WithAssets(req => ...)`.

## End-to-End Testing Under `workerd`

When you want to test real WebAssembly compilation, bindings emulation, Durable Object persistence, and streaming against Cloudflare's actual runtime, build in `Release` or `Debug` and run `wrangler dev` (or Cloudflare's Vitest pool / Node test harness driving `wrangler dev --port ...`).

See the integration test runner in the repository (`tests/run-integration-tests.mjs`) for an example that starts multiple real Workers (including Durable Objects, KV, R2, D1, Queues, and Service Bindings) under `wrangler dev` and verifies every endpoint over HTTP.
