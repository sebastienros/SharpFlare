using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharpFlare.SourceGenerator;
using Xunit;

namespace SharpFlare.Tests;

public sealed class SharpFlareEntrypointGeneratorTests
{
    private const string SharpFlareStubs = """
        #nullable enable
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;

        namespace System.Runtime.InteropServices.JavaScript
        {
            public sealed class JSObject { }

            [AttributeUsage(AttributeTargets.Method)]
            public sealed class JSExportAttribute : Attribute
            {
                public JSExportAttribute() { }
                public JSExportAttribute(string name) { }
            }
        }

        namespace SharpFlare
        {
            [AttributeUsage(AttributeTargets.Class)]
            public sealed class WorkerAttribute : Attribute { }

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class DurableObjectAttribute : Attribute
            {
                public DurableObjectAttribute() { }
                public DurableObjectAttribute(string name) { }
            }

            public sealed class CfRequest { public CfRequest(System.Runtime.InteropServices.JavaScript.JSObject h) { } }
            public sealed class CfResponse { public System.Runtime.InteropServices.JavaScript.JSObject Handle => new(); }
            public sealed class CfEnv { public CfEnv(System.Runtime.InteropServices.JavaScript.JSObject h) { } }
            public sealed class CfExecutionContext { public CfExecutionContext(System.Runtime.InteropServices.JavaScript.JSObject h) { } }
            public sealed class CfScheduledEvent { public CfScheduledEvent(System.Runtime.InteropServices.JavaScript.JSObject h) { } }
            public sealed class CfMessageBatch { public CfMessageBatch(System.Runtime.InteropServices.JavaScript.JSObject h) { } }
            public sealed class CfTailItem
            {
                public static IReadOnlyList<CfTailItem> FromJsArray(System.Runtime.InteropServices.JavaScript.JSObject h) => [];
            }

            public abstract class WorkerEntrypoint
            {
                public virtual Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx) => throw new NotImplementedException();
                public virtual Task ScheduledAsync(CfScheduledEvent evt, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
                public virtual Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
                public virtual Task TailAsync(IReadOnlyList<CfTailItem> events, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
            }
        }

        namespace SharpFlare.Bindings
        {
            public sealed class CfWebSocket { public CfWebSocket(System.Runtime.InteropServices.JavaScript.JSObject h) { } }

            public abstract class DurableObjectBase
            {
                public virtual Task<SharpFlare.CfResponse> FetchAsync(SharpFlare.CfRequest request) => throw new NotImplementedException();
                public virtual Task AlarmAsync() => Task.CompletedTask;
                public virtual Task WebSocketMessageAsync(CfWebSocket ws, string? text, byte[]? bytes) => Task.CompletedTask;
                public virtual Task WebSocketCloseAsync(CfWebSocket ws, int code, string reason, bool wasClean) => Task.CompletedTask;
                public virtual Task WebSocketErrorAsync(CfWebSocket ws, string error) => Task.CompletedTask;
            }
        }

        namespace SharpFlare.Internal
        {
            public static class DurableObjectRegistry
            {
                public static int Register(SharpFlare.Bindings.DurableObjectBase instance, System.Runtime.InteropServices.JavaScript.JSObject state, System.Runtime.InteropServices.JavaScript.JSObject env) => 1;
                public static void Release(int id) { }
                public static SharpFlare.Bindings.DurableObjectBase Get(int id) => throw new NotImplementedException();
            }
        }
        """;

    private static (string? GeneratedSource, IReadOnlyList<Diagnostic> Diagnostics) RunGenerator(string userSource)
    {
        var syntaxTrees = new[]
        {
            CSharpSyntaxTree.ParseText(SharpFlareStubs),
            CSharpSyntaxTree.ParseText(userSource),
        };

        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .ToArray();

        var compilation = CSharpCompilation.Create(
            "TestWorker",
            syntaxTrees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new SharpFlareEntrypointGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create(generator);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var genDiagnostics);

        var runResult = driver.GetRunResult();
        var generated = runResult.GeneratedTrees.FirstOrDefault()?.GetText().ToString();

        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Concat(genDiagnostics)
            .ToList();

        return (generated, compileErrors);
    }

