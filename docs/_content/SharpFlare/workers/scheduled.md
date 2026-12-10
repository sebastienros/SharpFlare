---
title: Scheduled Workers (Cron Triggers)
description: Run periodic background jobs on Cloudflare Cron Triggers with ScheduledAsync.
---

Cloudflare Cron Triggers invoke your Worker on a UTC schedule without needing an incoming HTTP request. Override `ScheduledAsync` on your `[Worker]` class.

## C# implementation

```csharp title="src/Worker.cs"
using System.Text.Json.Serialization;
using SharpFlare;

public sealed record CronRun(string Cron, string ScheduledUtc, int RunNumber);

[JsonSerializable(typeof(CronRun))]
internal partial class CronJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    public override async Task ScheduledAsync(CfScheduledEvent scheduledEvent, CfEnv env, CfExecutionContext ctx)
    {
        Console.WriteLine($"Cron '{scheduledEvent.Cron}' fired for {scheduledEvent.ScheduledTime:O}");

        var kv = env.GetKv("CRON_LOG");
        var previous = await kv.GetJsonAsync("last-run", CronJsonContext.Default.CronRun);
        var next = new CronRun(
            scheduledEvent.Cron,
            scheduledEvent.ScheduledTime.ToString("O"),
            (previous?.RunNumber ?? 0) + 1);

        await kv.PutJsonAsync("last-run", next, CronJsonContext.Default.CronRun);
    }

    public override async Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        var kv = env.GetKv("CRON_LOG");
        var last = await kv.GetJsonAsync("last-run", CronJsonContext.Default.CronRun);
        return last is null
            ? CfResponse.OkText("No cron runs yet.")
            : CfResponse.Json(last, CronJsonContext.Default.CronRun);
    }
}
```

## Wrangler configuration

```jsonc title="wrangler.jsonc"
{
  "name": "sharpflare-scheduled-worker",
  "main": "build/worker/shim.mjs",
  "compatibility_date": "2026-01-01",
  "build": {
    "command": "dotnet build ScheduledWorker.csproj",
    "watch_dir": ["src", "ScheduledWorker.csproj"]
  },
  "triggers": {
    "crons": ["*/5 * * * *", "0 0 * * *"]
  },
  "kv_namespaces": [
    { "binding": "CRON_LOG", "id": "<YOUR_KV_ID>" }
  ]
}
```

## Testing locally

```bash
npx wrangler dev --test-scheduled
curl "http://localhost:8787/__scheduled?cron=*/5+*+*+*+*"
curl "http://localhost:8787/"
```

Call `scheduledEvent.NoRetry()` if a failure should not be retried by Cloudflare.

See the full sample in `samples/ScheduledWorker`.
