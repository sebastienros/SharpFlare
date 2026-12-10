#:sdk SharpFlare.Sdk@__SHARPFLARE_VERSION__
// Switch to .NET 12 NativeAOT WASI (requires a daily .NET 12 SDK):
// #:property TargetFramework=net12.0-wasi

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
