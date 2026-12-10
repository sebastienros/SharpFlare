using System.Diagnostics;
using System.Text.Json.Serialization;
using SharpFlare;

namespace BenchCSharpWorker;

public sealed record JsonInput(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("values")] int[] Values);

public sealed record JsonOutput(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("reversed")] string Reversed,
    [property: JsonPropertyName("sum")] long Sum,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("runtime")] string Runtime);

public sealed record ComputeOutput(
    [property: JsonPropertyName("limit")] int Limit,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("sum")] long Sum,
    [property: JsonPropertyName("runtime")] string Runtime);

[JsonSerializable(typeof(JsonInput))]
[JsonSerializable(typeof(JsonOutput))]
[JsonSerializable(typeof(ComputeOutput))]
internal partial class BenchJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
#if SHARPFLARE_WASI
    private const string RuntimeName = "csharp-dotnet12-wasi";
#else
    private const string RuntimeName = "csharp-netwasm";
#endif

    private static (int Count, long Sum) SievePrimes(int limit)
    {
        if (limit < 2) return (0, 0);
        var isComposite = new byte[limit + 1];
        for (var p = 2; p * p <= limit; p++)
        {
            if (isComposite[p] == 0)
            {
                for (var m = p * p; m <= limit; m += p)
                {
                    isComposite[m] = 1;
                }
            }
        }
        var count = 0;
        long sum = 0;
        for (var i = 2; i <= limit; i++)
        {
            if (isComposite[i] == 0)
            {
                count++;
                sum += i;
            }
        }
        return (count, sum);
    }

    private static readonly CfRouter Router = new CfRouter()
        .Use(async (ctx, next) =>
        {
            var start = Stopwatch.GetTimestamp();
            var response = await next(ctx);
            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            return response.WithHeader("server-timing", $"handler;dur={elapsedMs:F3}");
        })
        .Get("/plaintext", _ => CfResponse.OkText("Hello, World!"))
        .Post("/json", async ctx =>
        {
            var input = await ctx.Request.JsonAsync(BenchJsonContext.Default.JsonInput);
            if (input is null) return CfResponse.BadRequest("Invalid JSON");

            var chars = input.Message.ToCharArray();
            Array.Reverse(chars);
            long sum = 0;
            foreach (var v in input.Values) sum += v;

            var output = new JsonOutput(input.Id, new string(chars), sum, input.Values.Length, RuntimeName);
            return CfResponse.Json(output, BenchJsonContext.Default.JsonOutput);
        })
        .Get("/compute", ctx =>
        {
            var n = int.TryParse(ctx.GetQuery("n"), out var parsed) ? Math.Clamp(parsed, 2, 500_000) : 50_000;
            var (count, sum) = SievePrimes(n);
            return CfResponse.Json(new ComputeOutput(n, count, sum, RuntimeName), BenchJsonContext.Default.ComputeOutput);
        })
        .Put("/kv/:key", async ctx =>
        {
            var kv = ctx.Env.GetKv("BENCH_KV");
            var body = await ctx.Request.TextAsync();
            await kv.PutAsync(ctx.GetRequiredParam("key"), body);
            return CfResponse.OkText("ok");
        })
        .Get("/kv/:key", async ctx =>
        {
            var kv = ctx.Env.GetKv("BENCH_KV");
            var val = await kv.GetTextAsync(ctx.GetRequiredParam("key"));
            return val is null ? CfResponse.NotFound("not found") : CfResponse.OkText(val);
        });

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
