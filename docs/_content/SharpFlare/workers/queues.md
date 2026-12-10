---
title: Queue Workers
description: Produce and consume asynchronous message batches using Cloudflare Queues in C#.
---

Cloudflare Queues lets you decouple slow or bursty background work from HTTP request handlers. A SharpFlare Worker can act as a producer (`env.GetQueue`), a consumer (`QueueAsync`), or both.

## Producer and consumer example

```csharp title="src/Worker.cs"
using System.Text.Json.Serialization;
using SharpFlare;

public sealed record JobPayload(string JobId, string Action);

[JsonSerializable(typeof(JobPayload))]
internal partial class QueueJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    public override async Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        if (request.Method != "POST") return CfResponse.MethodNotAllowed();

        var job = await request.JsonAsync(QueueJsonContext.Default.JobPayload);
        if (job is null) return CfResponse.BadRequest("Invalid job JSON");

        var queue = env.GetQueue("JOBS_QUEUE");
        await queue.SendJsonAsync(job, QueueJsonContext.Default.JobPayload);
        return CfResponse.Text($"Enqueued {job.JobId}", 202);
    }

    public override Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx)
    {
        foreach (var message in batch.Messages)
        {
            var job = message.DeserializeBody(QueueJsonContext.Default.JobPayload);
            Console.WriteLine($"[{batch.Queue}] Processing {job?.JobId} (attempt {message.Attempts})");
            message.Ack(); // or message.Retry(delaySeconds: 30)
        }
        return Task.CompletedTask;
    }
}
```

## Wrangler configuration

```jsonc title="wrangler.jsonc"
{
  "name": "sharpflare-queue-worker",
  "main": "build/worker/shim.mjs",
  "compatibility_date": "2026-01-01",
  "build": {
    "command": "dotnet build QueueWorker.csproj",
    "watch_dir": ["src", "QueueWorker.csproj"]
  },
  "queues": {
    "producers": [{ "binding": "JOBS_QUEUE", "queue": "sharpflare-jobs" }],
    "consumers": [{ "queue": "sharpflare-jobs", "max_batch_size": 10, "max_batch_timeout": 5 }]
  }
}
```

See the runnable sample in `samples/QueueWorker`.
