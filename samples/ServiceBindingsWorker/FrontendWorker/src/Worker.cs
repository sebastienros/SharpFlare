using SharpFlare;
using SharpFlare.Bindings;

namespace FrontendWorker;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Get("/quote", async ctx =>
        {
            var backend = ctx.Env.GetService("BACKEND");
            var res = await backend.FetchAsync("https://backend.internal/api/quote");
            var body = await res.TextAsync();
            return CfResponse.Json(body, res.Status).WithHeader("X-Gateway", "SharpFlare-Frontend");
        })
        .Post("/shout", async ctx =>
        {
            var text = await ctx.Request.TextAsync();
            var backend = ctx.Env.GetService("BACKEND");
            var res = await backend.FetchAsync("https://backend.internal/api/uppercase", new CfFetchInit
            {
                Method = "POST",
                TextBody = text,
            });
            return CfResponse.OkText(await res.TextAsync());
        })
        .Get("/ws", ctx =>
        {
            var upgrade = ctx.Request.Headers.Get("Upgrade");
            if (!string.Equals(upgrade, "websocket", StringComparison.OrdinalIgnoreCase))
            {
                return CfResponse.Error("Expected Upgrade: websocket", 426);
            }

            var pair = CfWebSocketPair.Create();
            pair.Server.Accept();
            pair.Server.OnMessage((text, bytes) =>
            {
                if (text is not null)
                {
                    pair.Server.Send($"[SharpFlare Echo] {text}");
                }
                else if (bytes is not null)
                {
                    pair.Server.Send(bytes);
                }
            });

            return CfResponse.WebSocketUpgrade(pair.Client);
        })
        .Get("/", _ => CfResponse.OkText("Frontend Worker: GET /quote (service binding), POST /shout (service binding), GET /ws (WebSocket echo)"));

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
