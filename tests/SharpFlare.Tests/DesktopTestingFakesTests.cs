using System.Text;
using SharpFlare.Bindings;
using SharpFlare.Testing;
using Xunit;

namespace SharpFlare.Tests;

public class DesktopTestingFakesTests
{
    private sealed class TestCounterDo : DurableObjectBase
    {
        public override async Task<CfResponse> FetchAsync(CfRequest request)
        {
            if (request.Path == "/inc")
            {
                var raw = await State.Storage.GetRawJsonAsync("count");
                var current = raw is null ? 0L : long.Parse(raw);
                current++;
                await State.Storage.PutRawJsonAsync("count", current.ToString());
                _ = State.Storage.Sql.Exec("INSERT INTO events(kind) VALUES (?)", "inc");
                return CfResponse.OkText(current.ToString());
            }
            return CfResponse.NotFound();
        }

        public override Task AlarmAsync()
            => State.Storage.PutStringAsync("alarmed", "yes");

        public Task<string?> GetAlarmedAsync()
            => State.Storage.GetStringAsync("alarmed");
    }

    [Fact]
    public async Task FakeCfEnv_And_FakeCfExecutionContext_CaptureVarsWaitUntilAndKv()
    {
        var kv = new FakeCfKvNamespace();
        kv.PutText("k1", "v1", metadataJson: "{\"v\":1}");
        kv.PutText("k2", "v2");

        using var env = new FakeCfEnv()
            .WithVar("MODE", "test")
            .WithSecret("KEY", "sec")
            .WithKv("KV", kv)
            .Build();

        var fakeCtx = new FakeCfExecutionContext();
        using var ctx = fakeCtx.Build();

        var done = false;
        ctx.WaitUntil(Task.Run(async () =>
        {
            await Task.Delay(10);
            done = true;
        }));
        await fakeCtx.DrainWaitUntilAsync();

        Assert.True(done);
        Assert.Equal("test", env.GetVar("MODE"));
        Assert.Equal("sec", env.GetSecret("KEY"));

        var kvBinding = env.GetKv("KV");
        var metaVal = await kvBinding.GetWithMetadataAsync("k1");
        Assert.Equal("v1", metaVal.Value);
        Assert.Equal(1, metaVal.Metadata!.Value.GetProperty("v").GetInt32());

        var listed = await kvBinding.ListAsync(prefix: "k", limit: 1);
        Assert.Single(listed.Keys);
        Assert.False(listed.ListComplete);
        Assert.NotNull(listed.Cursor);
    }

    [Fact]
    public async Task FakeCfR2Bucket_SupportsRange_ConditionalOnlyIf_And_FromR2Object()
    {
        var bucket = new FakeCfR2Bucket();
        using var env = new FakeCfEnv().WithBucket("ASSETS", bucket).Build();
        var r2 = env.GetBucket("ASSETS");

        var uploaded = await r2.PutAsync("doc.txt", "0123456789", new CfR2PutOptions { ContentType = "text/plain" });
        Assert.NotNull(uploaded);
        Assert.Equal(10, uploaded!.Size);

        using var partial = await r2.GetAsync("doc.txt", new CfR2GetOptions
        {
            Range = new CfR2Range { Offset = 2, Length = 4 },
        });
        Assert.NotNull(partial);
        Assert.True(partial!.HasBody);
        Assert.Equal("2345", await partial!.TextAsync());

        // Conditional miss -> HasBody == false -> CfResponse.FromR2Object returns 304 Not Modified
        using var notModifiedObj = await r2.GetAsync("doc.txt", new CfR2GetOptions
        {
            OnlyIf = new CfR2Conditional { EtagDoesNotMatch = uploaded.ETag },
        });
        Assert.NotNull(notModifiedObj);
        Assert.False(notModifiedObj!.HasBody);
        using var r304 = CfResponse.FromR2Object(notModifiedObj);
        Assert.Equal(304, r304.Status);

        // Zero-copy stream into HTTP response when HasBody == true
        using var hitObj = await r2.GetAsync("doc.txt");
        using var r200 = CfResponse.FromR2Object(hitObj!);
        Assert.Equal(200, r200.Status);
        Assert.Equal("0123456789", await r200.TextAsync());
    }

    [Fact]
    public async Task FakeCfD1Database_RecordsStatementsAndMatchesRules()
    {
        var d1 = new FakeCfD1Database()
            .OnRows("SELECT id, name FROM users WHERE id = ?", new Dictionary<string, object?>
            {
                ["id"] = 42L,
                ["name"] = "Grace",
            });

        using var env = new FakeCfEnv().WithD1("DB", d1).Build();
        var db = env.GetD1("DB");

        using var stmt = db.Prepare("SELECT id, name FROM users WHERE id = ?").Bind(42L);
        var result = await stmt.AllAsync();

        Assert.Single(result.Results);
        Assert.Equal("Grace", result.Results[0].GetProperty("name").GetString());
        Assert.Single(d1.ExecutedStatements);
        Assert.Equal(42L, d1.ExecutedStatements[0].Parameters[0]);
    }

