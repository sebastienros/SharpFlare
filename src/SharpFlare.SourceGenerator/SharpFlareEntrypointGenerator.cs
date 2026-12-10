using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharpFlare.SourceGenerator;

[Generator(LanguageNames.CSharp)]
public sealed class SharpFlareEntrypointGenerator : IIncrementalGenerator
{
    private const string WorkerAttributeMetadataName = "SharpFlare.WorkerAttribute";
    private const string DurableObjectAttributeMetadataName = "SharpFlare.DurableObjectAttribute";
    private const string WorkerBaseMetadataName = "SharpFlare.WorkerEntrypoint";
    private const string DurableObjectBaseMetadataName = "SharpFlare.DurableObjectBase";

    private static readonly string[] WorkerHandlerNames =
    [
        "FetchAsync",
        "ScheduledAsync",
        "QueueAsync",
        "TailAsync",
    ];

    private static readonly string[] DurableObjectHandlerNames =
    [
        "FetchAsync",
        "AlarmAsync",
        "WebSocketMessageAsync",
        "WebSocketCloseAsync",
        "WebSocketErrorAsync",
    ];

    private static readonly HashSet<string> JsReservedKeywords = new(StringComparer.Ordinal)
    {
        "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete",
        "do", "else", "enum", "export", "extends", "false", "finally", "for", "function", "if",
        "import", "in", "instanceof", "new", "null", "return", "super", "switch", "this", "throw",
        "true", "try", "typeof", "var", "void", "while", "with", "yield", "let", "static",
        "implements", "interface", "package", "private", "protected", "public", "await",
    };

    private sealed class JsonContextRegistration
    {
        public string TypeFullyQualifiedName { get; set; } = string.Empty;
        public bool HasStaticDefault { get; set; }
    }

    private sealed class WorkerInfo
    {
        public string SimpleName { get; set; } = string.Empty;
        public string FullyQualifiedName { get; set; } = string.Empty;
        public Location Location { get; set; } = Location.None;
        public bool IsValid { get; set; }
        public bool HasFetch { get; set; }
        public bool HasScheduled { get; set; }
        public bool HasQueue { get; set; }
        public bool HasTail { get; set; }
        public JsonContextRegistration? JsonContext { get; set; }
        public List<Diagnostic> Diagnostics { get; } = new();
    }

    private sealed class DurableObjectInfo
    {
        public string SimpleName { get; set; } = string.Empty;
        public string FullyQualifiedName { get; set; } = string.Empty;
        public string ExportName { get; set; } = string.Empty;
        public Location Location { get; set; } = Location.None;
        public bool IsValid { get; set; }
        public bool HasFetch { get; set; }
        public bool HasAlarm { get; set; }
        public bool HasWebSocketMessage { get; set; }
        public bool HasWebSocketClose { get; set; }
        public bool HasWebSocketError { get; set; }
        public JsonContextRegistration? JsonContext { get; set; }
        public List<Diagnostic> Diagnostics { get; } = new();
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var workers = context.SyntaxProvider.ForAttributeWithMetadataName(
            WorkerAttributeMetadataName,
            predicate: static (node, _) => node is ClassDeclarationSyntax,
            transform: static (ctx, _) => ExtractWorker(ctx))
            .Where(static w => w is not null)
            .Collect();

        var durableObjects = context.SyntaxProvider.ForAttributeWithMetadataName(
            DurableObjectAttributeMetadataName,
            predicate: static (node, _) => node is ClassDeclarationSyntax,
            transform: static (ctx, _) => ExtractDurableObject(ctx))
            .Where(static d => d is not null)
            .Collect();

        var wranglerConfigs = context.AdditionalTextsProvider
            .Where(static file =>
            {
                var name = Path.GetFileName(file.Path);
                return string.Equals(name, "wrangler.jsonc", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "wrangler.json", StringComparison.OrdinalIgnoreCase);
            })
            .Select(static (file, ct) =>
            {
                var text = file.GetText(ct)?.ToString();
                return text is null ? null : WranglerConfigParser.Parse(text);
            })
            .Where(static cfg => cfg is not null)
            .Collect();

        var isWasiFromDefines = context.ParseOptionsProvider
            .Select(static (opts, _) => opts.PreprocessorSymbolNames.Contains("SHARPFLARE_WASI"));

