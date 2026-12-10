#:sdk SharpFlare.Sdk@__SHARPFLARE_VERSION__
// Switch to .NET 12 NativeAOT WASI (requires a daily .NET 12 SDK):
// #:property TargetFramework=net12.0-wasi

using System.Text.Json.Serialization;
using SharpFlare;

namespace SharpFlareHttpWorker;

public sealed record HelloPayload(string Message, string Method, string Path, string? Environment);

[JsonSerializable(typeof(HelloPayload))]
internal partial class AppJsonContext : JsonSerializerContext;

[Worker(JsonContext = typeof(AppJsonContext))]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Get("/", ctx =>
        {
            var envName = ctx.Env.TryGetVar("ENVIRONMENT") ?? "development";
            var payload = new HelloPayload("Hello from SharpFlare!", ctx.Request.Method, ctx.Request.Path, envName);
            return CfResponse.Json(payload);
        })
        .Get("/hello/:name", ctx =>
        {
            var name = ctx.GetRequiredParam("name");
            return CfResponse.OkText($"Hello, {name}!");
        });

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
