using System.Text;
using System.Text.Json.Serialization;
using SharpFlare;

namespace HelloWorker;

public sealed record WorkerInfo(
    string Runtime,
    string Environment,
    bool HasApiSecret,
    string Method,
    string Path,
    string? Colo,
    string? Country,
    string[] Bindings);

public sealed record EchoInput(string Message);
public sealed record EchoOutput(string Received, int Length, string Reversed, string? Tag);

[JsonSerializable(typeof(WorkerInfo))]
[JsonSerializable(typeof(EchoInput))]
[JsonSerializable(typeof(EchoOutput))]
internal partial class HelloJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        .Use(async (ctx, next) =>
        {
            var response = await next(ctx);
            return response.WithHeader("X-Powered-By", "SharpFlare/NetWasm");
        })
        .Get("/", ctx =>
        {
            var info = new WorkerInfo(
                Runtime: "SharpFlare (.NET / NetWasm)",
                Environment: ctx.Env.TryGetVar("ENVIRONMENT") ?? "unknown",
                HasApiSecret: ctx.Env.TryGetSecret("API_SECRET") is not null,
                Method: ctx.Request.Method,
                Path: ctx.Request.Path,
                Colo: ctx.Request.Cf?.Colo,
                Country: ctx.Request.Cf?.Country,
                Bindings: ctx.Env.GetBindingNames());

            // Schedule a non-blocking background task via ctx.WaitUntil
            ctx.ExecutionContext.WaitUntil(LogRequestAsync(ctx.Request.Method, ctx.Request.Path));

            return CfResponse.Json(info, HelloJsonContext.Default.WorkerInfo);
        })
        .Get("/hello/:name", ctx =>
        {
            var name = ctx.GetRequiredParam("name");
            var greeting = ctx.GetQuery("greeting") ?? "Hello";
            return CfResponse.OkText($"{greeting}, {name} from C# on Cloudflare Workers!");
        })
        .Get("/secret-check", ctx =>
        {
            var expected = ctx.Env.TryGetSecret("API_SECRET");
            if (string.IsNullOrEmpty(expected))
            {
                return CfResponse.Error("API_SECRET is not configured.", 503);
            }
            var provided = ctx.Request.Headers.Get("X-Api-Key");
            return string.Equals(provided, expected, StringComparison.Ordinal)
                ? CfResponse.OkText("Authorized")
                : CfResponse.Unauthorized("Invalid or missing X-Api-Key header.");
        })
        .Post("/echo", async ctx =>
        {
            var input = await ctx.Request.JsonAsync(HelloJsonContext.Default.EchoInput);
            if (input is null)
            {
                return CfResponse.BadRequest("Expected JSON body: { \"Message\": \"...\" }");
            }

            var chars = input.Message.ToCharArray();
            Array.Reverse(chars);
            var output = new EchoOutput(input.Message, input.Message.Length, new string(chars), ctx.GetQuery("tag"));
            return CfResponse.Json(output, HelloJsonContext.Default.EchoOutput);
        })
        .Get("/bytes", _ => CfResponse.Bytes(Encoding.UTF8.GetBytes("SharpFlare binary payload"), 200, "application/octet-stream"))
        .Get("/files/*filepath", ctx => CfResponse.OkText($"Wildcard path: {ctx.GetParam("filepath")}"));

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);

    private static async Task LogRequestAsync(string method, string path)
    {
        await Task.Yield();
        Console.WriteLine($"[WaitUntil] Handled {method} {path}");
    }
}
