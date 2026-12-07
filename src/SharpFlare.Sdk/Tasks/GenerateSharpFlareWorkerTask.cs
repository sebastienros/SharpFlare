using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace SharpFlare.Sdk.Tasks;

public sealed class GenerateSharpFlareWorkerTask : Microsoft.Build.Utilities.Task
{
    [Required]
    public string AssemblyName { get; set; } = string.Empty;

    [Required]
    public string TargetDir { get; set; } = string.Empty;

    [Required]
    public string WorkerOutputDir { get; set; } = string.Empty;

    [Required]
    public string NetWasmHostingRoot { get; set; } = string.Empty;

    [Required]
    public string SharpFlareHostScriptPath { get; set; } = string.Empty;

    public override bool Execute()
    {
        try
        {
            var wasmSrc = Path.Combine(TargetDir, $"{AssemblyName}.wasm");
            var adapterSrc = Path.Combine(TargetDir, $"{AssemblyName}.netwasm.raw-adapter.mjs");
            var interopSrc = Path.Combine(TargetDir, "interop.json");
            var layoutSrc = Path.Combine(TargetDir, "runtime-layout.json");

            if (!File.Exists(wasmSrc))
            {
                Log.LogError($"SharpFlare: Expected NetWasm output '{wasmSrc}' was not found.");
                return false;
            }
            if (!File.Exists(adapterSrc))
            {
                Log.LogError($"SharpFlare: Expected NetWasm raw adapter '{adapterSrc}' was not found.");
                return false;
            }
            if (!File.Exists(interopSrc))
            {
                Log.LogError($"SharpFlare: Expected NetWasm interop manifest '{interopSrc}' was not found.");
                return false;
            }
            if (!File.Exists(layoutSrc))
            {
                Log.LogError($"SharpFlare: Expected NetWasm runtime layout '{layoutSrc}' was not found.");
                return false;
            }
            if (!Directory.Exists(NetWasmHostingRoot))
            {
                Log.LogError($"SharpFlare: NetWasm hosting root '{NetWasmHostingRoot}' was not found.");
                return false;
            }
            if (!File.Exists(SharpFlareHostScriptPath))
            {
                Log.LogError($"SharpFlare: Host script '{SharpFlareHostScriptPath}' was not found.");
                return false;
            }

            Directory.CreateDirectory(WorkerOutputDir);
            var netwasmDestDir = Path.Combine(WorkerOutputDir, "netwasm");
            Directory.CreateDirectory(netwasmDestDir);

            CopyIfChanged(wasmSrc, Path.Combine(WorkerOutputDir, $"{AssemblyName}.wasm"));
            CopyIfChanged(adapterSrc, Path.Combine(WorkerOutputDir, $"{AssemblyName}.raw-adapter.mjs"));
            CopyIfChanged(interopSrc, Path.Combine(WorkerOutputDir, "interop.json"));
            CopyIfChanged(layoutSrc, Path.Combine(WorkerOutputDir, "runtime-layout.json"));
            CopyIfChanged(SharpFlareHostScriptPath, Path.Combine(WorkerOutputDir, "sharpflare-host.mjs"));

            foreach (var file in Directory.GetFiles(NetWasmHostingRoot, "*.mjs"))
            {
                var fileName = Path.GetFileName(file);
                // Exclude Node-only launcher/TLS modules that import node:* built-ins not needed in workerd
                if (fileName.StartsWith("launcher-", StringComparison.OrdinalIgnoreCase)
                    || fileName.StartsWith("local-", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("local.mjs", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("node-web-platform.mjs", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("wasi-tls-node.mjs", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("wasi-filesystem.mjs", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                CopyIfChanged(file, Path.Combine(netwasmDestDir, fileName));
            }

            var interopJsonText = File.ReadAllText(interopSrc);
            var exportNames = ExtractExportNames(interopJsonText);

            var hasFetch = exportNames.Contains("sharpflare_fetch");
            var hasScheduled = exportNames.Contains("sharpflare_scheduled");
            var hasQueue = exportNames.Contains("sharpflare_queue");
            var hasTail = exportNames.Contains("sharpflare_tail");

            var durableObjects = new List<string>();
            const string doCreatePrefix = "sharpflare_do_create_";
            foreach (var name in exportNames.OrderBy(n => n, StringComparer.Ordinal))
            {
                if (name.StartsWith(doCreatePrefix, StringComparison.Ordinal))
                {
                    durableObjects.Add(name.Substring(doCreatePrefix.Length));
                }
            }

            var shim = BuildShim(AssemblyName, hasFetch, hasScheduled, hasQueue, hasTail, durableObjects, exportNames);
            WriteIfChanged(Path.Combine(WorkerOutputDir, "shim.mjs"), shim);

            var wasmSize = new FileInfo(wasmSrc).Length;
            var manifest = BuildManifest(AssemblyName, wasmSize, hasFetch, hasScheduled, hasQueue, hasTail, durableObjects);
            WriteIfChanged(Path.Combine(WorkerOutputDir, "sharpflare-manifest.json"), manifest);

            Log.LogMessage(MessageImportance.High,
                $"SharpFlare: Emitted Cloudflare Worker bundle to '{WorkerOutputDir}' ({wasmSize / 1024.0:F1} KB wasm; handlers: {DescribeHandlers(hasFetch, hasScheduled, hasQueue, hasTail, durableObjects)}).");

            return true;
        }
        catch (Exception ex)
        {
            Log.LogErrorFromException(ex, showStackTrace: true);
            return false;
        }
    }

    private static string DescribeHandlers(bool hasFetch, bool hasScheduled, bool hasQueue, bool hasTail, List<string> durableObjects)
    {
        var list = new List<string>();
        if (hasFetch) list.Add("fetch");
        if (hasScheduled) list.Add("scheduled");
        if (hasQueue) list.Add("queue");
        if (hasTail) list.Add("tail");
        foreach (var d in durableObjects) list.Add($"DO:{d}");
        return list.Count == 0 ? "custom" : string.Join(", ", list);
    }

    private static string BuildShim(
        string assemblyName,
        bool hasFetch,
        bool hasScheduled,
        bool hasQueue,
        bool hasTail,
        List<string> durableObjects,
        HashSet<string> exportNames)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated by SharpFlare.Sdk />");
        sb.AppendLine($"import wasmModule from \"./{assemblyName}.wasm\";");
        sb.AppendLine($"import * as adapter from \"./{assemblyName}.raw-adapter.mjs\";");
        sb.AppendLine("import interopManifest from \"./interop.json\";");
        sb.AppendLine("import runtimeLayout from \"./runtime-layout.json\";");
        sb.AppendLine("import { createSharpFlareHost } from \"./sharpflare-host.mjs\";");
        sb.AppendLine("import { openRawExportSession } from \"./netwasm/raw-export-session.mjs\";");
        sb.AppendLine("import { prepareRawNetWasmInterop } from \"./netwasm/raw-interop-preparation.mjs\";");
        sb.AppendLine("import { projectRawModuleInventory } from \"./netwasm/raw-artifact-loader.mjs\";");
        sb.AppendLine("import { createWasiPlatform } from \"./netwasm/wasi-platform.mjs\";");
        sb.AppendLine("import { createManagedExceptionOutput } from \"./netwasm/managed-exception-output.mjs\";");
        sb.AppendLine();
        sb.AppendLine("const utf8Decoder = new TextDecoder(\"utf-8\");");
        sb.AppendLine();
        sb.AppendLine("function createConsoleSink(writeFn) {");
        sb.AppendLine("  let buffer = \"\";");
        sb.AppendLine("  return Object.freeze({");
        sb.AppendLine("    write(bytes) {");
        sb.AppendLine("      buffer += utf8Decoder.decode(bytes, { stream: true });");
        sb.AppendLine("      const lines = buffer.split(/\\r?\\n/);");
        sb.AppendLine("      buffer = lines.pop() ?? \"\";");
        sb.AppendLine("      for (const line of lines) writeFn(line);");
        sb.AppendLine("    },");
        sb.AppendLine("  });");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("// Cloudflare Workers has no host filesystem; stub WASI filesystem with empty preopens.");
        sb.AppendLine("const badDesc = Object.freeze({ tag: \"err\", val: Object.freeze({ tag: \"bad-descriptor\" }) });");
        sb.AppendLine("class EmptyDescriptor {");
        sb.AppendLine("  readViaStream() { return [[], Promise.resolve(badDesc)]; }");
        sb.AppendLine("  writeViaStream() { return Promise.resolve(badDesc); }");
        sb.AppendLine("  appendViaStream() { return Promise.resolve(badDesc); }");
        sb.AppendLine("  readDirectory() { return [[], Promise.resolve(badDesc)]; }");
        sb.AppendLine("  getType() { return badDesc; }");
        sb.AppendLine("  getFlags() { return badDesc; }");
        sb.AppendLine("  stat() { return badDesc; }");
        sb.AppendLine("  statAt() { return badDesc; }");
        sb.AppendLine("  openAt() { return badDesc; }");
        sb.AppendLine("}");
        sb.AppendLine("const emptyFilesystem = Object.freeze({");
        sb.AppendLine("  types: Object.freeze({ Descriptor: EmptyDescriptor }),");
        sb.AppendLine("  preopens: Object.freeze({ getDirectories: () => [] }),");
        sb.AppendLine("  dispose() {},");
        sb.AppendLine("});");
        sb.AppendLine();
        sb.AppendLine("// Precompute static module metadata and host plumbing once at isolate startup.");
        sb.AppendLine("const moduleInventory = projectRawModuleInventory(");
        sb.AppendLine("  WebAssembly.Module.imports(wasmModule),");
        sb.AppendLine("  WebAssembly.Module.exports(wasmModule)");
        sb.AppendLine(");");
        sb.AppendLine("const moduleAbi = Object.freeze({");
        sb.AppendLine("  target: runtimeLayout.target,");
        sb.AppendLine("  entryPoint: runtimeLayout.managedExecutableEntryPoint,");
        sb.AppendLine("  imports: moduleInventory.imports,");
        sb.AppendLine("  exports: moduleInventory.exports,");
        sb.AppendLine("});");
        sb.AppendLine("const stdoutSink = createConsoleSink((line) => console.log(line));");
        sb.AppendLine("const stderrSink = createConsoleSink((line) => console.error(line));");
        sb.AppendLine("const managedExceptionReporting = createManagedExceptionOutput(stderrSink);");
        sb.AppendLine("const createWasiImports = createWasiPlatform(Object.freeze({");
        sb.AppendLine("  initialDirectory: null,");
        sb.AppendLine("  network: null,");
        sb.AppendLine("}));");
        sb.AppendLine("const adapterBinding = Object.freeze({");
        sb.AppendLine("  createAdapter: adapter.createAdapter,");
        sb.AppendLine("  rawAdapterMetadata: adapter.rawAdapterMetadata,");
        sb.AppendLine("});");
        sb.AppendLine("const usesSharpFlareHost = Array.isArray(interopManifest.imports)");
        sb.AppendLine("  && interopManifest.imports.some((imp) => imp.module === \"sharpflare.host\");");
        sb.AppendLine("const consumerModules = usesSharpFlareHost");
        sb.AppendLine("  ? Object.freeze({ \"sharpflare.host\": createSharpFlareHost() })");
        sb.AppendLine("  : Object.freeze({});");
        sb.AppendLine("const emptyRuntimeModules = Object.freeze(Object.create(null));");
        sb.AppendLine("const wasiGrants = Object.freeze({");
        sb.AppendLine("  clocks: Object.freeze([\"wall\", \"monotonic\"]),");
        sb.AppendLine("  environment: Object.freeze([]),");
        sb.AppendLine("  network: \"none\",");
        sb.AppendLine("  preopens: Object.freeze([]),");
        sb.AppendLine("  randomness: true,");
        sb.AppendLine("  temporaryDirectory: false,");
        sb.AppendLine("  workingDirectory: false,");
        sb.AppendLine("});");
        sb.AppendLine($"const wasiArgs = Object.freeze([\"{assemblyName}\"]);");
        sb.AppendLine("const emptyEnv = Object.freeze([]);");
        sb.AppendLine();
        sb.AppendLine("let sessionPromise = null;");
        sb.AppendLine();
        sb.AppendLine("export function getSharpFlareSession() {");
        sb.AppendLine("  if (!sessionPromise) {");
        sb.AppendLine("    sessionPromise = openSession().catch((err) => {");
        sb.AppendLine("      sessionPromise = null;");
        sb.AppendLine("      throw err;");
        sb.AppendLine("    });");
        sb.AppendLine("  }");
        sb.AppendLine("  return sessionPromise;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("async function openSession() {");
        sb.AppendLine("  const wasi = createWasiImports(Object.freeze({");
        sb.AppendLine("    arguments: wasiArgs,");
        sb.AppendLine("    environment: emptyEnv,");
        sb.AppendLine("    filesystem: emptyFilesystem,");
        sb.AppendLine("    grants: wasiGrants,");
        sb.AppendLine("    signal: null,");
        sb.AppendLine("    stderr: stderrSink,");
        sb.AppendLine("    stdin: null,");
        sb.AppendLine("    stdout: stdoutSink,");
        sb.AppendLine("  }));");
        sb.AppendLine();
        sb.AppendLine("  const session = await openRawExportSession({");
        sb.AppendLine("    abi: moduleAbi,");
        sb.AppendLine("    adapter: adapterBinding,");
        sb.AppendLine("    instantiate: ({ module, imports }) => new WebAssembly.Instance(module, imports),");
        sb.AppendLine("    manifest: interopManifest,");
        sb.AppendLine("    module: wasmModule,");
        sb.AppendLine("    prepareInterop: (lifetime) => prepareRawNetWasmInterop({");
        sb.AppendLine("      ...lifetime,");
        sb.AppendLine("      consumerModules,");
        sb.AppendLine("      diagnosticArtifacts: undefined,");
        sb.AppendLine("      manifest: interopManifest,");
        sb.AppendLine("      managedExceptionReporting,");
        sb.AppendLine("      runtimeModules: emptyRuntimeModules,");
        sb.AppendLine("      stackTraceSymbols: undefined,");
        sb.AppendLine("    }),");
        sb.AppendLine("    providers: wasi.imports,");
        sb.AppendLine("    releaseActions: [wasi.release, emptyFilesystem.dispose],");
        sb.AppendLine("  });");
        sb.AppendLine("  session.failure.then(() => { sessionPromise = null; });");
        sb.AppendLine("  return session;");
        sb.AppendLine("}");
        sb.AppendLine();

        // Worker default export
        sb.AppendLine("const worker = {};");
        if (hasFetch)
        {
            sb.AppendLine("worker.fetch = async function fetch(request, env, ctx) {");
            sb.AppendLine("  const session = await getSharpFlareSession();");
            sb.AppendLine("  return await session.exports.sharpflare_fetch(request, env, ctx);");
            sb.AppendLine("};");
        }
        if (hasScheduled)
        {
            sb.AppendLine("worker.scheduled = async function scheduled(controller, env, ctx) {");
            sb.AppendLine("  const session = await getSharpFlareSession();");
            sb.AppendLine("  await session.exports.sharpflare_scheduled(controller, env, ctx);");
            sb.AppendLine("};");
        }
        if (hasQueue)
        {
            sb.AppendLine("worker.queue = async function queue(batch, env, ctx) {");
            sb.AppendLine("  const session = await getSharpFlareSession();");
            sb.AppendLine("  await session.exports.sharpflare_queue(batch, env, ctx);");
            sb.AppendLine("};");
        }
        if (hasTail)
        {
            sb.AppendLine("worker.tail = async function tail(events, env, ctx) {");
            sb.AppendLine("  const session = await getSharpFlareSession();");
            sb.AppendLine("  await session.exports.sharpflare_tail(events, env, ctx);");
            sb.AppendLine("};");
        }
        sb.AppendLine("export default worker;");
        sb.AppendLine();

        // Exported Durable Object classes
        foreach (var doName in durableObjects)
        {
            var hasDoFetch = exportNames.Contains($"sharpflare_do_fetch_{doName}");
            var hasDoAlarm = exportNames.Contains($"sharpflare_do_alarm_{doName}");
            var hasDoWsMsg = exportNames.Contains($"sharpflare_do_ws_message_{doName}");
            var hasDoWsClose = exportNames.Contains($"sharpflare_do_ws_close_{doName}");
            var hasDoWsError = exportNames.Contains($"sharpflare_do_ws_error_{doName}");

            sb.AppendLine($"export class {doName} {{");
            sb.AppendLine("  constructor(state, env) {");
            sb.AppendLine("    this._state = state;");
            sb.AppendLine("    this._env = env;");
            sb.AppendLine("    this._idPromise = null;");
            sb.AppendLine("  }");
            sb.AppendLine("  async _ensureInstance() {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    if (!this._idPromise) {");
            sb.AppendLine($"      this._idPromise = Promise.resolve(session.exports[\"sharpflare_do_create_{doName}\"](this._state, this._env));");
            sb.AppendLine("    }");
            sb.AppendLine("    const id = await this._idPromise;");
            sb.AppendLine("    return { session, id };");
            sb.AppendLine("  }");

            if (hasDoFetch)
            {
                sb.AppendLine("  async fetch(request) {");
                sb.AppendLine("    const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"    return await session.exports[\"sharpflare_do_fetch_{doName}\"](id, request);");
                sb.AppendLine("  }");
            }
            if (hasDoAlarm)
            {
                sb.AppendLine("  async alarm() {");
                sb.AppendLine("    const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"    await session.exports[\"sharpflare_do_alarm_{doName}\"](id);");
                sb.AppendLine("  }");
            }
            if (hasDoWsMsg)
            {
                sb.AppendLine("  async webSocketMessage(ws, message) {");
                sb.AppendLine("    const { session, id } = await this._ensureInstance();");
                sb.AppendLine("    const text = typeof message === \"string\" ? message : null;");
                sb.AppendLine("    const bytes = message instanceof ArrayBuffer ? new Uint8Array(message) : null;");
                sb.AppendLine($"    await session.exports[\"sharpflare_do_ws_message_{doName}\"](id, ws, text, bytes);");
                sb.AppendLine("  }");
            }
            if (hasDoWsClose)
            {
                sb.AppendLine("  async webSocketClose(ws, code, reason, wasClean) {");
                sb.AppendLine("    const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"    await session.exports[\"sharpflare_do_ws_close_{doName}\"](id, ws, code, reason ?? \"\", Boolean(wasClean));");
                sb.AppendLine("  }");
            }
            if (hasDoWsError)
            {
                sb.AppendLine("  async webSocketError(ws, error) {");
                sb.AppendLine("    const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"    await session.exports[\"sharpflare_do_ws_error_{doName}\"](id, ws, String(error ?? \"WebSocket error\"));");
                sb.AppendLine("  }");
            }

            sb.AppendLine("}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string BuildManifest(
        string assemblyName,
        long wasmSize,
        bool hasFetch,
        bool hasScheduled,
        bool hasQueue,
        bool hasTail,
        List<string> durableObjects)
    {
        var handlers = new List<string>();
        if (hasFetch) handlers.Add("\"fetch\"");
        if (hasScheduled) handlers.Add("\"scheduled\"");
        if (hasQueue) handlers.Add("\"queue\"");
        if (hasTail) handlers.Add("\"tail\"");

        var doList = string.Join(", ", durableObjects.Select(d => $"\"{d}\""));
        return $$"""
        {
          "assemblyName": "{{assemblyName}}",
          "wasmFile": "{{assemblyName}}.wasm",
          "wasmSizeBytes": {{wasmSize}},
          "entrypoint": "shim.mjs",
          "handlers": [{{string.Join(", ", handlers)}}],
          "durableObjects": [{{doList}}]
        }
        """;
    }

    private static void CopyIfChanged(string source, string destination)
    {
        if (File.Exists(destination))
        {
            var srcInfo = new FileInfo(source);
            var dstInfo = new FileInfo(destination);
            if (srcInfo.Length == dstInfo.Length && srcInfo.LastWriteTimeUtc == dstInfo.LastWriteTimeUtc)
            {
                return;
            }
        }
        File.Copy(source, destination, overwrite: true);
    }

    private static void WriteIfChanged(string path, string content)
    {
        if (File.Exists(path) && string.Equals(File.ReadAllText(path), content, StringComparison.Ordinal))
        {
            return;
        }
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static HashSet<string> ExtractExportNames(string interopJson)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var exportsIdx = interopJson.IndexOf("\"exports\"", StringComparison.Ordinal);
        if (exportsIdx < 0) return names;

        var bracketStart = interopJson.IndexOf('[', exportsIdx);
        if (bracketStart < 0) return names;

        // Find the matching closing ']' for the top-level "exports" array
        var depth = 0;
        var inString = false;
        var escaped = false;
        var bracketEnd = -1;
        for (var i = bracketStart; i < interopJson.Length; i++)
        {
            var c = interopJson[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }

            if (c == '"') inString = true;
            else if (c == '[') depth++;
            else if (c == ']')
            {
                depth--;
                if (depth == 0)
                {
                    bracketEnd = i;
                    break;
                }
            }
        }

        if (bracketEnd <= bracketStart) return names;
        var exportsSection = interopJson.Substring(bracketStart, bracketEnd - bracketStart + 1);
        foreach (Match match in Regex.Matches(exportsSection, "\"name\"\\s*:\\s*\"([^\"]+)\""))
        {
            names.Add(match.Groups[1].Value);
        }
        return names;
    }
}
