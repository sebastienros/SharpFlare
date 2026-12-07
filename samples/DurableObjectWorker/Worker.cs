using System.Text.Json.Serialization;
using SharpFlare;

namespace DurableObjectWorker;

public sealed record CounterState(string Id, int Value, int AlarmCount, string? LastAlarmUtc);

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(CounterState))]
internal partial class DurableJsonContext : JsonSerializerContext;

[DurableObject("CounterDurableObject")]
public sealed class CounterDurableObject : DurableObjectBase
{
    private const string ValueKey = "value";
    private const string AlarmCountKey = "alarmCount";
    private const string LastAlarmKey = "lastAlarmUtc";

    public override async Task<CfResponse> FetchAsync(CfRequest request)
    {
        var value = await State.Storage.GetAsync(ValueKey, DurableJsonContext.Default.Int32);
        var alarmCount = await State.Storage.GetAsync(AlarmCountKey, DurableJsonContext.Default.Int32);
        var lastAlarm = await State.Storage.GetStringAsync(LastAlarmKey);

        if (request.Path.EndsWith("/increment", StringComparison.Ordinal))
        {
            value++;
            await State.Storage.PutAsync(ValueKey, value, DurableJsonContext.Default.Int32);
        }
        else if (request.Path.EndsWith("/decrement", StringComparison.Ordinal))
        {
            value--;
            await State.Storage.PutAsync(ValueKey, value, DurableJsonContext.Default.Int32);
        }
        else if (request.Path.EndsWith("/reset", StringComparison.Ordinal))
        {
            value = 0;
            await State.Storage.PutAsync(ValueKey, value, DurableJsonContext.Default.Int32);
        }
        else if (request.Path.EndsWith("/schedule-alarm", StringComparison.Ordinal))
        {
            await State.Storage.SetAlarmAfterAsync(TimeSpan.FromMilliseconds(250));
        }

        var state = new CounterState(State.Id.ToString(), value, alarmCount, lastAlarm);
        return CfResponse.Json(state, DurableJsonContext.Default.CounterState);
    }

    public override async Task AlarmAsync()
    {
        var alarmCount = await State.Storage.GetAsync(AlarmCountKey, DurableJsonContext.Default.Int32);
        alarmCount++;
        await State.Storage.PutAsync(AlarmCountKey, alarmCount, DurableJsonContext.Default.Int32);
        await State.Storage.PutStringAsync(LastAlarmKey, DateTimeOffset.UtcNow.ToString("O"));
        Console.WriteLine($"[CounterDurableObject] Alarm #{alarmCount} fired for {State.Id}");
    }
}

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Any("/counter/:name/*action", ctx =>
        {
            var ns = ctx.Env.GetDurableObject("COUNTERS");
            var name = ctx.GetRequiredParam("name");
            var stub = ns.GetByName(name);
            return stub.FetchAsync(ctx.Request);
        })
        .Get("/", _ => CfResponse.OkText("Use /counter/<name>/value, /increment, /decrement, /reset, or /schedule-alarm"));

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