    [Fact]
    public void NoAttributes_GeneratesNothing()
    {
        var (source, diagnostics) = RunGenerator("""
            namespace MyApp;
            public sealed class PlainClass { }
            """);

        Assert.Null(source);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Worker_FetchOnly_EmitsOnlyFetchExport()
    {
        var (source, diagnostics) = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class HttpWorker : WorkerEntrypoint
            {
                public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
                    => Task.FromResult(new CfResponse());
            }
            """);

        Assert.Empty(diagnostics);
        Assert.NotNull(source);
        Assert.Contains("private static readonly global::MyApp.HttpWorker _worker = new();", source);
        Assert.Contains("[JSExport(\"sharpflare_fetch\")]", source);
        Assert.DoesNotContain("sharpflare_scheduled", source);
        Assert.DoesNotContain("sharpflare_queue", source);
        Assert.DoesNotContain("sharpflare_tail", source);
    }

    [Fact]
    public void Worker_ScheduledOnly_EmitsOnlyScheduledExport()
    {
        var (source, diagnostics) = RunGenerator("""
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

        Assert.Empty(diagnostics);
        Assert.NotNull(source);
        Assert.Contains("[JSExport(\"sharpflare_scheduled\")]", source);
        Assert.DoesNotContain("sharpflare_fetch", source);
        Assert.DoesNotContain("sharpflare_queue", source);
        Assert.DoesNotContain("sharpflare_tail", source);
    }

    [Fact]
    public void Worker_AllHandlers_EmitsAllFourExports()
    {
        var (source, diagnostics) = RunGenerator("""
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class MultiWorker : WorkerEntrypoint
            {
                public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx) => Task.FromResult(new CfResponse());
                public override Task ScheduledAsync(CfScheduledEvent evt, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
                public override Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
                public override Task TailAsync(IReadOnlyList<CfTailItem> events, CfEnv env, CfExecutionContext ctx) => Task.CompletedTask;
            }
            """);

        Assert.Empty(diagnostics);
        Assert.NotNull(source);
        Assert.Contains("[JSExport(\"sharpflare_fetch\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_scheduled\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_queue\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_tail\")]", source);
    }

    [Fact]
    public void Worker_NoOverrides_FallsBackToFetchExport()
    {
        var (source, diagnostics) = RunGenerator("""
            using SharpFlare;

            namespace MyApp;

            [Worker]
            public sealed class EmptyWorker : WorkerEntrypoint { }
            """);

        Assert.Empty(diagnostics);
        Assert.NotNull(source);
        Assert.Contains("[JSExport(\"sharpflare_fetch\")]", source);
    }

    [Fact]
    public void Worker_InheritedOverrideFromBaseClass_IsDetected()
    {
        var (source, diagnostics) = RunGenerator("""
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

        Assert.Empty(diagnostics);
        Assert.NotNull(source);
        Assert.Contains("[JSExport(\"sharpflare_queue\")]", source);
        Assert.DoesNotContain("sharpflare_fetch", source);
    }

    [Fact]
    public void DurableObject_AllHandlersAndCustomName_EmitsExpectedExports()
    {
        var (source, diagnostics) = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;
            using SharpFlare.Bindings;

            namespace MyApp;

            [DurableObject("ChatRoom")]
            public sealed class RoomObject : DurableObjectBase
            {
                public override Task<CfResponse> FetchAsync(CfRequest request) => Task.FromResult(new CfResponse());
                public override Task AlarmAsync() => Task.CompletedTask;
                public override Task WebSocketMessageAsync(CfWebSocket ws, string? text, byte[]? bytes) => Task.CompletedTask;
                public override Task WebSocketCloseAsync(CfWebSocket ws, int code, string reason, bool wasClean) => Task.CompletedTask;
                public override Task WebSocketErrorAsync(CfWebSocket ws, string error) => Task.CompletedTask;
            }
            """);

        Assert.Empty(diagnostics);
        Assert.NotNull(source);
        Assert.Contains("[JSExport(\"sharpflare_do_create_ChatRoom\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_do_release_ChatRoom\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_do_fetch_ChatRoom\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_do_alarm_ChatRoom\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_do_ws_message_ChatRoom\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_do_ws_close_ChatRoom\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_do_ws_error_ChatRoom\")]", source);
        Assert.Contains("new global::MyApp.RoomObject()", source);
    }

    [Fact]
    public void DurableObject_DefaultNameAndFetchOnly_OmitsUnusedHandlers()
    {
        var (source, diagnostics) = RunGenerator("""
            using System.Threading.Tasks;
            using SharpFlare;
            using SharpFlare.Bindings;

            namespace MyApp;

            [DurableObject]
            public sealed class Counter : DurableObjectBase
            {
                public override Task<CfResponse> FetchAsync(CfRequest request) => Task.FromResult(new CfResponse());
            }
            """);

        Assert.Empty(diagnostics);
        Assert.NotNull(source);
        Assert.Contains("[JSExport(\"sharpflare_do_create_Counter\")]", source);
        Assert.Contains("[JSExport(\"sharpflare_do_fetch_Counter\")]", source);
        Assert.DoesNotContain("sharpflare_do_alarm_Counter", source);
        Assert.DoesNotContain("sharpflare_do_ws_message_Counter", source);
    }
}
