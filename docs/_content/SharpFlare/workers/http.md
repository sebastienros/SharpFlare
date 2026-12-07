---
title: HTTP Workers
description: Handle HTTP requests with FetchAsync, CfRouter, middleware, source-generated JSON, binary payloads, and ctx.WaitUntil.
---

HTTP Workers handle incoming web traffic via `FetchAsync`. SharpFlare includes `CfRouter` (inspired by `workers-rs`'s `Router`) with route parameters (`:id`, `{id}`), catch-all wildcards (`*path`), query string parsing, and middleware pipelines.

## Complete example

```csharp title="Worker.cs"
using System.Text;
using System.Text.Json.Serialization;
using SharpFlare;

public sealed record EchoInput(string Message);
public sealed record EchoOutput(string Received, string Reversed);

[JsonSerializable(typeof(EchoInput))]
[JsonSerializable(typeof(EchoOutput))]
internal partial class AppJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Use(async (ctx, next) =>
        {
            var response = await next(ctx);
            return response.WithHeader("X-Powered-By", "SharpFlare");
        })
        .Get("/hello/:name", ctx =>
        {
            var name = ctx.GetRequiredParam("name");
            var greeting = ctx.GetQuery("greeting") ?? "Hello";
            return CfResponse.OkText($"{greeting}, {name}!");
        })
        .Post("/echo", async ctx =>
        {
            var input = await ctx.Request.JsonAsync(AppJsonContext.Default.EchoInput);
            if (input is null) return CfResponse.BadRequest("Invalid JSON");

            var chars = input.Message.ToCharArray();
            Array.Reverse(chars);
            ctx.ExecutionContext.WaitUntil(LogAsync(input.Message));

            return CfResponse.Json(
                new EchoOutput(input.Message, new string(chars)),
                AppJsonContext.Default.EchoOutput);
        })
        .Get("/bytes", _ => CfResponse.Bytes(Encoding.UTF8.GetBytes("binary data")))
        .Get("/files/*filepath", ctx => CfResponse.OkText($"Path: {ctx.GetParam("filepath")}"));

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);

    private static async Task LogAsync(string message)
    {
        await Task.Yield();
        Console.WriteLine($"[WaitUntil] Logged: {message}");
    }
}
```

## Accessing Cloudflare edge metadata (`request.cf`)

```csharp
var colo = request.Cf?.Colo;        // e.g. "SJC"
var country = request.Cf?.Country;  // e.g. "US"
var tls = request.Cf?.TlsVersion;   // e.g. "TLSv1.3"
```

## Background tasks (`ctx.WaitUntil`)

Use `ctx.WaitUntil(Task)` to flush analytics, write to KV, or dispatch webhooks after returning the HTTP response without blocking the client.

See the runnable sample in `samples/HelloWorker`.
