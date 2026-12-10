using System.Text.Json.Serialization;
using SharpFlare;

namespace BackendWorker;

public sealed record BackendQuote(string Service, string Quote, string Author);

[JsonSerializable(typeof(BackendQuote))]
internal partial class BackendJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Get("/api/quote", _ => CfResponse.Json(
            new BackendQuote("sharpflare-backend-worker", "Small Wasm, edge speed, C# ergonomics.", "SharpFlare"),
            BackendJsonContext.Default.BackendQuote))
        .Post("/api/uppercase", async ctx =>
        {
            var text = await ctx.Request.TextAsync();
            return CfResponse.OkText(text.ToUpperInvariant());
        });

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
