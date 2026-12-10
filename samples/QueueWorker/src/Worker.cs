using System.Text.Json.Serialization;
using SharpFlare;

namespace QueueWorker;

public sealed record JobPayload(string JobId, string Action, string Data);
public sealed record ProcessedJob(string MessageId, string Queue, string JobId, string Action, string Data, string ProcessedAtUtc);
public sealed record ProcessedList(List<ProcessedJob> Jobs);

[JsonSerializable(typeof(JobPayload))]
[JsonSerializable(typeof(ProcessedJob))]
[JsonSerializable(typeof(ProcessedList))]
internal partial class QueueJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private const string ProcessedKey = "jobs:processed";

    private static readonly CfRouter Router = new CfRouter()
        .Post("/enqueue", async ctx =>
        {
            var job = await ctx.Request.JsonAsync(QueueJsonContext.Default.JobPayload);
            if (job is null) return CfResponse.BadRequest("Expected JSON body: { JobId, Action, Data }");

            var queue = ctx.Env.GetQueue("JOBS_QUEUE");
            await queue.SendJsonAsync(job, QueueJsonContext.Default.JobPayload);
            return CfResponse.Text($"Enqueued job {job.JobId}", 202);
        })
        .Get("/processed", async ctx =>
        {
            var kv = ctx.Env.GetKv("PROCESSED_KV");
            var list = await kv.GetJsonAsync(ProcessedKey, QueueJsonContext.Default.ProcessedList)
                ?? new ProcessedList([]);
            return CfResponse.Json(list, QueueJsonContext.Default.ProcessedList);
        })
        .Get("/", _ => CfResponse.OkText("POST /enqueue to send a job, GET /processed to inspect processed jobs."));

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);

    public override async Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx)
    {
        var kv = env.GetKv("PROCESSED_KV");
        var current = await kv.GetJsonAsync(ProcessedKey, QueueJsonContext.Default.ProcessedList)
            ?? new ProcessedList([]);

        foreach (var message in batch.Messages)
        {
            var payload = message.DeserializeBody(QueueJsonContext.Default.JobPayload);
            if (payload is not null)
            {
                current.Jobs.Add(new ProcessedJob(
                    MessageId: message.Id,
                    Queue: batch.Queue,
                    JobId: payload.JobId,
                    Action: payload.Action,
                    Data: payload.Data,
                    ProcessedAtUtc: DateTimeOffset.UtcNow.ToString("O")));
            }
            message.Ack();
        }

        await kv.PutJsonAsync(ProcessedKey, current, QueueJsonContext.Default.ProcessedList);
    }
}
