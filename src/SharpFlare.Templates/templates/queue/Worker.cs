#:sdk SharpFlare.Sdk@__SHARPFLARE_VERSION__
// Switch to .NET 12 NativeAOT WASI (requires a daily .NET 12 SDK):
// #:property TargetFramework=net12.0-wasi

using SharpFlare;

namespace SharpFlareQueueWorker;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    public override async Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        if (request.Method == "POST")
        {
            var body = await request.TextAsync();
            var queue = env.GetQueue("JOBS_QUEUE");
            await queue.SendTextAsync(body);
            return CfResponse.OkText("Enqueued message.");
        }

        return CfResponse.OkText("POST a message body to enqueue it into JOBS_QUEUE.");
    }

    public override Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx)
    {
        foreach (var message in batch.Messages)
        {
            Console.WriteLine($"Processed [{batch.Queue}] {message.Id}: {message.BodyText}");
            message.Ack();
        }
        return Task.CompletedTask;
    }
}