    [Fact]
    public async Task FakeCfQueue_TracksSentMessagesAndIncomingAckRetry()
    {
        var queue = new FakeCfQueue();
        using var env = new FakeCfEnv().WithQueue("JOBS", queue).Build();

        await env.GetQueue("JOBS").SendTextAsync("job-payload", delaySeconds: 5);
        Assert.Single(queue.SentMessages);
        Assert.Equal("job-payload", queue.SentMessages[0].BodyText);
        Assert.Equal(5, queue.SentMessages[0].DelaySeconds);

        var msg1 = new FakeQueueIncomingMessage { TextBody = "m1" };
        var msg2 = new FakeQueueIncomingMessage { TextBody = "m2" };
        using var batch = FakeCfQueue.CreateBatch("jobs-queue", msg1, msg2);

        batch.Messages[0].Ack();
        batch.Messages[1].Retry(delaySeconds: 30);

        Assert.Equal("jobs-queue", batch.Queue);
        Assert.True(msg1.Acked);
        Assert.True(msg2.Retried);
        Assert.Equal(30, msg2.RetryDelaySeconds);
    }

    [Fact]
    public async Task FakeCfVectorizeIndex_RanksMatchesByCosineSimilarity()
    {
        var index = new FakeCfVectorizeIndex();
        using var env = new FakeCfEnv().WithVectorize("VEC", index).Build();
        var vec = env.GetVectorize("VEC");

        var upsert = await vec.UpsertAsync([
            new CfVectorizeRecord { Id = "v1", Values = [1.0, 0.0], Namespace = "docs", Metadata = new Dictionary<string, string> { ["tag"] = "math" } },
            new CfVectorizeRecord { Id = "v2", Values = [0.0, 1.0], Namespace = "docs" },
        ]);
        Assert.Equal(2, upsert.Count);

        var res = await vec.QueryAsync([0.9, 0.1], new CfVectorizeQueryOptions { TopK = 1, Namespace = "docs", ReturnMetadata = "all" });
        Assert.Single(res.Matches);
        Assert.Equal("v1", res.Matches[0].Id);
        Assert.Equal("math", res.Matches[0].Metadata!["tag"]);

        var fetched = await vec.GetByIdsAsync("v1");
        Assert.Single(fetched);
        var deleted = await vec.DeleteByIdsAsync("v1");
        Assert.Equal(["v1"], deleted.Ids);
        Assert.Equal(1, index.Count);
    }

    [Fact]
    public async Task FakeCfDurableObjectNamespace_RunsRealDoClassKvSqlAndAlarm()
    {
        var ns = FakeCfDurableObjectNamespace.For<TestCounterDo>(
            configureState: state => state.OnSqlExec("INSERT INTO events", (_, _) => new FakeD1Response { Changes = 1 }));

        using var env = new FakeCfEnv().WithDurableObject("COUNTER", ns).Build();
        var stub = env.GetDurableObject("COUNTER").GetByName("room-a");

        using var r1 = await stub.FetchAsync(TestCfRequest.Post("https://do/inc", ""));
        using var r2 = await stub.FetchAsync(TestCfRequest.Post("https://do/inc", ""));

        Assert.Equal("1", await r1.TextAsync());
        Assert.Equal("2", await r2.TextAsync());

        var fakeState = ns.GetOrCreateStateByName("room-a");
        Assert.Equal(2, fakeState.ExecutedSql.Count);

        await ns.TriggerAlarmAsync("room-a");
        var instance = (TestCounterDo)ns.GetInstanceByName("room-a");
        Assert.Equal("yes", await instance.GetAlarmedAsync());
    }

    [Fact]
    public async Task FakeCfFetch_InterceptsHttpClient_And_FakeCfCacheStoresResponses()
    {
        using var _ = FakeCfFetch.Intercept(req =>
            req.Method == "POST"
                ? CfResponse.OkText($"posted:{req.Uri.AbsolutePath}")
                : CfResponse.NotFound());

        using var http = CfFetch.CreateHttpClient(new Uri("https://service.example"));
        using var postRes = await http.PostAsync("/submit", new StringContent("payload", Encoding.UTF8, "text/plain"));
        Assert.Equal("posted:/submit", await postRes.Content.ReadAsStringAsync());

        var cacheFake = new FakeCfCache();
        using var cacheScope = cacheFake.UseAsDefault();
        await CfCache.Default.PutAsync("https://cache.example/item", CfResponse.OkText("cached-val"));

        using var cached = await CfCache.Default.MatchAsync("https://cache.example/item");
        Assert.NotNull(cached);
        Assert.Equal("cached-val", await cached!.TextAsync());
        Assert.True(await CfCache.Default.DeleteAsync("https://cache.example/item"));
        Assert.Null(await CfCache.Default.MatchAsync("https://cache.example/item"));
    }
}
