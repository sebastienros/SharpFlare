---
title: Durable Objects
description: Build globally unique, stateful single-threaded actors with transactional storage, Alarms, and Hibernatable WebSockets.
---

Durable Objects provide strongly consistent, stateful actors on Cloudflare's edge. Decorate a `DurableObjectBase` subclass with `[DurableObject]` — SharpFlare's source generator and MSBuild SDK automatically emit the named ES6 class export in `build/worker/shim.mjs`.

## C# implementation

```csharp title="src/Worker.cs"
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
    "command": "dotnet build DurableObjectWorker.csproj",
    "watch_dir": ["src", "DurableObjectWorker.csproj"]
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

See the runnable sample in `samples/DurableObjectWorker`.
