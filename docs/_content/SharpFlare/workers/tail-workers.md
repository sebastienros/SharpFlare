---
title: Tail Workers
description: Capture structured logs, exceptions, and request outcomes from producer Workers with TailAsync.
---

Cloudflare Tail Workers receive batches of execution traces (`CfTailItem`) whenever a producer Worker finishes handling an event. Override `TailAsync` on your `[Worker]` class.

## C# implementation

```csharp title="Worker.cs"
#:sdk SharpFlare.Sdk@0.2.1

using SharpFlare;

[Worker]
public sealed class TailWorker : WorkerEntrypoint
{
    public override async Task TailAsync(IReadOnlyList<CfTailItem> events, CfEnv env, CfExecutionContext ctx)
    {
        foreach (var item in events)
        {
            Console.WriteLine($"Script={item.ScriptName} Method={item.Request?.Method} Status={item.Request?.Status} Outcome={item.Outcome} Logs={item.Logs.Count}");

            foreach (var ex in item.Exceptions)
            {
                Console.Error.WriteLine($"Uncaught {ex.Name}: {ex.Message}");
            }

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
