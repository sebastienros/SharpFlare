using System.Text.Json.Serialization;
using SharpFlare;
using SharpFlare.Bindings;

namespace StorageWorker;

public sealed record KvListDto(List<string> Keys, bool Complete);
public sealed record R2ListDto(List<string> Keys, bool Truncated);
public sealed record NoteInput(string Title, string Body);
public sealed record NoteRow(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("body")] string Body);
public sealed record NotesListDto(List<NoteRow> Notes);

[JsonSerializable(typeof(KvListDto))]
[JsonSerializable(typeof(R2ListDto))]
[JsonSerializable(typeof(NoteInput))]
[JsonSerializable(typeof(NoteRow))]
[JsonSerializable(typeof(NotesListDto))]
internal partial class StorageJsonContext : JsonSerializerContext;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    private static readonly CfRouter Router = new CfRouter()
        // --- Workers KV ---
        .Get("/kv", async ctx =>
        {
            var kv = ctx.Env.GetKv("APP_KV");
            var list = await kv.ListAsync(prefix: ctx.GetQuery("prefix"));
            var dto = new KvListDto(list.Keys.Select(k => k.Name).ToList(), list.ListComplete);
            return CfResponse.Json(dto, StorageJsonContext.Default.KvListDto);
        })
        .Get("/kv/:key", async ctx =>
        {
            var kv = ctx.Env.GetKv("APP_KV");
            var val = await kv.GetTextAsync(ctx.GetRequiredParam("key"));
            return val is null ? CfResponse.NotFound("KV key not found") : CfResponse.OkText(val);
        })
        .Put("/kv/:key", async ctx =>
        {
            var kv = ctx.Env.GetKv("APP_KV");
            var body = await ctx.Request.TextAsync();
            await kv.PutAsync(ctx.GetRequiredParam("key"), body);
            return CfResponse.OkText("Stored in KV");
        })
        .Delete("/kv/:key", async ctx =>
        {
            var kv = ctx.Env.GetKv("APP_KV");
            await kv.DeleteAsync(ctx.GetRequiredParam("key"));
            return CfResponse.Empty(204);
        })

        // --- R2 Object Storage ---
        .Get("/r2", async ctx =>
        {
            var bucket = ctx.Env.GetBucket("APP_BUCKET");
            var list = await bucket.ListAsync(prefix: ctx.GetQuery("prefix"));
            var dto = new R2ListDto(list.Objects.Select(o => o.Key).ToList(), list.Truncated);
            return CfResponse.Json(dto, StorageJsonContext.Default.R2ListDto);
        })
        .Get("/r2/:key", async ctx =>
        {
            var bucket = ctx.Env.GetBucket("APP_BUCKET");
            var obj = await bucket.GetAsync(ctx.GetRequiredParam("key"));
            if (obj is null) return CfResponse.NotFound("R2 object not found");
            var bytes = await obj.BytesAsync();
            return CfResponse.Bytes(bytes, 200, obj.ContentType ?? "application/octet-stream")
                .WithHeader("ETag", obj.ETag);
        })
        .Put("/r2/:key", async ctx =>
        {
            var bucket = ctx.Env.GetBucket("APP_BUCKET");
            var bytes = await ctx.Request.BytesAsync();
            var contentType = ctx.Request.Headers.Get("content-type") ?? "application/octet-stream";
            var info = await bucket.PutAsync(ctx.GetRequiredParam("key"), bytes, new CfR2PutOptions
            {
                ContentType = contentType,
                CustomMetadata = new Dictionary<string, string> { ["uploadedBy"] = "SharpFlare" },
            });
            return CfResponse.OkText($"Uploaded {info?.Key} ({info?.Size} bytes)");
        })
        .Delete("/r2/:key", async ctx =>
        {
            var bucket = ctx.Env.GetBucket("APP_BUCKET");
            await bucket.DeleteAsync(ctx.GetRequiredParam("key"));
            return CfResponse.Empty(204);
        })

        // --- D1 SQL Database ---
        .Post("/d1/init", async ctx =>
        {
            var db = ctx.Env.GetD1("APP_DB");
            await db.ExecAsync("CREATE TABLE IF NOT EXISTS notes (id INTEGER PRIMARY KEY AUTOINCREMENT, title TEXT NOT NULL, body TEXT NOT NULL)");
            return CfResponse.OkText("D1 schema initialized");
        })
        .Get("/d1/notes", async ctx =>
        {
            var db = ctx.Env.GetD1("APP_DB");
            var result = await db.Prepare("SELECT id, title, body FROM notes ORDER BY id ASC").AllAsync();
            var notes = result.DeserializeResults(StorageJsonContext.Default.NoteRow);
            return CfResponse.Json(new NotesListDto(notes), StorageJsonContext.Default.NotesListDto);
        })
        .Post("/d1/notes", async ctx =>
        {
            var input = await ctx.Request.JsonAsync(StorageJsonContext.Default.NoteInput);
            if (input is null) return CfResponse.BadRequest("Invalid note JSON");

            var db = ctx.Env.GetD1("APP_DB");
            var run = await db.Prepare("INSERT INTO notes (title, body) VALUES (?, ?)")
                .Bind(input.Title, input.Body)
                .RunAsync();
            return CfResponse.Text($"Inserted note #{run.Meta.LastRowId}", 201);
        });

    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Router.RunAsync(request, env, ctx);
}
