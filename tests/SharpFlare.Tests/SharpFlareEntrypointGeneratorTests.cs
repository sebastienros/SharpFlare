using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using SharpFlare.SourceGenerator;
using Xunit;

namespace SharpFlare.Tests;

public sealed class SharpFlareEntrypointGeneratorTests
{
    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        private readonly SourceText _text = SourceText.From(content, Encoding.UTF8);

        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
    }

    private sealed record GeneratorRunResult(
        string? ExportsSource,
        string? BindingsSource,
        IReadOnlyList<Diagnostic> GeneratorDiagnostics,
        IReadOnlyList<Diagnostic> CompileErrors);

    private static GeneratorRunResult RunGenerator(
        string userSource,
        params (string Path, string Content)[] additionalFiles)
        => RunGeneratorWithDefines(userSource, preprocessorSymbols: null, additionalFiles);

    private static GeneratorRunResult RunGeneratorWithDefines(
        string userSource,
        string[]? preprocessorSymbols,
        params (string Path, string Content)[] additionalFiles)
    {
        var parseOptions = preprocessorSymbols is { Length: > 0 }
            ? CSharpParseOptions.Default.WithPreprocessorSymbols(preprocessorSymbols)
            : CSharpParseOptions.Default;

        var syntaxTrees = new[]
        {
            CSharpSyntaxTree.ParseText(userSource, parseOptions),
        };

        var assemblySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!asm.IsDynamic && !string.IsNullOrEmpty(asm.Location))
            {
                assemblySet.Add(asm.Location);
            }
        }

        assemblySet.Add(typeof(WorkerEntrypoint).Assembly.Location);
        assemblySet.Add(typeof(JSObject).Assembly.Location);
        assemblySet.Add(typeof(JsonSerializerContext).Assembly.Location);

        var references = assemblySet
            .Select(path => MetadataReference.CreateFromFile(path))
            .ToArray();

        var compilation = CSharpCompilation.Create(
            "TestWorker",
            syntaxTrees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new SharpFlareEntrypointGenerator();
        var texts = additionalFiles
            .Select(f => (AdditionalText)new InMemoryAdditionalText(f.Path, f.Content))
            .ToArray();

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            additionalTexts: texts,
            parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var genDiagnostics);

        var runResult = driver.GetRunResult();
        string? exportsSource = null;
        string? bindingsSource = null;
        foreach (var tree in runResult.GeneratedTrees)
        {
            if (tree.FilePath.EndsWith("SharpFlareExports.g.cs", StringComparison.Ordinal))
            {
                exportsSource = tree.GetText().ToString();
            }
            else if (tree.FilePath.EndsWith("SharpFlareBindings.g.cs", StringComparison.Ordinal))
            {
                bindingsSource = tree.GetText().ToString();
            }
        }

        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error
                && !(d.Id == "CS1729" && d.GetMessage().Contains("JSExportAttribute", StringComparison.Ordinal)))
            .Concat(genDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
            .ToList();

        return new GeneratorRunResult(exportsSource, bindingsSource, genDiagnostics, compileErrors);
    }

    [Fact]
    public void NoAttributes_GeneratesNothing()
    {
        var res = RunGenerator("""
            namespace MyApp;
            public sealed class PlainClass { }
            """);

        Assert.Null(res.ExportsSource);
        Assert.Null(res.BindingsSource);
        Assert.Empty(res.CompileErrors);
    }

    [Fact]
    public void Worker_FetchOnly_EmitsOnlyFetchExport()
    {
        var res = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class HttpWorker : WorkerEntrypoint
            {
                public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
                    => Task.FromResult(CfResponse.OkText("ok"));
            }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("#pragma warning disable CA1416", res.ExportsSource);
        Assert.Contains("private static readonly global::MyApp.HttpWorker _worker = new();", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_fetch\")]", res.ExportsSource);
        Assert.Contains("cfCtx.DisposeAfterTurn(", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_scheduled", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_queue", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_tail", res.ExportsSource);
    }

    [Fact]
    public void Worker_ScheduledOnly_EmitsOnlyScheduledExport()
    {
        var res = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class CronWorker : WorkerEntrypoint
            {
                public override Task ScheduledAsync(CfScheduledEvent evt, CfEnv env, CfExecutionContext ctx)
                    => Task.CompletedTask;
            }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_scheduled\")]", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_fetch", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_queue", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_tail", res.ExportsSource);
    }

    [Fact]
    public void Worker_AllHandlers_EmitsAllFourExports()
    {
        var res = RunGenerator("""
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class MultiWorker : WorkerEntrypoint
            {
                public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx) => Task.FromResult(CfResponse.OkText("ok"));
                public override Task ScheduledAsync(CfScheduledEvent evt, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
                public override Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
                public override Task TailAsync(IReadOnlyList<CfTailItem> events, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
            }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_fetch\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_scheduled\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_queue\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_tail\")]", res.ExportsSource);
    }

    [Fact]
    public void Worker_NoOverrides_FallsBackToFetchExport()
    {
        var res = RunGenerator("""
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class EmptyWorker : WorkerEntrypoint { }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_fetch\")]", res.ExportsSource);
    }

    [Fact]
    public void Worker_InheritedOverrideFromBaseClass_IsDetected()
    {
        var res = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            public abstract class BaseQueueWorker : WorkerEntrypoint
            {
                public override Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
            }

            [Worker]
            public sealed class ConcreteQueueWorker : BaseQueueWorker { }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_queue\")]", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_fetch", res.ExportsSource);
    }

    [Fact]
    public void DurableObject_AllHandlersAndCustomName_EmitsExpectedExports()
    {
        var res = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [DurableObject("ChatRoom")]
            public sealed class RoomObject : DurableObjectBase
            {
                public override Task<CfResponse> FetchAsync(CfRequest request) => Task.FromResult(CfResponse.OkText("ok"));
                public override Task AlarmAsync() => Task.CompletedTask;
                public override Task WebSocketMessageAsync(CfWebSocket ws, string? text, byte[]? bytes) => Task.CompletedTask;
                public override Task WebSocketCloseAsync(CfWebSocket ws, int code, string reason, bool wasClean) => Task.CompletedTask;
                public override Task WebSocketErrorAsync(CfWebSocket ws, string error) => Task.CompletedTask;
            }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_create_ChatRoom\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_release_ChatRoom\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_fetch_ChatRoom\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_alarm_ChatRoom\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_ws_message_ChatRoom\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_ws_close_ChatRoom\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_ws_error_ChatRoom\")]", res.ExportsSource);
        Assert.Contains("new global::MyApp.RoomObject()", res.ExportsSource);
    }

    [Fact]
    public void DurableObject_DefaultNameAndFetchOnly_OmitsUnusedHandlers()
    {
        var res = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [DurableObject]
            public sealed class Counter : DurableObjectBase
            {
                public override Task<CfResponse> FetchAsync(CfRequest request) => Task.FromResult(CfResponse.OkText("ok"));
            }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_create_Counter\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_release_Counter\")]", res.ExportsSource);
        Assert.Contains("[JSExport(\"sharpflare_do_fetch_Counter\")]", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_do_alarm_Counter", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_do_ws_message_Counter", res.ExportsSource);
    }

    [Fact]
    public void Worker_WithJsonContext_EmitsModuleInitializerCallingAddResolver()
    {
        var res = RunGenerator("""
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            public sealed record PingDto(string Pong);

            internal sealed partial class AppJsonContext : JsonSerializerContext
            {
                private AppJsonContext() : base(null) { }
                public static AppJsonContext Default { get; } = null!;
                protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(System.Type type) => null;
            }

            [Worker(JsonContext = typeof(AppJsonContext))]
            public sealed class JsonWorker : WorkerEntrypoint
            {
                public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
                    => Task.FromResult(CfResponse.OkText("ok"));
            }
            """);

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.ExportsSource);
        Assert.Contains("static SharpFlareExports()", res.ExportsSource);
        Assert.Contains("CfJson.AddResolver(global::MyApp.AppJsonContext.Default);", res.ExportsSource);
    }

    [Fact]
    public void Diagnostics_SF0001_MultipleWorkers_ReportsError()
    {
        var res = RunGenerator("""
            using SharpFlare;

            namespace MyApp;

            [Worker] public sealed class WorkerA : WorkerEntrypoint { }
            [Worker] public sealed class WorkerB : WorkerEntrypoint { }
            """);

        Assert.Contains(res.GeneratorDiagnostics, d => d.Id == "SF0001" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Diagnostics_SF0002_And_SF0003_InvalidBaseClasses_ReportErrors()
    {
        var res = RunGenerator("""
            using SharpFlare;

            namespace MyApp;

            [Worker] public sealed class BadWorker { }
            [DurableObject] public sealed class BadDo { }
            """);

        Assert.Contains(res.GeneratorDiagnostics, d => d.Id == "SF0002" && d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(res.GeneratorDiagnostics, d => d.Id == "SF0003" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Diagnostics_SF0004_AbstractOrMissingCtor_ReportsError()
    {
        var res = RunGenerator("""
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public abstract class AbstractWorker : WorkerEntrypoint { }

            [DurableObject]
            public sealed class ParameterizedDo : DurableObjectBase
            {
                public ParameterizedDo(int x) { }
            }
            """);

        Assert.Equal(2, res.GeneratorDiagnostics.Count(d => d.Id == "SF0004" && d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Diagnostics_SF0005_InvalidAndDuplicateDurableObjectExportNames_ReportErrors()
    {
        var res = RunGenerator("""
            using SharpFlare;

            namespace MyApp;

            [DurableObject("bad-name")]
            public sealed class DoInvalid : DurableObjectBase { }

            [DurableObject("Room")]
            public sealed class DoOne : DurableObjectBase { }

            [DurableObject("Room")]
            public sealed class DoTwo : DurableObjectBase { }
            """);

        Assert.Equal(2, res.GeneratorDiagnostics.Count(d => d.Id == "SF0005" && d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Diagnostics_SF0006_NonOverridingHandler_ReportsWarning()
    {
        var res = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class MyWorker : WorkerEntrypoint
            {
                public Task<CfResponse> FetchAsync(CfRequest request, CfEnv env) => Task.FromResult(CfResponse.OkText("ok"));
            }
            """);

        Assert.Contains(res.GeneratorDiagnostics, d => d.Id == "SF0006" && d.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public void WranglerConfig_GeneratesTypedEnvAndChecksSF0007ForDurableObjects()
    {
        const string wranglerJsonc = """
            {
              // Comments and https:// URLs inside strings must parse accurately!
              "name": "my-worker",
              /* multi-line
                 comment */
              "vars": {
                "PUBLIC_URL": "https://example.com/api",
                "feature-flag": "enabled"
              },
              "kv_namespaces": [{ "binding": "CACHE", "id": "abc" }],
              "r2_buckets": [{ "binding": "FILES", "bucket_name": "files" }],
              "d1_databases": [{ "binding": "PRIMARY_DB", "database_id": "def" }],
              "durable_objects": {
                "bindings": [{ "name": "COUNTER", "class_name": "RegisteredCounter" }]
              },
              "queues": {
                "producers": [{ "binding": "JOBS", "queue": "jobs" }]
              },
              "services": [{ "binding": "AUTH", "service": "auth-worker" }],
              "ai": { "binding": "AI" },
              "vectorize": [{ "binding": "EMBEDDINGS", "index_name": "docs" }],
              "hyperdrive": [{ "binding": "PG", "id": "hd1" }],
              "assets": { "binding": "STATIC_ASSETS", "directory": "./public" },
            }
            """;

        const string userCode = """
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [DurableObject]
            public sealed class RegisteredCounter : DurableObjectBase { }

            [DurableObject]
            public sealed class MissingFromConfigDo : DurableObjectBase { }

            [Worker]
            public sealed class MyWorker : WorkerEntrypoint
            {
                public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
                {
                    var typed = env.Typed();
                    _ = typed.PUBLIC_URL;
                    _ = typed.CACHE;
                    _ = typed.FILES;
                    _ = typed.PRIMARY_DB;
                    _ = typed.COUNTER;
                    _ = typed.JOBS;
                    _ = typed.AUTH;
                    _ = typed.AI;
                    _ = typed.EMBEDDINGS;
                    _ = typed.PG;
                    _ = typed.STATIC_ASSETS;
                    return Task.FromResult(CfResponse.OkText(WranglerBindings.PUBLIC_URL));
                }
            }
            """;

        var res = RunGenerator(userCode, ("/project/wrangler.jsonc", wranglerJsonc));

        Assert.Empty(res.CompileErrors);
        Assert.NotNull(res.BindingsSource);
        Assert.Contains("public static class WranglerBindings", res.BindingsSource);
        Assert.Contains("public readonly struct CfTypedEnv", res.BindingsSource);
        Assert.Contains("public string PUBLIC_URL =>", res.BindingsSource);
        Assert.Contains("public string feature_flag =>", res.BindingsSource);
        Assert.Contains("public CfKvNamespace CACHE =>", res.BindingsSource);
        Assert.Contains("public CfR2Bucket FILES =>", res.BindingsSource);
        Assert.Contains("public CfD1Database PRIMARY_DB =>", res.BindingsSource);
        Assert.Contains("public CfDurableObjectNamespace COUNTER =>", res.BindingsSource);
        Assert.Contains("public CfQueue JOBS =>", res.BindingsSource);
        Assert.Contains("public CfServiceFetcher AUTH =>", res.BindingsSource);
        Assert.Contains("public CfAi AI =>", res.BindingsSource);
        Assert.Contains("public CfVectorizeIndex EMBEDDINGS =>", res.BindingsSource);
        Assert.Contains("public CfHyperdrive PG =>", res.BindingsSource);
        Assert.Contains("public CfServiceFetcher STATIC_ASSETS =>", res.BindingsSource);

        // SF0007 fires for MissingFromConfigDo but NOT for RegisteredCounter
        var sf0007 = res.GeneratorDiagnostics.Where(d => d.Id == "SF0007").ToList();
        Assert.Single(sf0007);
        Assert.Contains("MissingFromConfigDo", sf0007[0].GetMessage());
    }

    [Fact]
    public void WasiRuntime_EmitsUnmanagedCallersOnlyExportsAndMain()
    {
        var res = RunGeneratorWithDefines("""
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyWasiApp;

            public sealed record PingDto(string Msg);

            [JsonSerializable(typeof(PingDto))]
            internal partial class PingJsonContext : JsonSerializerContext
            {
                public static PingJsonContext Default { get; } = null!;
                public PingJsonContext() : base(null) { }
                protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(System.Type type) => null;
            }

            [Worker(JsonContext = typeof(PingJsonContext))]
            public sealed class WasiWorker : WorkerEntrypoint
            {
                public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
                    => Task.FromResult(CfResponse.OkText("ok"));

                public override Task ScheduledAsync(CfScheduledEvent evt, CfEnv env, CfExecutionContext ctx)
                    => Task.CompletedTask;
            }

            [DurableObject]
            public sealed class Counter : DurableObjectBase
            {
                public override Task<CfResponse> FetchAsync(CfRequest request)
                    => Task.FromResult(CfResponse.OkText("1"));

                public override Task AlarmAsync()
                    => Task.CompletedTask;
            }
            """,
            preprocessorSymbols: ["SHARPFLARE_WASI"]);

        Assert.NotNull(res.ExportsSource);
        Assert.DoesNotContain("[JSExport(", res.ExportsSource);
        Assert.Contains("public static void Main() { }", res.ExportsSource);
        Assert.Contains("CfJson.AddResolver(global::MyWasiApp.PingJsonContext.Default);", res.ExportsSource);
        Assert.Contains("[UnmanagedCallersOnly(EntryPoint = \"sharpflare_fetch\")]", res.ExportsSource);
        Assert.Contains("SharpFlareWasiBridge.Fetch(_worker, request, env, ctx, callId);", res.ExportsSource);
        Assert.Contains("[UnmanagedCallersOnly(EntryPoint = \"sharpflare_scheduled\")]", res.ExportsSource);
        Assert.Contains("[UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_create_Counter\")]", res.ExportsSource);
        Assert.Contains("[UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_release_Counter\")]", res.ExportsSource);
        Assert.Contains("[UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_fetch_Counter\")]", res.ExportsSource);
        Assert.Contains("[UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_alarm_Counter\")]", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_queue", res.ExportsSource);
        Assert.DoesNotContain("sharpflare_tail", res.ExportsSource);
    }
}
