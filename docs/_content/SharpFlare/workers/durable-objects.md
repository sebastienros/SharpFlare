---
title: Durable Objects
description: Build globally unique, stateful single-threaded actors with transactional storage, Alarms, and Hibernatable WebSockets.
---

Durable Objects provide strongly consistent, stateful actors on Cloudflare's edge. Decorate a `DurableObjectBase` subclass with `[DurableObject]` — SharpFlare's source generator and MSBuild SDK automatically emit the named ES6 class export in `build/worker/shim.mjs`.

## C# implementation

```csharp title="Worker.cs"
#:sdk SharpFlare.Sdk@0.2.1

using System.Text.Json.Serialization;
using SharpFlare;

public sealed record CounterState(string Id, int Value, int AlarmCount);

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(CounterState))]
internal partial class DurableJsonContext : JsonSerializerContext;

[DurableObject("CounterDurableObject")]
public sealed class CounterDurableObject : DurableObjectBase
{
    public override async Task<CfResponse> FetchAsync(CfRequest request)
    {
        State.Storage.Sql.Exec("CREATE TABLE IF NOT EXISTS events (id INTEGER PRIMARY KEY, kind TEXT)");
        var value = await State.Storage.GetAsync("value", DurableJsonContext.Default.Int32);
        var alarms = await State.Storage.GetAsync("alarms", DurableJsonContext.Default.Int32);

        if (request.Path.EndsWith("/increment", StringComparison.Ordinal))
        {
            value++;
            await State.Storage.PutAsync("value", value, DurableJsonContext.Default.Int32);
            State.Storage.Sql.Exec("INSERT INTO events(kind) VALUES (?)", "increment");
        }
        else if (request.Path.EndsWith("/schedule-alarm", StringComparison.Ordinal))
        {
            await State.Storage.SetAlarmAfterAsync(TimeSpan.FromSeconds(5));
        }

        return CfResponse.Json(
            new CounterState(State.Id.ToString(), value, alarms),
            DurableJsonContext.Default.CounterState);
    }

    public override async Task AlarmAsync()
    {
        var alarms = await State.Storage.GetAsync("alarms", DurableJsonContext.Default.Int32);
        await State.Storage.PutAsync("alarms", alarms + 1, DurableJsonContext.Default.Int32);
    }
}

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Any("/counter/:name/*action", ctx =>
        {
            var stub = ctx.Env.GetDurableObject("COUNTERS").GetByName(ctx.GetRequiredParam("name"));
            return stub.FetchAsync(ctx.Request);
        });

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
```

## Embedded SQLite (`State.Storage.Sql`) & batch KV

- **SQLite API**: For SQLite-backed Durable Objects (`new_sqlite_classes`), call `State.Storage.Sql.Exec(sql, params...)`, `.FirstOrDefault(sql, params...)`, `.One<T>(sql, params...)`, or inspect `State.Storage.Sql.DatabaseSize`.
- **Batch KV**: Use `State.Storage.GetManyAsync(keys)`, `State.Storage.PutManyRawJsonAsync(entries)`, and `State.Storage.DeleteManyAsync(keys)` to reduce storage roundtrips.

## Wrangler configuration

```jsonc title="wrangler.jsonc"
{
  "name": "sharpflare-durable-object-worker",
  "main": "build/worker/shim.mjs",
  "compatibility_date": "2026-01-01",
  "build": {
    "command": "dotnet build Worker.cs",
    "watch_dir": ["Worker.cs"]
  },
  "durable_objects": {
    "bindings": [
      { "name": "COUNTERS", "class_name": "CounterDurableObject" }
    ]
  },
  "migrations": [
    { "tag": "v1", "new_sqlite_classes": ["CounterDurableObject"] }
  ]
}
```

## Hibernatable WebSockets & concurrency control

- Call `State.AcceptWebSocket(ws, "tag")` and override `WebSocketMessageAsync`, `WebSocketCloseAsync`, and `WebSocketErrorAsync` on `DurableObjectBase`.
- Use `await State.BlockConcurrencyWhileAsync(async () => ...)` during initialization to serialize concurrent incoming requests until state is loaded.

## Per-object WebAssembly session isolation

Cloudflare `workerd` can co-locate multiple Durable Object instances inside the same V8 isolate while enforcing strict per-object I/O contexts (an I/O handle such as a `CfSocket`, stream, or request/response body created in one Durable Object cannot be accessed while another Durable Object's context is active).

By default, SharpFlare opens a dedicated WebAssembly session (reusing the pre-compiled `WebAssembly.Module`) for each Durable Object instance and closes it automatically via `FinalizationRegistry` when the object is evicted. This isolates each actor's managed heap, static state, `Task.Delay` timers, and async continuations so background or concurrent I/O across co-located Durable Objects always resumes in the owning object's I/O context.

If your Worker packs many lightweight Durable Objects per isolate without background loops, timers, or cross-turn I/O handles and you prefer sharing a single WebAssembly linear memory across all objects in the isolate, opt in with:

```csharp
#:property SharpFlareSharedDurableObjectSession=true
```

*(or `<SharpFlareSharedDurableObjectSession>true</SharpFlareSharedDurableObjectSession>` in a `.csproj`).*

See the runnable sample in `samples/DurableObjectWorker`.
