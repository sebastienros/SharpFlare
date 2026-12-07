---
title: Tail Workers
description: Capture structured logs, exceptions, and request outcomes from producer Workers with TailAsync.
---

Cloudflare Tail Workers receive batches of execution traces (`CfTailItem`) whenever a producer Worker finishes handling an event. Override `TailAsync` on your `[Worker]` class.

## C# implementation

```csharp title="Worker.cs"
using SharpFlare;

[Worker]
public sealed class TailWorker : WorkerEntrypoint
{
    public override async Task TailAsync(IReadOnlyList<CfTailItem> events, CfEnv env, CfExecutionContext ctx)
    {
        foreach (var item in events)
        {
            Console.WriteLine($"Script={item.ScriptName} Outcome={item.Outcome} Logs={item.LogsJson}");

            if (item.Outcome != "ok")
            {
                var webhook = env.TryGetSecret("ALERT_WEBHOOK_URL");
                if (webhook is not null)
                {
                    await CfFetch.FetchAsync(webhook, new CfFetchInit
                    {
                        Method = "POST",
                        TextBody = item.ExceptionsJson,
                    });
                }
            }
        }
    }
}
```

## Attaching to a producer Worker

In your **producer** Worker's `wrangler.jsonc`:

```jsonc title="producer/wrangler.jsonc"
{
  "tail_consumers": [
    { "service": "my-sharpflare-tail-worker" }
  ]
}
```
