using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SharpFlare.Testing;
using Xunit;

namespace SharpFlare.Tests;

[CollectionDefinition("StaticCfJson", DisableParallelization = true)]
public sealed class StaticCfJsonCollection;

public sealed record TestHttpDto(string Name, int Count);

[JsonSerializable(typeof(TestHttpDto))]
internal partial class TestHttpJsonContext : JsonSerializerContext;

[Collection("StaticCfJson")]
public class CfHttpAndRouterTests : IDisposable
{
    public void Dispose() => CfJson.Reset();

    [Fact]
    public async Task CfRequest_QueryFirstWins_And_QueryAllMultiValue_AreConsistent()
    {
        using var req = TestCfRequest.Get("https://example.com/search?tag=alpha&tag=beta&empty=");

        Assert.Equal("alpha", req.GetQuery("tag"));
        Assert.Equal("alpha", req.Query["tag"]);
        Assert.Equal(["alpha", "beta"], req.GetQueryValues("tag"));
        Assert.Equal(["alpha", "beta"], req.QueryAll["tag"]);
        Assert.Equal(string.Empty, req.GetQuery("empty"));
        Assert.Null(req.GetQuery("missing"));
        Assert.Empty(req.GetQueryValues("missing"));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task CfRequest_And_CfResponse_CookiesAndHeaders_RoundTrip()
    {
        var reqHeaders = new CfHeaders();
        reqHeaders.Set("Cookie", "session=abc123; prefs=\"dark-mode\"; theme=light");
        using var req = TestCfRequest.Get("https://example.com/", headers: reqHeaders);

        Assert.Equal("abc123", req.GetCookie("session"));
        Assert.Equal("dark-mode", req.GetCookie("prefs"));
        Assert.Equal("light", req.GetCookie("theme"));
        Assert.Null(req.GetCookie("none"));

        using var res = CfResponse.OkText("ok")
            .WithCookie("sid", "token+1", new CfCookieOptions { Path = "/api", HttpOnly = true, Secure = true, SameSite = CfSameSiteMode.Strict })
            .DeleteCookie("old", path: "/");

        var setCookies = res.Headers.GetSetCookie();
        Assert.Equal(2, setCookies.Count);
        Assert.Contains("sid=token%2B1; Path=/api; HttpOnly; Secure; SameSite=Strict", setCookies);
        Assert.Contains(setCookies, c => c.StartsWith("old=; Path=/; Expires=Thu, 01 Jan 1970", StringComparison.Ordinal) && c.Contains("Max-Age=0"));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task CfRequest_FormDataAsync_ReadsFieldsAndLazyFiles()
    {
        using var req = TestCfRequest.PostForm(
            "https://example.com/upload",
            fields: [new("title", "Report"), new("tag", "a"), new("tag", "b")],
            files: [new FakeFormFile("attachment", "hello.txt", Encoding.UTF8.GetBytes("file-payload"), "text/plain")]);

        using var form = await req.FormDataAsync();
        Assert.Equal("Report", form.GetField("title"));
        Assert.Equal(["a", "b"], form.GetFields("tag"));

        var file = form.GetFile("attachment");
        Assert.NotNull(file);
        Assert.Equal("hello.txt", file!.FileName);
        Assert.Equal("text/plain", file.ContentType);
        Assert.Equal(12, file.Size);
        Assert.Equal("file-payload", await file.TextAsync());
    }

    [Fact]
    public async Task CfJson_ConfigureAndReset_EnablesExplicitlessJsonMethods()
    {
        CfJson.Reset();
        Assert.Throws<SharpFlareException>(() => CfResponse.Json(new TestHttpDto("x", 1)));

        CfJson.Configure(TestHttpJsonContext.Default);
        using var res = CfResponse.Json(new TestHttpDto("worker", 7), 201);
        Assert.Equal(201, res.Status);

        var parsed = await res.JsonAsync<TestHttpDto>();
        Assert.Equal(new TestHttpDto("worker", 7), parsed);

        using var req = TestCfRequest.PostJson("https://example.com/dto", new TestHttpDto("in", 9));
        var decoded = await req.JsonAsync<TestHttpDto>();
        Assert.Equal(new TestHttpDto("in", 9), decoded);
    }

    [Fact]
    public async Task CfRouter_HeadFallback_ExplicitHead_And_405AllowHeader()
    {
        var router = new CfRouter()
            .Get("/items", ctx => CfResponse.OkText("GET-BODY").WithHeader("X-Items", "42"))
            .Post("/items", _ => CfResponse.Text("created", 201))
            .Head("/explicit", _ => CfResponse.Empty(204).WithHeader("X-Head", "custom"))
            .Get("/explicit", _ => CfResponse.OkText("SHOULD-NOT-RUN"));

        using var env = new FakeCfEnv().Build();
        using var ctx = new FakeCfExecutionContext().Build();

        using var headFallback = await router.RunAsync(TestCfRequest.Create("https://example.com/items", "HEAD"), env, ctx);
        Assert.Equal(200, headFallback.Status);
        Assert.Equal("42", headFallback.Headers.Get("X-Items"));
        Assert.Equal(string.Empty, await headFallback.TextAsync());

        using var explicitHead = await router.RunAsync(TestCfRequest.Create("https://example.com/explicit", "HEAD"), env, ctx);
        Assert.Equal(204, explicitHead.Status);
        Assert.Equal("custom", explicitHead.Headers.Get("X-Head"));

        using var methodNotAllowed = await router.RunAsync(TestCfRequest.Delete("https://example.com/items"), env, ctx);
        Assert.Equal(405, methodNotAllowed.Status);
        Assert.Equal("GET, HEAD, POST", methodNotAllowed.Headers.Get("Allow"));
    }

    [Fact]
    public async Task CfRouter_UseCors_And_AuthMiddleware_BehaveCorrectly()
    {
        var router = new CfRouter()
            .UseCors(new CfCorsOptions { AllowedOrigins = ["https://app.example.com"], AllowCredentials = true })
            .Use(CfAuthMiddleware.BearerToken(c => c.Env.TryGetSecret("TOKEN")))
            .Get("/me", _ => CfResponse.OkText("secret-ok"));

        using var env = new FakeCfEnv().WithSecret("TOKEN", "super-secret").Build();
        using var ctx = new FakeCfExecutionContext().Build();

        // Preflight OPTIONS short-circuits before auth
        var preHeaders = new CfHeaders().SetReturn("Origin", "https://app.example.com");
        preHeaders.Set("Access-Control-Request-Method", "GET");
        using var preflight = await router.RunAsync(
            TestCfRequest.Create("https://api.example.com/me", "OPTIONS", preHeaders), env, ctx);
        Assert.Equal(204, preflight.Status);
        Assert.Equal("https://app.example.com", preflight.Headers.Get("Access-Control-Allow-Origin"));
        Assert.Equal("true", preflight.Headers.Get("Access-Control-Allow-Credentials"));
        Assert.Equal("Origin", preflight.Headers.Get("Vary"));

        // Invalid Bearer -> 401 + CORS header applied
        var unauthHeaders = new CfHeaders().SetReturn("Origin", "https://app.example.com").SetReturn("Authorization", "Bearer wrong");
        using var denied = await router.RunAsync(TestCfRequest.Get("https://api.example.com/me", unauthHeaders), env, ctx);
        Assert.Equal(401, denied.Status);
        Assert.Equal("https://app.example.com", denied.Headers.Get("Access-Control-Allow-Origin"));

        // Valid Bearer -> 200
        var okHeaders = new CfHeaders().SetReturn("Authorization", "Bearer super-secret");
        using var allowed = await router.RunAsync(TestCfRequest.Get("https://api.example.com/me", okHeaders), env, ctx);
        Assert.Equal(200, allowed.Status);
        Assert.Equal("secret-ok", await allowed.TextAsync());

        // ApiKey unconfigured -> 503
        var apiKeyRouter = new CfRouter()
            .Use(CfAuthMiddleware.ApiKey("X-Api-Key", c => c.Env.TryGetSecret("MISSING")))
            .Get("/admin", _ => CfResponse.OkText("ok"));
        using var noSecret = await apiKeyRouter.RunAsync(TestCfRequest.Get("https://api.example.com/admin"), env, ctx);
        Assert.Equal(503, noSecret.Status);
    }

    [Fact]
    public void CfLogger_FiltersBelowMinimumLevel_And_FormatsJsonRecord()
    {
        var records = new List<(CfLogLevel Level, string Line)>();
        var logger = new CfLogger("Orders", CfLogLevel.Warning, (lvl, line) => records.Add((lvl, line)));

        logger.Info("ignored info");
        logger.Error("boom", new InvalidOperationException("bad state"), ("orderId", 42), ("retryable", false));

        Assert.Single(records);
        Assert.Equal(CfLogLevel.Error, records[0].Level);
        using var doc = JsonDocument.Parse(records[0].Line);
        var root = doc.RootElement;
        Assert.Equal("error", root.GetProperty("level").GetString());
        Assert.Equal("Orders", root.GetProperty("category").GetString());
        Assert.Equal("boom", root.GetProperty("message").GetString());
        Assert.Equal(42, root.GetProperty("properties").GetProperty("orderId").GetInt32());
        Assert.False(root.GetProperty("properties").GetProperty("retryable").GetBoolean());
        Assert.Equal("bad state", root.GetProperty("exception").GetProperty("message").GetString());
    }
}

file static class TestHeaderExtensions
{
    public static CfHeaders SetReturn(this CfHeaders headers, string name, string value)
    {
        headers.Set(name, value);
        return headers;
    }
}
