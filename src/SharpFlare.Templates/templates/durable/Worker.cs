#:sdk SharpFlare.Sdk@__SHARPFLARE_VERSION__
// Switch to .NET 12 NativeAOT WASI (requires a daily .NET 12 SDK):
// #:property TargetFramework=net12.0-wasi

using System.Text.Json.Serialization;
using SharpFlare;

namespace SharpFlareDurableWorker;

public sealed record CounterResponse(string Name, int Count);

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(CounterResponse))]
internal partial class AppJsonContext : JsonSerializerContext;

[DurableObject("CounterDurableObject")]
public sealed class CounterDurableObject : DurableObjectBase
{
    public override async Task<CfResponse> FetchAsync(CfRequest request)
    {
        var count = await State.Storage.GetAsync("count", AppJsonContext.Default.Int32);
        if (request.Path.EndsWith("/increment", StringComparison.Ordinal))
        {
            count++;
            await State.Storage.PutAsync("count", count, AppJsonContext.Default.Int32);
        }
        return CfResponse.Json(new CounterResponse(State.Id.Name ?? State.Id.ToString(), count), AppJsonContext.Default.CounterResponse);
    }
}

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        var ns = env.GetDurableObject("COUNTERS");
        var name = request.GetQuery("name") ?? "default";
        var stub = ns.GetByName(name);
        return stub.FetchAsync(request);
    }
}