        var isWasiFromProps = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) =>
                provider.GlobalOptions.TryGetValue("build_property.SharpFlareRuntime", out var mode)
                && string.Equals(mode?.Trim(), "wasi", StringComparison.OrdinalIgnoreCase));

        var isWasiRuntime = isWasiFromDefines.Combine(isWasiFromProps)
            .Select(static (pair, _) => pair.Left || pair.Right);

        var combined = workers.Combine(durableObjects).Combine(wranglerConfigs).Combine(isWasiRuntime);

        context.RegisterSourceOutput(combined, static (spc, quad) =>
        {
            var triple = quad.Left;
            var isWasi = quad.Right;
            var workerList = triple.Left.Left;
            var doList = triple.Left.Right;
            var wranglerList = triple.Right;

            // Emit per-item extraction diagnostics
            if (!workerList.IsDefaultOrEmpty)
            {
                foreach (var w in workerList)
                {
                    if (w is null) continue;
                    foreach (var d in w.Diagnostics) spc.ReportDiagnostic(d);
                }
            }

            if (!doList.IsDefaultOrEmpty)
            {
                foreach (var doItem in doList)
                {
                    if (doItem is null) continue;
                    foreach (var d in doItem.Diagnostics) spc.ReportDiagnostic(d);
                }
            }

            // SF0001: Multiple [Worker] classes
            if (!workerList.IsDefaultOrEmpty && workerList.Length > 1)
            {
                var names = string.Join(", ", workerList.Where(w => w is not null).Select(w => w!.SimpleName));
                for (var i = 1; i < workerList.Length; i++)
                {
                    var duplicate = workerList[i];
                    if (duplicate is not null)
                    {
                        spc.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.MultipleWorkers,
                            duplicate.Location,
                            names));
                    }
                }
            }

            // Select primary wrangler config (prefer wrangler.jsonc if multiple)
            var wranglerConfig = !wranglerList.IsDefaultOrEmpty ? wranglerList[0] : null;

            // Validate unique DO export names and wrangler DO presence
            var validDoList = new List<DurableObjectInfo>();
            var seenDoExportNames = new HashSet<string>(StringComparer.Ordinal);
            if (!doList.IsDefaultOrEmpty)
            {
                foreach (var doItem in doList)
                {
                    if (doItem is null || !doItem.IsValid) continue;

                    if (!seenDoExportNames.Add(doItem.ExportName))
                    {
                        spc.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.InvalidDurableObjectExportName,
                            doItem.Location,
                            doItem.ExportName,
                            doItem.SimpleName));
                        continue;
                    }

                    if (wranglerConfig is not null && !wranglerConfig.LocalDurableObjectClassNames.Contains(doItem.ExportName))
                    {
                        spc.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.DurableObjectMissingFromWranglerConfig,
                            doItem.Location,
                            doItem.SimpleName,
                            doItem.ExportName));
                    }

                    validDoList.Add(doItem);
                }
            }

            // Emit SharpFlareBindings.g.cs if wrangler config defines bindings/vars
            if (wranglerConfig is not null && wranglerConfig.Bindings.Count > 0)
            {
                spc.AddSource("SharpFlareBindings.g.cs", GenerateWranglerBindings(wranglerConfig));
            }

            var validWorker = !workerList.IsDefaultOrEmpty
                ? workerList.FirstOrDefault(w => w is not null && w.IsValid)
                : null;

            if (validWorker is null && validDoList.Count == 0)
                return;

            spc.AddSource(
                "SharpFlareExports.g.cs",
                isWasi ? GenerateWasiExports(validWorker, validDoList) : GenerateExports(validWorker, validDoList));
        });
    }

    private static string GenerateWasiExports(WorkerInfo? worker, List<DurableObjectInfo> durableObjects)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using System.Runtime.InteropServices;");
        sb.AppendLine("using SharpFlare;");
        sb.AppendLine("using SharpFlare.Internal;");
        sb.AppendLine();
        sb.AppendLine("namespace SharpFlare.Generated;");
        sb.AppendLine();
        sb.AppendLine("public static partial class SharpFlareExports");
        sb.AppendLine("{");

        var jsonContexts = new Dictionary<string, JsonContextRegistration>(StringComparer.Ordinal);
        if (worker?.JsonContext is not null)
        {
            jsonContexts[worker.JsonContext.TypeFullyQualifiedName] = worker.JsonContext;
        }
        foreach (var d in durableObjects)
        {
            if (d.JsonContext is not null)
            {
                jsonContexts[d.JsonContext.TypeFullyQualifiedName] = d.JsonContext;
            }
        }

        if (jsonContexts.Count > 0)
        {
            sb.AppendLine("    static SharpFlareExports()");
            sb.AppendLine("    {");
            foreach (var jc in jsonContexts.Values)
            {
                if (jc.HasStaticDefault)
                {
                    sb.AppendLine($"        CfJson.AddResolver({jc.TypeFullyQualifiedName}.Default);");
                }
                else
                {
                    sb.AppendLine($"        CfJson.AddResolver(new {jc.TypeFullyQualifiedName}());");
                }
            }
            sb.AppendLine("    }");
            sb.AppendLine();
        }

        sb.AppendLine("    public static void Main() { }");
        sb.AppendLine();

        if (worker is not null)
        {
            sb.AppendLine($"    private static readonly {worker.FullyQualifiedName} _worker = new();");
            sb.AppendLine();

            if (worker.HasFetch)
            {
                sb.AppendLine("    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_fetch\")]");
                sb.AppendLine("    public static void Fetch(int request, int env, int ctx, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.Fetch(_worker, request, env, ctx, callId);");
                sb.AppendLine();
            }

            if (worker.HasScheduled)
            {
                sb.AppendLine("    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_scheduled\")]");
                sb.AppendLine("    public static void Scheduled(int controller, int env, int ctx, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.Scheduled(_worker, controller, env, ctx, callId);");
                sb.AppendLine();
            }

            if (worker.HasQueue)
            {
                sb.AppendLine("    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_queue\")]");
                sb.AppendLine("    public static void Queue(int batch, int env, int ctx, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.Queue(_worker, batch, env, ctx, callId);");
                sb.AppendLine();
            }

            if (worker.HasTail)
            {
                sb.AppendLine("    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_tail\")]");
                sb.AppendLine("    public static void Tail(int events, int env, int ctx, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.Tail(_worker, events, env, ctx, callId);");
                sb.AppendLine();
            }
        }

        foreach (var d in durableObjects)
        {
            var safeName = SanitizeIdentifier(d.ExportName);

            sb.AppendLine($"    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_create_{d.ExportName}\")]");
            sb.AppendLine($"    public static int CreateDo_{safeName}(int state, int env)");
            sb.AppendLine($"        => SharpFlareWasiBridge.CreateDurableObject(new {d.FullyQualifiedName}(), state, env);");
            sb.AppendLine();

            sb.AppendLine($"    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_release_{d.ExportName}\")]");
            sb.AppendLine($"    public static void ReleaseDo_{safeName}(int id)");
            sb.AppendLine("        => SharpFlareWasiBridge.ReleaseDurableObject(id);");
            sb.AppendLine();

            if (d.HasFetch)
            {
                sb.AppendLine($"    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_fetch_{d.ExportName}\")]");
                sb.AppendLine($"    public static void FetchDo_{safeName}(int id, int request, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.DurableObjectFetch(id, request, callId);");
                sb.AppendLine();
            }

            if (d.HasAlarm)
            {
                sb.AppendLine($"    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_alarm_{d.ExportName}\")]");
                sb.AppendLine($"    public static void AlarmDo_{safeName}(int id, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.DurableObjectAlarm(id, callId);");
                sb.AppendLine();
            }

            if (d.HasWebSocketMessage)
            {
                sb.AppendLine($"    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_ws_message_{d.ExportName}\")]");
                sb.AppendLine($"    public static void WsMessageDo_{safeName}(int id, int ws, int textPtr, int textLen, int bytesPtr, int bytesLen, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.DurableObjectWsMessage(id, ws, textPtr, textLen, bytesPtr, bytesLen, callId);");
                sb.AppendLine();
            }

            if (d.HasWebSocketClose)
            {
                sb.AppendLine($"    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_ws_close_{d.ExportName}\")]");
                sb.AppendLine($"    public static void WsCloseDo_{safeName}(int id, int ws, int code, int reasonPtr, int reasonLen, int wasClean, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.DurableObjectWsClose(id, ws, code, reasonPtr, reasonLen, wasClean, callId);");
                sb.AppendLine();
            }

            if (d.HasWebSocketError)
            {
                sb.AppendLine($"    [UnmanagedCallersOnly(EntryPoint = \"sharpflare_do_ws_error_{d.ExportName}\")]");
                sb.AppendLine($"    public static void WsErrorDo_{safeName}(int id, int ws, int errorPtr, int errorLen, int callId)");
                sb.AppendLine("        => SharpFlareWasiBridge.DurableObjectWsError(id, ws, errorPtr, errorLen, callId);");
                sb.AppendLine();
            }
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string GenerateExports(WorkerInfo? worker, List<DurableObjectInfo> durableObjects)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("#pragma warning disable CA1416");
        sb.AppendLine("using System.Runtime.InteropServices.JavaScript;");
        sb.AppendLine("using System.Threading.Tasks;");
        sb.AppendLine("using SharpFlare;");
        sb.AppendLine("using SharpFlare.Bindings;");
        sb.AppendLine("using SharpFlare.Internal;");
        sb.AppendLine();
        sb.AppendLine("namespace SharpFlare.Generated;");
        sb.AppendLine();
        sb.AppendLine("public static partial class SharpFlareExports");
        sb.AppendLine("{");

        var jsonContexts = new Dictionary<string, JsonContextRegistration>(StringComparer.Ordinal);
        if (worker?.JsonContext is not null)
        {
            jsonContexts[worker.JsonContext.TypeFullyQualifiedName] = worker.JsonContext;
        }
        foreach (var d in durableObjects)
        {
            if (d.JsonContext is not null)
            {
                jsonContexts[d.JsonContext.TypeFullyQualifiedName] = d.JsonContext;
            }
        }

        if (jsonContexts.Count > 0)
        {
            sb.AppendLine("    static SharpFlareExports()");
            sb.AppendLine("    {");
            foreach (var jc in jsonContexts.Values)
            {
                if (jc.HasStaticDefault)
                {
                    sb.AppendLine($"        CfJson.AddResolver({jc.TypeFullyQualifiedName}.Default);");
                }
                else
                {
                    sb.AppendLine($"        CfJson.AddResolver(new {jc.TypeFullyQualifiedName}());");
                }
            }
            sb.AppendLine("    }");
            sb.AppendLine();
        }

        if (worker is not null)
        {
            sb.AppendLine($"    private static readonly {worker.FullyQualifiedName} _worker = new();");
            sb.AppendLine();

            if (worker.HasFetch)
            {
                sb.AppendLine("    [JSExport(\"sharpflare_fetch\")]");
                sb.AppendLine("    public static async Task<JSObject> FetchAsync(JSObject request, JSObject env, JSObject ctx)");
                sb.AppendLine("    {");
                sb.AppendLine("        var cfReq = new CfRequest(request);");
                sb.AppendLine("        var cfEnv = new CfEnv(env);");
                sb.AppendLine("        var cfCtx = new CfExecutionContext(ctx);");
                sb.AppendLine("        try");
                sb.AppendLine("        {");
                sb.AppendLine("            var response = await _worker.FetchAsync(cfReq, cfEnv, cfCtx);");
                sb.AppendLine("            return response.Handle;");
                sb.AppendLine("        }");
                sb.AppendLine("        finally");
                sb.AppendLine("        {");
                sb.AppendLine("            cfCtx.DisposeAfterTurn(cfReq, cfEnv);");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            if (worker.HasScheduled)
            {
                sb.AppendLine("    [JSExport(\"sharpflare_scheduled\")]");
                sb.AppendLine("    public static async Task ScheduledAsync(JSObject controller, JSObject env, JSObject ctx)");
                sb.AppendLine("    {");
                sb.AppendLine("        var cfEvt = new CfScheduledEvent(controller);");
                sb.AppendLine("        var cfEnv = new CfEnv(env);");
                sb.AppendLine("        var cfCtx = new CfExecutionContext(ctx);");
                sb.AppendLine("        try");
                sb.AppendLine("        {");
                sb.AppendLine("            await _worker.ScheduledAsync(cfEvt, cfEnv, cfCtx);");
                sb.AppendLine("        }");
                sb.AppendLine("        finally");
                sb.AppendLine("        {");
                sb.AppendLine("            cfCtx.DisposeAfterTurn(cfEvt, cfEnv);");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            if (worker.HasQueue)
            {
                sb.AppendLine("    [JSExport(\"sharpflare_queue\")]");
                sb.AppendLine("    public static async Task QueueAsync(JSObject batch, JSObject env, JSObject ctx)");
                sb.AppendLine("    {");
                sb.AppendLine("        var cfBatch = new CfMessageBatch(batch);");
                sb.AppendLine("        var cfEnv = new CfEnv(env);");
                sb.AppendLine("        var cfCtx = new CfExecutionContext(ctx);");
                sb.AppendLine("        try");
                sb.AppendLine("        {");
                sb.AppendLine("            await _worker.QueueAsync(cfBatch, cfEnv, cfCtx);");
                sb.AppendLine("        }");
                sb.AppendLine("        finally");
                sb.AppendLine("        {");
                sb.AppendLine("            cfCtx.DisposeAfterTurn(cfBatch, cfEnv);");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            if (worker.HasTail)
            {
                sb.AppendLine("    [JSExport(\"sharpflare_tail\")]");
                sb.AppendLine("    public static async Task TailAsync(JSObject events, JSObject env, JSObject ctx)");
                sb.AppendLine("    {");
                sb.AppendLine("        var cfEnv = new CfEnv(env);");
                sb.AppendLine("        var cfCtx = new CfExecutionContext(ctx);");
                sb.AppendLine("        try");
                sb.AppendLine("        {");
                sb.AppendLine("            global::System.Collections.Generic.IReadOnlyList<CfTailItem> items;");
                sb.AppendLine("            try");
                sb.AppendLine("            {");
                sb.AppendLine("                items = CfTailItem.FromJsArray(events);");
                sb.AppendLine("            }");
                sb.AppendLine("            finally");
                sb.AppendLine("            {");
                sb.AppendLine("                events.Dispose();");
                sb.AppendLine("            }");
                sb.AppendLine("            await _worker.TailAsync(items, cfEnv, cfCtx);");
                sb.AppendLine("        }");
                sb.AppendLine("        finally");
                sb.AppendLine("        {");
                sb.AppendLine("            cfCtx.DisposeAfterTurn(cfEnv);");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine();
            }
        }

        foreach (var d in durableObjects)
        {
            var safeName = SanitizeIdentifier(d.ExportName);

            sb.AppendLine($"    [JSExport(\"sharpflare_do_create_{d.ExportName}\")]");
            sb.AppendLine($"    public static int CreateDo_{safeName}(JSObject state, JSObject env)");
            sb.AppendLine($"        => DurableObjectRegistry.Register(new {d.FullyQualifiedName}(), state, env);");
            sb.AppendLine();

            sb.AppendLine($"    [JSExport(\"sharpflare_do_release_{d.ExportName}\")]");
            sb.AppendLine($"    public static void ReleaseDo_{safeName}(int id)");
            sb.AppendLine("        => DurableObjectRegistry.Release(id);");
            sb.AppendLine();

            if (d.HasFetch)
            {
                sb.AppendLine($"    [JSExport(\"sharpflare_do_fetch_{d.ExportName}\")]");
                sb.AppendLine($"    public static async Task<JSObject> FetchDo_{safeName}(int id, JSObject request)");
                sb.AppendLine("    {");
                sb.AppendLine("        var response = await DurableObjectRegistry.Get(id).FetchAsync(new CfRequest(request));");
                sb.AppendLine("        return response.Handle;");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            if (d.HasAlarm)
            {
                sb.AppendLine($"    [JSExport(\"sharpflare_do_alarm_{d.ExportName}\")]");
                sb.AppendLine($"    public static Task AlarmDo_{safeName}(int id)");
                sb.AppendLine("        => DurableObjectRegistry.Get(id).AlarmAsync();");
                sb.AppendLine();
            }

            if (d.HasWebSocketMessage)
            {
                sb.AppendLine($"    [JSExport(\"sharpflare_do_ws_message_{d.ExportName}\")]");
                sb.AppendLine($"    public static Task WsMessageDo_{safeName}(int id, JSObject ws, string? text, byte[]? bytes)");
                sb.AppendLine("        => DurableObjectRegistry.Get(id).WebSocketMessageAsync(new CfWebSocket(ws), text, bytes);");
                sb.AppendLine();
            }

            if (d.HasWebSocketClose)
            {
                sb.AppendLine($"    [JSExport(\"sharpflare_do_ws_close_{d.ExportName}\")]");
                sb.AppendLine($"    public static Task WsCloseDo_{safeName}(int id, JSObject ws, int code, string reason, bool wasClean)");
                sb.AppendLine("        => DurableObjectRegistry.Get(id).WebSocketCloseAsync(new CfWebSocket(ws), code, reason, wasClean);");
                sb.AppendLine();
            }

            if (d.HasWebSocketError)
            {
                sb.AppendLine($"    [JSExport(\"sharpflare_do_ws_error_{d.ExportName}\")]");
                sb.AppendLine($"    public static Task WsErrorDo_{safeName}(int id, JSObject ws, string error)");
                sb.AppendLine("        => DurableObjectRegistry.Get(id).WebSocketErrorAsync(new CfWebSocket(ws), error);");
                sb.AppendLine();
            }
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string GenerateWranglerBindings(WranglerConfigInfo config)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using SharpFlare.Bindings;");
        sb.AppendLine();
        sb.AppendLine("namespace SharpFlare;");
        sb.AppendLine();

        var usedIdentifiers = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<(WranglerBindingInfo Binding, string MemberName)>();

        foreach (var b in config.Bindings)
        {
            var baseId = MakeValidCSharpIdentifier(b.Name);
            var candidate = baseId;
            var suffix = 2;
            while (!usedIdentifiers.Add(candidate))
            {
                candidate = $"{baseId}_{suffix++}";
            }
            entries.Add((b, candidate));
        }

        sb.AppendLine("/// <summary>");
        sb.AppendLine("/// Binding name constants extracted from <c>wrangler.jsonc</c> / <c>wrangler.json</c>.");
        sb.AppendLine("/// </summary>");
        sb.AppendLine("public static class WranglerBindings");
        sb.AppendLine("{");
        foreach (var (binding, memberName) in entries)
        {
            var escaped = EscapeCSharpString(binding.Name);
            sb.AppendLine($"    public const string {memberName} = \"{escaped}\";");
        }
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine("/// <summary>");
        sb.AppendLine("/// Strongly-typed view over <see cref=\"CfEnv\"/> generated from <c>wrangler.jsonc</c> / <c>wrangler.json</c>.");
        sb.AppendLine("/// </summary>");
        sb.AppendLine("public readonly struct CfTypedEnv");
        sb.AppendLine("{");
        sb.AppendLine("    private readonly CfEnv _env;");
        sb.AppendLine();
        sb.AppendLine("    public CfTypedEnv(CfEnv env)");
        sb.AppendLine("    {");
        sb.AppendLine("        _env = env ?? throw new global::System.ArgumentNullException(nameof(env));");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public CfEnv Raw => _env;");
        sb.AppendLine();

        foreach (var (binding, memberName) in entries)
        {
            var escaped = EscapeCSharpString(binding.Name);
            var (returnType, accessor) = binding.Kind switch
            {
                WranglerBindingKind.Var => ("string", $"_env.GetVar(\"{escaped}\")"),
                WranglerBindingKind.Kv => ("CfKvNamespace", $"_env.GetKv(\"{escaped}\")"),
                WranglerBindingKind.R2 => ("CfR2Bucket", $"_env.GetBucket(\"{escaped}\")"),
                WranglerBindingKind.D1 => ("CfD1Database", $"_env.GetD1(\"{escaped}\")"),
                WranglerBindingKind.DurableObject => ("CfDurableObjectNamespace", $"_env.GetDurableObject(\"{escaped}\")"),
                WranglerBindingKind.Queue => ("CfQueue", $"_env.GetQueue(\"{escaped}\")"),
                WranglerBindingKind.Service => ("CfServiceFetcher", $"_env.GetService(\"{escaped}\")"),
                WranglerBindingKind.Ai => ("CfAi", $"_env.GetAi(\"{escaped}\")"),
                WranglerBindingKind.Vectorize => ("CfVectorizeIndex", $"_env.GetVectorize(\"{escaped}\")"),
                WranglerBindingKind.Hyperdrive => ("CfHyperdrive", $"_env.GetHyperdrive(\"{escaped}\")"),
                WranglerBindingKind.Assets => ("CfServiceFetcher", $"_env.GetAssets(\"{escaped}\")"),
                _ => ("string", $"_env.GetVar(\"{escaped}\")"),
            };

            sb.AppendLine($"    public {returnType} {memberName} => {accessor};");
        }

        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/// <summary>");
        sb.AppendLine("/// Extension method exposing <see cref=\"CfTypedEnv\"/> for strongly-typed access to bindings.");
        sb.AppendLine("/// </summary>");
        sb.AppendLine("public static class CfTypedEnvExtensions");
        sb.AppendLine("{");
        sb.AppendLine("    public static CfTypedEnv Typed(this CfEnv env) => new(env);");
        sb.AppendLine("}");

        return sb.ToString();
    }

    private static WorkerInfo? ExtractWorker(GeneratorAttributeSyntaxContext ctx)
    {
        if (ctx.TargetSymbol is not INamedTypeSymbol symbol)
            return null;

        var location = symbol.Locations.FirstOrDefault() ?? Location.None;
        var info = new WorkerInfo
        {
            SimpleName = symbol.Name,
            FullyQualifiedName = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            Location = location,
            IsValid = true,
        };

        if (!InheritsFrom(symbol, WorkerBaseMetadataName))
        {
            info.Diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.InvalidWorkerBaseType,
                location,
                symbol.Name));
            info.IsValid = false;
        }

        if (!CanInstantiateWithParameterlessCtor(symbol))
        {
            info.Diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.NonInstantiableEntrypoint,
                location,
                symbol.Name,
                "Worker"));
            info.IsValid = false;
        }

        CheckNonOverridingHandlers(symbol, WorkerHandlerNames, "WorkerEntrypoint", info.Diagnostics);

        var hasFetch = HasOverriddenMethod(symbol, "FetchAsync", WorkerBaseMetadataName);
        var hasScheduled = HasOverriddenMethod(symbol, "ScheduledAsync", WorkerBaseMetadataName);
        var hasQueue = HasOverriddenMethod(symbol, "QueueAsync", WorkerBaseMetadataName);
        var hasTail = HasOverriddenMethod(symbol, "TailAsync", WorkerBaseMetadataName);

        if (!hasFetch && !hasScheduled && !hasQueue && !hasTail)
        {
            hasFetch = true;
        }

        info.HasFetch = hasFetch;
        info.HasScheduled = hasScheduled;
        info.HasQueue = hasQueue;
        info.HasTail = hasTail;
        info.JsonContext = ExtractJsonContext(ctx.Attributes.FirstOrDefault());

        return info;
    }

    private static DurableObjectInfo? ExtractDurableObject(GeneratorAttributeSyntaxContext ctx)
    {
        if (ctx.TargetSymbol is not INamedTypeSymbol symbol)
            return null;

        var location = symbol.Locations.FirstOrDefault() ?? Location.None;
        var exportName = symbol.Name;
        var attr = ctx.Attributes.FirstOrDefault();
        if (attr is not null && attr.ConstructorArguments.Length > 0 && attr.ConstructorArguments[0].Value is string customName && !string.IsNullOrWhiteSpace(customName))
        {
            exportName = customName;
        }

        var info = new DurableObjectInfo
        {
            SimpleName = symbol.Name,
            FullyQualifiedName = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            ExportName = exportName,
            Location = location,
            IsValid = true,
        };

        if (!InheritsFrom(symbol, DurableObjectBaseMetadataName))
        {
            info.Diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.InvalidDurableObjectBaseType,
                location,
                symbol.Name));
            info.IsValid = false;
        }

        if (!CanInstantiateWithParameterlessCtor(symbol))
        {
            info.Diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.NonInstantiableEntrypoint,
                location,
                symbol.Name,
                "DurableObject"));
            info.IsValid = false;
        }

        if (!IsValidJsIdentifier(exportName))
        {
            info.Diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.InvalidDurableObjectExportName,
                location,
                exportName,
                symbol.Name));
            info.IsValid = false;
        }

        CheckNonOverridingHandlers(symbol, DurableObjectHandlerNames, "DurableObjectBase", info.Diagnostics);

        var hasFetch = HasOverriddenMethod(symbol, "FetchAsync", DurableObjectBaseMetadataName);
        var hasAlarm = HasOverriddenMethod(symbol, "AlarmAsync", DurableObjectBaseMetadataName);
        var hasWsMsg = HasOverriddenMethod(symbol, "WebSocketMessageAsync", DurableObjectBaseMetadataName);
        var hasWsClose = HasOverriddenMethod(symbol, "WebSocketCloseAsync", DurableObjectBaseMetadataName);
        var hasWsError = HasOverriddenMethod(symbol, "WebSocketErrorAsync", DurableObjectBaseMetadataName);

        if (!hasFetch && !hasAlarm && !hasWsMsg)
        {
            hasFetch = true;
        }

        info.HasFetch = hasFetch;
        info.HasAlarm = hasAlarm;
        info.HasWebSocketMessage = hasWsMsg;
        info.HasWebSocketClose = hasWsClose;
        info.HasWebSocketError = hasWsError;
        info.JsonContext = ExtractJsonContext(attr);

        return info;
    }

    private static JsonContextRegistration? ExtractJsonContext(AttributeData? attr)
    {
        if (attr is null) return null;
        foreach (var named in attr.NamedArguments)
        {
            if (string.Equals(named.Key, "JsonContext", StringComparison.Ordinal)
                && named.Value.Value is INamedTypeSymbol jsonType)
            {
                var hasDefault = jsonType.GetMembers("Default")
                    .OfType<IPropertySymbol>()
                    .Any(p => p.IsStatic && p.DeclaredAccessibility == Accessibility.Public);
                return new JsonContextRegistration
                {
                    TypeFullyQualifiedName = jsonType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    HasStaticDefault = hasDefault,
                };
            }
        }
        return null;
    }

    private static bool InheritsFrom(INamedTypeSymbol symbol, string baseTypeName)
    {
        var current = symbol.BaseType;
        while (current is not null)
        {
            if (string.Equals(current.ToDisplayString(), baseTypeName, StringComparison.Ordinal))
                return true;
            current = current.BaseType;
        }
        return false;
    }

    private static bool CanInstantiateWithParameterlessCtor(INamedTypeSymbol symbol)
    {
        if (symbol.IsAbstract || symbol.IsGenericType)
            return false;

        foreach (var ctor in symbol.InstanceConstructors)
        {
            if (ctor.Parameters.Length == 0
                && ctor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal)
            {
                return true;
            }
        }

        return false;
    }

    private static void CheckNonOverridingHandlers(
        INamedTypeSymbol symbol,
        string[] handlerNames,
        string baseKindName,
        List<Diagnostic> diagnostics)
    {
        foreach (var member in symbol.GetMembers().OfType<IMethodSymbol>())
        {
            if (member.MethodKind != MethodKind.Ordinary || member.IsStatic || member.IsOverride)
                continue;

            foreach (var targetName in handlerNames)
            {
                if (string.Equals(member.Name, targetName, StringComparison.Ordinal))
                {
                    var loc = member.Locations.FirstOrDefault() ?? symbol.Locations.FirstOrDefault() ?? Location.None;
                    diagnostics.Add(Diagnostic.Create(
                        DiagnosticDescriptors.NonOverridingHandlerMethod,
                        loc,
                        member.Name,
                        symbol.Name,
                        baseKindName));
                    break;
                }
            }
        }
    }

    private static bool HasOverriddenMethod(INamedTypeSymbol symbol, string methodName, string baseTypeName)
    {
        var current = symbol;
        while (current is not null && current.ToDisplayString() != baseTypeName)
        {
            if (current.GetMembers(methodName).OfType<IMethodSymbol>().Any(m => m.IsOverride))
                return true;
            current = current.BaseType;
        }
        return false;
    }

    internal static bool IsValidJsIdentifier(string name)
    {
        if (string.IsNullOrEmpty(name) || JsReservedKeywords.Contains(name))
            return false;

        var first = name[0];
        if (!(char.IsLetter(first) || first == '_' || first == '$'))
            return false;

        for (var i = 1; i < name.Length; i++)
        {
            var c = name[i];
            if (!(char.IsLetterOrDigit(c) || c == '_' || c == '$'))
                return false;
        }
        return true;
    }

    private static string SanitizeIdentifier(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_');
        }
        return sb.ToString();
    }

    private static string MakeValidCSharpIdentifier(string name)
    {
        var sb = new StringBuilder(name.Length + 1);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i == 0 && char.IsDigit(c))
            {
                sb.Append('_');
            }
            sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
        }

        var id = sb.Length == 0 ? "_" : sb.ToString();
        if (SyntaxFacts.GetKeywordKind(id) != SyntaxKind.None || id == "Raw")
        {
            id = "_" + id;
        }
        return id;
    }

    private static string EscapeCSharpString(string value)
        => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
