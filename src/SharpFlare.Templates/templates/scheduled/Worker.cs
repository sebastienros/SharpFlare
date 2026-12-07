using SharpFlare;

namespace SharpFlareScheduledWorker;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Task.FromResult(CfResponse.OkText("Scheduled worker is running. Trigger cron locally with /__scheduled?cron=*/5+*+*+*+*"));

    public override Task ScheduledAsync(CfScheduledEvent scheduledEvent, CfEnv env, CfExecutionContext ctx)
    {
        Console.WriteLine($"Cron '{scheduledEvent.Cron}' triggered at {scheduledEvent.ScheduledTime:O}");
        return Task.CompletedTask;
    }
}
