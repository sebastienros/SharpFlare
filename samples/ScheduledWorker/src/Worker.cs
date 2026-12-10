using System.Text.Json.Serialization;
using SharpFlare;

namespace ScheduledWorker;

public sealed record CronRunRecord(string Cron, string ScheduledTimeUtc, string ExecutedAtUtc, int RunNumber);
public sealed record CronHistoryResponse(int TotalRuns, List<CronRunRecord> RecentRuns);

[JsonSerializable(typeof(CronRunRecord))]
[JsonSerializable(typeof(CronHistoryResponse))]
internal partial class ScheduledJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private const string HistoryKey = "cron:history";

    public override async Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        var kv = env.GetKv("CRON_LOG");
        var history = await kv.GetJsonAsync(HistoryKey, ScheduledJsonContext.Default.CronHistoryResponse)
            ?? new CronHistoryResponse(0, []);

        return CfResponse.Json(history, ScheduledJsonContext.Default.CronHistoryResponse);
    }

    public override async Task ScheduledAsync(CfScheduledEvent scheduledEvent, CfEnv env, CfExecutionContext ctx)
    {
        Console.WriteLine($"[ScheduledWorker] Cron '{scheduledEvent.Cron}' triggered for {scheduledEvent.ScheduledTime:O}");

        var kv = env.GetKv("CRON_LOG");
        var history = await kv.GetJsonAsync(HistoryKey, ScheduledJsonContext.Default.CronHistoryResponse)
            ?? new CronHistoryResponse(0, []);

        var runNumber = history.TotalRuns + 1;
        var runs = history.RecentRuns;
        runs.Add(new CronRunRecord(
            Cron: scheduledEvent.Cron,
            ScheduledTimeUtc: scheduledEvent.ScheduledTime.ToString("O"),
            ExecutedAtUtc: DateTimeOffset.UtcNow.ToString("O"),
            RunNumber: runNumber));

        if (runs.Count > 20)
        {
            runs.RemoveRange(0, runs.Count - 20);
        }

        var updated = new CronHistoryResponse(runNumber, runs);
        await kv.PutJsonAsync(HistoryKey, updated, ScheduledJsonContext.Default.CronHistoryResponse);
    }
}
