---
title: HTTP Workers
description: Handle HTTP requests with FetchAsync, CfRouter, middleware, source-generated JSON, binary payloads, and ctx.WaitUntil.
---

HTTP Workers handle incoming web traffic via `FetchAsync`. SharpFlare includes `CfRouter` with route parameters (`:id`, `{id}`), catch-all wildcards (`*path`), query string parsing, and middleware pipelines.

## Complete example

```csharp title="Worker.cs"
#:sdk SharpFlare.Sdk@0.2.0

using System.Text;
using System.Text.Json.Serialization;
using SharpFlare;

public sealed record EchoInput(string Message);
public sealed record EchoOutput(string Received, string Reversed);

[JsonSerializable(typeof(EchoInput))]
[JsonSerializable(typeof(EchoOutput))]
internal partial class AppJsonContext : JsonSerializerContext;

[Worker(JsonContext = typeof(AppJsonContext))]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .UseCors()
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
            var input = await ctx.Request.JsonAsync<EchoInput>();
            if (input is null) return CfResponse.BadRequest("Invalid JSON");

            var chars = input.Message.ToCharArray();
            Array.Reverse(chars);
            ctx.ExecutionContext.WaitUntil(LogAsync(input.Message));

            return CfResponse.Json(new EchoOutput(input.Message, new string(chars)));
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

## Query parameters, cookies, and multipart forms

- **Query strings**: `request.GetQuery("key")` and `request.Query["key"]` both use first-value semantics. Use `request.GetQueryValues("tag")` or `request.QueryAll` when keys repeat.
- **Cookies**: Read with `request.GetCookie("session")` / `request.Cookies`; write or clear with `response.WithCookie(...)`, `response.DeleteCookie(...)`, and inspect via `response.Headers.GetSetCookie()`.
- **Forms & uploads**: Call `using var form = await request.FormDataAsync();` to read `form.GetField(...)` / `form.GetFields(...)` and stream or read uploaded `CfFormFile` entries via `BodyStream`, `BytesAsync()`, or `TextAsync()`.

## Streaming & Server-Sent Events (SSE)

- **Zero-copy bodies**: Pass `CfBodyStream` (`request.BodyStream`, `response.BodyStream`, or `r2Obj.BodyStream`) straight into `CfResponse.Stream(...)` without buffering large payloads in Wasm memory.
- **SSE**: Return `CfResponse.ServerSentEvents(async writer => { await writer.SendAsync("tick-1", "update"); }, ctx.ExecutionContext)` or pass an `IAsyncEnumerable<CfSseEvent>`.

## CORS, Auth, `HEAD`, and `405 Method Not Allowed`

- **CORS**: Call `.UseCors()` or `.UseCors(new CfCorsOptions { AllowedOrigins = ["https://app.example.com"], AllowCredentials = true })` to handle preflight `OPTIONS` requests and response headers automatically.
- **Authentication**: Guard routes using constant-time comparison middleware: `CfAuthMiddleware.BearerToken(c => c.Env.TryGetSecret("JWT_SECRET"))` or `CfAuthMiddleware.ApiKey("X-Api-Key", c => c.Env.TryGetSecret("API_KEY"))`.
- **RFC 9110 `HEAD` & `405`**: `CfRouter` falls back automatically from `HEAD` to matching `GET` routes (returning status & headers with an empty body), and emits an `Allow` header on `405 Method Not Allowed` responses.

## Accessing Cloudflare edge metadata (`request.cf`)

```csharp
var colo = request.Cf?.Colo;        // e.g. "SJC"
var country = request.Cf?.Country;  // e.g. "US"
var tls = request.Cf?.TlsVersion;   // e.g. "TLSv1.3"
```

## Background tasks (`ctx.WaitUntil`)

Use `ctx.WaitUntil(Task)` to flush analytics, write to KV, or dispatch webhooks after returning the HTTP response without blocking the client.

See the runnable sample in `samples/HelloWorker`.
