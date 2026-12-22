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

    public string NetWasmHostingRoot { get; set; } = string.Empty;

    [Required]
    public string SharpFlareHostScriptPath { get; set; } = string.Empty;

    public string SharpFlareWasiRuntimeScriptPath { get; set; } = string.Empty;

    public string RuntimeFlavor { get; set; } = "netwasm";

    public bool SharedDurableObjectSession { get; set; }

    public override bool Execute()
    {
        try
        {
            if (string.Equals(RuntimeFlavor, "wasi", StringComparison.OrdinalIgnoreCase))
            {
                return ExecuteWasi();
            }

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
            if (string.IsNullOrWhiteSpace(NetWasmHostingRoot) || !Directory.Exists(NetWasmHostingRoot))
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
            var staleWasiRuntime = Path.Combine(WorkerOutputDir, "sharpflare-wasi-runtime.mjs");
            if (File.Exists(staleWasiRuntime))
            {
                File.Delete(staleWasiRuntime);
            }

            var netwasmDestDir = Path.Combine(WorkerOutputDir, "netwasm");
            Directory.CreateDirectory(netwasmDestDir);

            CopyIfChanged(wasmSrc, Path.Combine(WorkerOutputDir, $"{AssemblyName}.wasm"));
            CopyIfChanged(adapterSrc, Path.Combine(WorkerOutputDir, $"{AssemblyName}.raw-adapter.mjs"));
            CopyIfChanged(interopSrc, Path.Combine(WorkerOutputDir, "interop.json"));
            CopyIfChanged(layoutSrc, Path.Combine(WorkerOutputDir, "runtime-layout.json"));
            CopyIfChanged(SharpFlareHostScriptPath, Path.Combine(WorkerOutputDir, "sharpflare-host.mjs"));

            var copiedHostingFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.GetFiles(NetWasmHostingRoot, "*.mjs"))
            {
                var fileName = Path.GetFileName(file);
                if (ShouldExcludeHostingModule(file, fileName))
                {
                    continue;
                }
                copiedHostingFiles.Add(fileName);
                CopyIfChanged(file, Path.Combine(netwasmDestDir, fileName));
            }

            foreach (var existing in Directory.GetFiles(netwasmDestDir, "*.mjs"))
            {
                if (!copiedHostingFiles.Contains(Path.GetFileName(existing)))
                {
                    File.Delete(existing);
                }
            }

            var wasmBytes = File.ReadAllBytes(wasmSrc);
            var usesWasiFilesystem = WasmImportsFilesystem(wasmBytes);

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

            var shim = BuildShim(
                AssemblyName,
                hasFetch,
                hasScheduled,
                hasQueue,
                hasTail,
                durableObjects,
                exportNames,
                usesWasiFilesystem,
                SharedDurableObjectSession);
            WriteIfChanged(Path.Combine(WorkerOutputDir, "shim.mjs"), shim);

            var wasmSize = wasmBytes.LongLength;
            var manifest = BuildManifest(AssemblyName, "netwasm", wasmSize, hasFetch, hasScheduled, hasQueue, hasTail, durableObjects, SharedDurableObjectSession);
            WriteIfChanged(Path.Combine(WorkerOutputDir, "sharpflare-manifest.json"), manifest);

            Log.LogMessage(MessageImportance.High,
                $"SharpFlare: Emitted Cloudflare Worker bundle [netwasm] to '{WorkerOutputDir}' ({wasmSize / 1024.0:F1} KB wasm; handlers: {DescribeHandlers(hasFetch, hasScheduled, hasQueue, hasTail, durableObjects)}).");

            return true;
        }
        catch (Exception ex)
        {
            Log.LogErrorFromException(ex, showStackTrace: true);
            return false;
        }
    }

    private bool ExecuteWasi()
    {
        var wasmSrc = Path.Combine(TargetDir, $"{AssemblyName}.wasm");
        if (!File.Exists(wasmSrc))
        {
            var bareWasmSrc = Path.Combine(TargetDir, AssemblyName);
            if (File.Exists(bareWasmSrc))
            {
                wasmSrc = bareWasmSrc;
            }
            else
            {
                Log.LogError($"SharpFlare: Expected NativeAOT WASI output '{wasmSrc}' was not found.");
                return false;
            }
        }

        if (!File.Exists(SharpFlareHostScriptPath))
        {
            Log.LogError($"SharpFlare: Host script '{SharpFlareHostScriptPath}' was not found.");
            return false;
        }

        var wasiRuntimePath = !string.IsNullOrWhiteSpace(SharpFlareWasiRuntimeScriptPath)
            ? SharpFlareWasiRuntimeScriptPath
            : Path.Combine(Path.GetDirectoryName(SharpFlareHostScriptPath) ?? string.Empty, "sharpflare-wasi-runtime.mjs");

        if (!File.Exists(wasiRuntimePath))
        {
            Log.LogError($"SharpFlare: WASI runtime script '{wasiRuntimePath}' was not found.");
            return false;
        }

        Directory.CreateDirectory(WorkerOutputDir);

        // Clean up any stale NetWasm artifacts if the project switched TFM from net10.0-netwasm to net12.0-wasi.
        var staleNetWasmDir = Path.Combine(WorkerOutputDir, "netwasm");
        if (Directory.Exists(staleNetWasmDir))
        {
            Directory.Delete(staleNetWasmDir, recursive: true);
        }
        foreach (var staleFile in new[]
        {
            Path.Combine(WorkerOutputDir, $"{AssemblyName}.raw-adapter.mjs"),
            Path.Combine(WorkerOutputDir, "interop.json"),
            Path.Combine(WorkerOutputDir, "runtime-layout.json"),
        })
        {
            if (File.Exists(staleFile))
            {
                File.Delete(staleFile);
            }
        }

        CopyIfChanged(wasmSrc, Path.Combine(WorkerOutputDir, $"{AssemblyName}.wasm"));
        CopyIfChanged(SharpFlareHostScriptPath, Path.Combine(WorkerOutputDir, "sharpflare-host.mjs"));
        CopyIfChanged(wasiRuntimePath, Path.Combine(WorkerOutputDir, "sharpflare-wasi-runtime.mjs"));

        var wasmBytes = File.ReadAllBytes(wasmSrc);
        var exportNames = ExtractWasmExportNames(wasmBytes);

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

        var shim = BuildWasiShim(
            AssemblyName,
            hasFetch,
            hasScheduled,
            hasQueue,
            hasTail,
            durableObjects,
            exportNames,
            SharedDurableObjectSession);
        WriteIfChanged(Path.Combine(WorkerOutputDir, "shim.mjs"), shim);

        var wasmSize = wasmBytes.LongLength;
        var manifest = BuildManifest(AssemblyName, "dotnet-wasi", wasmSize, hasFetch, hasScheduled, hasQueue, hasTail, durableObjects, SharedDurableObjectSession);
        WriteIfChanged(Path.Combine(WorkerOutputDir, "sharpflare-manifest.json"), manifest);

        Log.LogMessage(MessageImportance.High,
            $"SharpFlare: Emitted Cloudflare Worker bundle [dotnet-wasi] to '{WorkerOutputDir}' ({wasmSize / 1024.0:F1} KB wasm; handlers: {DescribeHandlers(hasFetch, hasScheduled, hasQueue, hasTail, durableObjects)}).");

        return true;
    }

    internal static bool ShouldExcludeHostingModule(string filePath, string fileName)
    {
        if (fileName.StartsWith("launcher-", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("local-", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("local.mjs", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Exclude modules that reference Node-only built-ins (node:fs, node:net, node:path, etc.)
        var content = File.ReadAllText(filePath);
        return content.IndexOf("\"node:", StringComparison.Ordinal) >= 0
            || content.IndexOf("'node:", StringComparison.Ordinal) >= 0;
    }

    internal static bool WasmImportsFilesystem(byte[] wasmBytes)
    {
        try
        {
            if (wasmBytes is null || wasmBytes.Length < 8)
            {
                return false;
            }

            // Verify Wasm magic (\0asm) and version 1
            if (wasmBytes[0] != 0x00 || wasmBytes[1] != 0x61 || wasmBytes[2] != 0x73 || wasmBytes[3] != 0x6D
                || wasmBytes[4] != 0x01 || wasmBytes[5] != 0x00 || wasmBytes[6] != 0x00 || wasmBytes[7] != 0x00)
            {
                return false;
            }

            var pos = 8;
            while (pos < wasmBytes.Length)
            {
                var sectionId = wasmBytes[pos++];
                if (!TryReadLebU32(wasmBytes, ref pos, out var sectionSize))
                {
                    return false;
                }

                if (sectionSize > (uint)(wasmBytes.Length - pos))
                {
                    return false;
                }

                var sectionEnd = pos + (int)sectionSize;
                if (sectionId == 2) // Import section
                {
                    return ParseImportSectionHasFilesystem(wasmBytes, pos, sectionEnd);
                }

                pos = sectionEnd;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool ParseImportSectionHasFilesystem(byte[] bytes, int pos, int sectionEnd)
    {
        if (!TryReadLebU32(bytes, ref pos, out var count))
        {
            return false;
        }

        for (uint i = 0; i < count && pos < sectionEnd; i++)
        {
            if (!TryReadUtf8String(bytes, ref pos, sectionEnd, out var moduleName))
            {
                return false;
            }

            if (moduleName.StartsWith("wasi:filesystem/", StringComparison.Ordinal))
            {
                return true;
            }

            // Skip field name
            if (!TryReadUtf8String(bytes, ref pos, sectionEnd, out _))
            {
                return false;
            }

            if (pos >= sectionEnd)
            {
                return false;
            }

            var kind = bytes[pos++];
            switch (kind)
            {
                case 0x00: // func: typeidx
                    if (!TryReadLebU32(bytes, ref pos, out _)) return false;
                    break;
                case 0x01: // table: reftype + limits
                    if (!TrySkipRefType(bytes, ref pos, sectionEnd)) return false;
                    if (!TrySkipLimits(bytes, ref pos, sectionEnd)) return false;
                    break;
                case 0x02: // mem: limits
                    if (!TrySkipLimits(bytes, ref pos, sectionEnd)) return false;
                    break;
                case 0x03: // global: valtype + mutability
                    if (!TrySkipValType(bytes, ref pos, sectionEnd)) return false;
                    if (pos >= sectionEnd) return false;
                    pos++;
                    break;
                case 0x04: // tag: attr byte + typeidx
                    if (pos >= sectionEnd) return false;
                    pos++;
                    if (!TryReadLebU32(bytes, ref pos, out _)) return false;
                    break;
                default:
                    return false;
            }
        }

        return false;
    }

    private static bool TrySkipRefType(byte[] bytes, ref int pos, int limit)
    {
        if (pos >= limit) return false;
        var b = bytes[pos++];
        if (b == 0x63 || b == 0x64) // (ref null ht) / (ref ht)
        {
            return TryReadLebS33(bytes, ref pos, limit);
        }
        return true;
    }

    private static bool TrySkipValType(byte[] bytes, ref int pos, int limit)
    {
        if (pos >= limit) return false;
        var b = bytes[pos++];
        if (b == 0x63 || b == 0x64)
        {
            return TryReadLebS33(bytes, ref pos, limit);
        }
        return true;
    }

    private static bool TrySkipLimits(byte[] bytes, ref int pos, int limit)
    {
        if (pos >= limit) return false;
        var flags = bytes[pos++];
        if (!TryReadLebU64(bytes, ref pos, limit)) return false;
        if ((flags & 0x01) != 0)
        {
            if (!TryReadLebU64(bytes, ref pos, limit)) return false;
        }
        return true;
    }

    internal static HashSet<string> ExtractWasmExportNames(byte[] wasmBytes)
    {
        var exports = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (wasmBytes is null || wasmBytes.Length < 8)
            {
                return exports;
            }

            if (wasmBytes[0] != 0x00 || wasmBytes[1] != 0x61 || wasmBytes[2] != 0x73 || wasmBytes[3] != 0x6D
                || wasmBytes[4] != 0x01 || wasmBytes[5] != 0x00 || wasmBytes[6] != 0x00 || wasmBytes[7] != 0x00)
            {
                return exports;
            }

            var pos = 8;
            while (pos < wasmBytes.Length)
            {
                var sectionId = wasmBytes[pos++];
                if (!TryReadLebU32(wasmBytes, ref pos, out var sectionSize))
                {
                    break;
                }
                if (sectionSize > (uint)(wasmBytes.Length - pos))
                {
                    break;
                }

                var sectionEnd = pos + (int)sectionSize;
                if (sectionId == 7) // Export section
                {
                    if (TryReadLebU32(wasmBytes, ref pos, out var count))
                    {
                        for (uint i = 0; i < count && pos < sectionEnd; i++)
                        {
                            if (!TryReadUtf8String(wasmBytes, ref pos, sectionEnd, out var exportName))
                            {
                                break;
                            }
                            if (pos >= sectionEnd)
                            {
                                break;
                            }
                            var kind = wasmBytes[pos++];
                            if (!TryReadLebU32(wasmBytes, ref pos, out _))
                            {
                                break;
                            }
                            if (kind == 0x00) // Function export
                            {
                                exports.Add(exportName);
                            }
                        }
                    }
                    break;
                }
                pos = sectionEnd;
            }
        }
        catch
        {
            // Return whatever was parsed safely
        }
        return exports;
    }

    internal static bool TryReadUtf8String(byte[] bytes, ref int pos, int limit, out string value)
    {
        value = string.Empty;
        if (!TryReadLebU32(bytes, ref pos, out var len))
        {
            return false;
        }
        if (len > (uint)(limit - pos))
        {
            return false;
        }
        value = Encoding.UTF8.GetString(bytes, pos, (int)len);
        pos += (int)len;
        return true;
    }

    internal static bool TryReadLebU32(byte[] bytes, ref int pos, out uint value)
    {
        value = 0;
        var shift = 0;
        while (pos < bytes.Length)
        {
            var b = bytes[pos++];
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return true;
            }
            shift += 7;
            if (shift >= 35)
            {
                return false;
            }
        }
        return false;
    }

    private static bool TryReadLebU64(byte[] bytes, ref int pos, int limit)
    {
        var shift = 0;
        while (pos < limit)
        {
            var b = bytes[pos++];
            if ((b & 0x80) == 0)
            {
                return true;
            }
            shift += 7;
            if (shift >= 70)
            {
                return false;
            }
        }
        return false;
    }

    private static bool TryReadLebS33(byte[] bytes, ref int pos, int limit)
    {
        var shift = 0;
        while (pos < limit)
        {
            var b = bytes[pos++];
            if ((b & 0x80) == 0)
            {
                return true;
            }
            shift += 7;
            if (shift >= 42)
            {
                return false;
            }
        }
        return false;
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
        HashSet<string> exportNames,
        bool usesWasiFilesystem,
        bool sharedDurableObjectSession)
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
        if (usesWasiFilesystem)
        {
            sb.AppendLine("import { createWasiFilesystem } from \"./netwasm/wasi-filesystem.mjs\";");
        }
        sb.AppendLine("import { createManagedExceptionOutput } from \"./netwasm/managed-exception-output.mjs\";");
        sb.AppendLine();
        sb.AppendLine("const utf8Decoder = new TextDecoder(\"utf-8\");");
        sb.AppendLine();
        sb.AppendLine("function createConsoleChannel(writeFn) {");
        sb.AppendLine("  let buffer = \"\";");
        sb.AppendLine("  const sink = Object.freeze({");
        sb.AppendLine("    write(bytes) {");
        sb.AppendLine("      buffer += utf8Decoder.decode(bytes, { stream: true });");
        sb.AppendLine("      const lines = buffer.split(/\\r?\\n/);");
        sb.AppendLine("      buffer = lines.pop() ?? \"\";");
        sb.AppendLine("      for (const line of lines) writeFn(line);");
        sb.AppendLine("    },");
        sb.AppendLine("  });");
        sb.AppendLine("  return {");
        sb.AppendLine("    sink,");
        sb.AppendLine("    flush() {");
        sb.AppendLine("      buffer += utf8Decoder.decode();");
        sb.AppendLine("      if (buffer.length > 0) {");
        sb.AppendLine("        const lines = buffer.split(/\\r?\\n/);");
        sb.AppendLine("        buffer = \"\";");
        sb.AppendLine("        for (const line of lines) {");
        sb.AppendLine("          if (line.length > 0) writeFn(line);");
        sb.AppendLine("        }");
        sb.AppendLine("      }");
        sb.AppendLine("    },");
        sb.AppendLine("  };");
        sb.AppendLine("}");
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
        sb.AppendLine("const stdoutChannel = createConsoleChannel((line) => console.log(line));");
        sb.AppendLine("const stderrChannel = createConsoleChannel((line) => console.error(line));");
        sb.AppendLine("const stdoutSink = stdoutChannel.sink;");
        sb.AppendLine("const stderrSink = stderrChannel.sink;");
        sb.AppendLine("function flushConsole() {");
        sb.AppendLine("  stdoutChannel.flush();");
        sb.AppendLine("  stderrChannel.flush();");
        sb.AppendLine("}");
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
        sb.AppendLine("    const p = openSession(() => {");
        sb.AppendLine("      if (sessionPromise === p) sessionPromise = null;");
        sb.AppendLine("    }).catch((err) => {");
        sb.AppendLine("      flushConsole();");
        sb.AppendLine("      if (sessionPromise === p) sessionPromise = null;");
        sb.AppendLine("      throw err;");
        sb.AppendLine("    });");
        sb.AppendLine("    sessionPromise = p;");
        sb.AppendLine("  }");
        sb.AppendLine("  return sessionPromise;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("async function openSession(onFailure) {");
        if (usesWasiFilesystem)
        {
            sb.AppendLine("  const fsScope = createWasiFilesystem(Object.freeze({");
            sb.AppendLine("    hostFiles: null,");
            sb.AppendLine("    preopens: Object.freeze([]),");
            sb.AppendLine("  }));");
        }
        sb.AppendLine("  const wasi = createWasiImports(Object.freeze({");
        sb.AppendLine("    arguments: wasiArgs,");
        sb.AppendLine("    environment: emptyEnv,");
        sb.AppendLine(usesWasiFilesystem ? "    filesystem: fsScope," : "    filesystem: null,");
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
        sb.AppendLine(usesWasiFilesystem
            ? "    releaseActions: [wasi.release, fsScope.dispose],"
            : "    releaseActions: [wasi.release],");
        sb.AppendLine("  });");
        sb.AppendLine("  session.failure.then(() => {");
        sb.AppendLine("    flushConsole();");
        sb.AppendLine("    onFailure?.();");
        sb.AppendLine("  });");
        sb.AppendLine("  return session;");
        sb.AppendLine("}");
        sb.AppendLine();

        // Worker default export
        sb.AppendLine("const worker = {};");
        if (hasFetch)
        {
            sb.AppendLine("worker.fetch = async function fetch(request, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    return await session.exports.sharpflare_fetch(request, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        if (hasScheduled)
        {
            sb.AppendLine("worker.scheduled = async function scheduled(controller, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    await session.exports.sharpflare_scheduled(controller, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        if (hasQueue)
        {
            sb.AppendLine("worker.queue = async function queue(batch, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    await session.exports.sharpflare_queue(batch, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        if (hasTail)
        {
            sb.AppendLine("worker.tail = async function tail(events, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    await session.exports.sharpflare_tail(events, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        sb.AppendLine("export default worker;");
        sb.AppendLine();

        if (durableObjects.Count > 0)
        {
            if (sharedDurableObjectSession)
            {
                sb.AppendLine("const doFinalizer = new FinalizationRegistry(({ releaseExport, id }) => {");
                sb.AppendLine("  if (!sessionPromise) return;");
                sb.AppendLine("  sessionPromise");
                sb.AppendLine("    .then((s) => { s.exports[releaseExport]?.(id); })");
                sb.AppendLine("    .catch(() => {});");
                sb.AppendLine("});");
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine("const doFinalizer = new FinalizationRegistry(({ session, releaseExport, id }) => {");
                sb.AppendLine("  try {");
                sb.AppendLine("    session.exports[releaseExport]?.(id);");
                sb.AppendLine("  } catch {}");
                sb.AppendLine("  session.close?.().catch?.(() => {});");
                sb.AppendLine("});");
                sb.AppendLine();
                sb.AppendLine("function openDurableObjectInstance(ownerRef, box, state, env, createExport, releaseExport) {");
                sb.AppendLine("  const p = openSession(() => {");
                sb.AppendLine("    if (box.instancePromise === p) box.instancePromise = null;");
                sb.AppendLine("  })");
                sb.AppendLine("    .then(async (session) => {");
                sb.AppendLine("      try {");
                sb.AppendLine("        const id = await session.exports[createExport](state, env);");
                sb.AppendLine("        return { session, id };");
                sb.AppendLine("      } catch (err) {");
                sb.AppendLine("        session.close?.().catch?.(() => {});");
                sb.AppendLine("        throw err;");
                sb.AppendLine("      }");
                sb.AppendLine("    })");
                sb.AppendLine("    .catch((err) => {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("      if (box.instancePromise === p) box.instancePromise = null;");
                sb.AppendLine("      throw err;");
                sb.AppendLine("    });");
                sb.AppendLine("  box.instancePromise = p;");
                sb.AppendLine("  p.then(({ session, id }) => {");
                sb.AppendLine("    const owner = ownerRef.deref();");
                sb.AppendLine("    if (owner) {");
                sb.AppendLine("      doFinalizer.register(owner, { session, releaseExport, id });");
                sb.AppendLine("    } else {");
                sb.AppendLine("      try {");
                sb.AppendLine("        session.exports[releaseExport]?.(id);");
                sb.AppendLine("      } catch {}");
                sb.AppendLine("      session.close?.().catch?.(() => {});");
                sb.AppendLine("    }");
                sb.AppendLine("  }, () => {});");
                sb.AppendLine("  return p;");
                sb.AppendLine("}");
                sb.AppendLine();
            }
        }

        // Exported Durable Object classes
        foreach (var doName in durableObjects)
        {
            var hasDoFetch = exportNames.Contains($"sharpflare_do_fetch_{doName}");
            var hasDoAlarm = exportNames.Contains($"sharpflare_do_alarm_{doName}");
            var hasDoWsMsg = exportNames.Contains($"sharpflare_do_ws_message_{doName}");
            var hasDoWsClose = exportNames.Contains($"sharpflare_do_ws_close_{doName}");
            var hasDoWsError = exportNames.Contains($"sharpflare_do_ws_error_{doName}");

            sb.AppendLine($"export class {doName} {{");
            if (sharedDurableObjectSession)
            {
                sb.AppendLine("  constructor(state, env) {");
                sb.AppendLine("    this._state = state;");
                sb.AppendLine("    this._env = env;");
                sb.AppendLine("    this._idPromise = null;");
                sb.AppendLine("  }");
                sb.AppendLine("  async _ensureInstance() {");
                sb.AppendLine("    const session = await getSharpFlareSession();");
                sb.AppendLine("    if (!this._idPromise) {");
                sb.AppendLine("      const ownerRef = new WeakRef(this);");
                sb.AppendLine($"      this._idPromise = Promise.resolve(session.exports[\"sharpflare_do_create_{doName}\"](this._state, this._env))");
                sb.AppendLine("        .then((id) => {");
                sb.AppendLine("          const owner = ownerRef.deref();");
                sb.AppendLine("          if (owner) {");
                sb.AppendLine($"            doFinalizer.register(owner, {{ releaseExport: \"sharpflare_do_release_{doName}\", id }});");
                sb.AppendLine("          } else {");
                sb.AppendLine($"            session.exports[\"sharpflare_do_release_{doName}\"]?.(id);");
                sb.AppendLine("          }");
                sb.AppendLine("          return id;");
                sb.AppendLine("        })");
                sb.AppendLine("        .catch((err) => {");
                sb.AppendLine("          this._idPromise = null;");
                sb.AppendLine("          throw err;");
                sb.AppendLine("        });");
                sb.AppendLine("    }");
                sb.AppendLine("    const id = await this._idPromise;");
                sb.AppendLine("    return { session, id };");
                sb.AppendLine("  }");
            }
            else
            {
                sb.AppendLine("  constructor(state, env) {");
                sb.AppendLine("    this._state = state;");
                sb.AppendLine("    this._env = env;");
                sb.AppendLine("    this._box = { instancePromise: null };");
                sb.AppendLine("  }");
                sb.AppendLine("  _ensureInstance() {");
                sb.AppendLine("    if (!this._box.instancePromise) {");
                sb.AppendLine("      return openDurableObjectInstance(");
                sb.AppendLine("        new WeakRef(this),");
                sb.AppendLine("        this._box,");
                sb.AppendLine("        this._state,");
                sb.AppendLine("        this._env,");
                sb.AppendLine($"        \"sharpflare_do_create_{doName}\",");
                sb.AppendLine($"        \"sharpflare_do_release_{doName}\"");
                sb.AppendLine("      );");
                sb.AppendLine("    }");
                sb.AppendLine("    return this._box.instancePromise;");
                sb.AppendLine("  }");
            }

            if (hasDoFetch)
            {
                sb.AppendLine("  async fetch(request) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      return await session.exports[\"sharpflare_do_fetch_{doName}\"](id, request);");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoAlarm)
            {
                sb.AppendLine("  async alarm() {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      await session.exports[\"sharpflare_do_alarm_{doName}\"](id);");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoWsMsg)
            {
                sb.AppendLine("  async webSocketMessage(ws, message) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine("      const text = typeof message === \"string\" ? message : null;");
                sb.AppendLine("      const bytes = message instanceof ArrayBuffer ? new Uint8Array(message) : null;");
                sb.AppendLine($"      await session.exports[\"sharpflare_do_ws_message_{doName}\"](id, ws, text, bytes);");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoWsClose)
            {
                sb.AppendLine("  async webSocketClose(ws, code, reason, wasClean) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      await session.exports[\"sharpflare_do_ws_close_{doName}\"](id, ws, code, reason ?? \"\", Boolean(wasClean));");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoWsError)
            {
                sb.AppendLine("  async webSocketError(ws, error) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      await session.exports[\"sharpflare_do_ws_error_{doName}\"](id, ws, String(error ?? \"WebSocket error\"));");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }

            sb.AppendLine("}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string BuildWasiShim(
        string assemblyName,
        bool hasFetch,
        bool hasScheduled,
        bool hasQueue,
        bool hasTail,
        List<string> durableObjects,
        HashSet<string> exportNames,
        bool sharedDurableObjectSession)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated by SharpFlare.Sdk (.NET NativeAOT WASI) />");
        sb.AppendLine($"import wasmModule from \"./{assemblyName}.wasm\";");
        sb.AppendLine("import { createSharpFlareHost } from \"./sharpflare-host.mjs\";");
        sb.AppendLine("import { createConsoleChannel, openSharpFlareWasiSession } from \"./sharpflare-wasi-runtime.mjs\";");
        sb.AppendLine();
        sb.AppendLine("const stdoutChannel = createConsoleChannel((line) => console.log(line));");
        sb.AppendLine("const stderrChannel = createConsoleChannel((line) => console.error(line));");
        sb.AppendLine("function flushConsole() {");
        sb.AppendLine("  stdoutChannel.flush();");
        sb.AppendLine("  stderrChannel.flush();");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("function openSession() {");
        sb.AppendLine("  return Promise.resolve().then(() => openSharpFlareWasiSession({");
        sb.AppendLine("    wasmModule,");
        sb.AppendLine("    createSharpFlareHost,");
        sb.AppendLine("    stdoutChannel,");
        sb.AppendLine("    stderrChannel,");
        sb.AppendLine("  }));");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("let sessionPromise = null;");
        sb.AppendLine();
        sb.AppendLine("export function getSharpFlareSession() {");
        sb.AppendLine("  if (!sessionPromise) {");
        sb.AppendLine("    const p = openSession().catch((err) => {");
        sb.AppendLine("      flushConsole();");
        sb.AppendLine("      if (sessionPromise === p) sessionPromise = null;");
        sb.AppendLine("      throw err;");
        sb.AppendLine("    });");
        sb.AppendLine("    sessionPromise = p;");
        sb.AppendLine("  }");
        sb.AppendLine("  return sessionPromise;");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine("const worker = {};");
        if (hasFetch)
        {
            sb.AppendLine("worker.fetch = async function fetch(request, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    return await session.fetch(request, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        if (hasScheduled)
        {
            sb.AppendLine("worker.scheduled = async function scheduled(controller, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    await session.scheduled(controller, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        if (hasQueue)
        {
            sb.AppendLine("worker.queue = async function queue(batch, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    await session.queue(batch, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        if (hasTail)
        {
            sb.AppendLine("worker.tail = async function tail(events, env, ctx) {");
            sb.AppendLine("  try {");
            sb.AppendLine("    const session = await getSharpFlareSession();");
            sb.AppendLine("    await session.tail(events, env, ctx);");
            sb.AppendLine("  } finally {");
            sb.AppendLine("    flushConsole();");
            sb.AppendLine("  }");
            sb.AppendLine("};");
        }
        sb.AppendLine("export default worker;");
        sb.AppendLine();

        if (durableObjects.Count > 0)
        {
            if (sharedDurableObjectSession)
            {
                sb.AppendLine("const doFinalizer = new FinalizationRegistry(({ releaseExport, id }) => {");
                sb.AppendLine("  if (!sessionPromise) return;");
                sb.AppendLine("  sessionPromise");
                sb.AppendLine("    .then((s) => { s.releaseDurableObject(releaseExport, id); })");
                sb.AppendLine("    .catch(() => {});");
                sb.AppendLine("});");
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine("const doFinalizer = new FinalizationRegistry(({ session, releaseExport, id }) => {");
                sb.AppendLine("  try {");
                sb.AppendLine("    session.releaseDurableObject(releaseExport, id);");
                sb.AppendLine("  } catch {}");
                sb.AppendLine("  session.close?.().catch?.(() => {});");
                sb.AppendLine("});");
                sb.AppendLine();
                sb.AppendLine("function openDurableObjectInstance(ownerRef, box, state, env, createExport, releaseExport) {");
                sb.AppendLine("  const p = openSession()");
                sb.AppendLine("    .then(async (session) => {");
                sb.AppendLine("      try {");
                sb.AppendLine("        const id = await session.createDurableObject(createExport, state, env);");
                sb.AppendLine("        return { session, id };");
                sb.AppendLine("      } catch (err) {");
                sb.AppendLine("        session.close?.().catch?.(() => {});");
                sb.AppendLine("        throw err;");
                sb.AppendLine("      }");
                sb.AppendLine("    })");
                sb.AppendLine("    .catch((err) => {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("      if (box.instancePromise === p) box.instancePromise = null;");
                sb.AppendLine("      throw err;");
                sb.AppendLine("    });");
                sb.AppendLine("  box.instancePromise = p;");
                sb.AppendLine("  p.then(({ session, id }) => {");
                sb.AppendLine("    const owner = ownerRef.deref();");
                sb.AppendLine("    if (owner) {");
                sb.AppendLine("      doFinalizer.register(owner, { session, releaseExport, id });");
                sb.AppendLine("    } else {");
                sb.AppendLine("      try {");
                sb.AppendLine("        session.releaseDurableObject(releaseExport, id);");
                sb.AppendLine("      } catch {}");
                sb.AppendLine("      session.close?.().catch?.(() => {});");
                sb.AppendLine("    }");
                sb.AppendLine("  }, () => {});");
                sb.AppendLine("  return p;");
                sb.AppendLine("}");
                sb.AppendLine();
            }
        }

        foreach (var doName in durableObjects)
        {
            var hasDoFetch = exportNames.Contains($"sharpflare_do_fetch_{doName}");
            var hasDoAlarm = exportNames.Contains($"sharpflare_do_alarm_{doName}");
            var hasDoWsMsg = exportNames.Contains($"sharpflare_do_ws_message_{doName}");
            var hasDoWsClose = exportNames.Contains($"sharpflare_do_ws_close_{doName}");
            var hasDoWsError = exportNames.Contains($"sharpflare_do_ws_error_{doName}");

            sb.AppendLine($"export class {doName} {{");
            if (sharedDurableObjectSession)
            {
                sb.AppendLine("  constructor(state, env) {");
                sb.AppendLine("    this._state = state;");
                sb.AppendLine("    this._env = env;");
                sb.AppendLine("    this._idPromise = null;");
                sb.AppendLine("  }");
                sb.AppendLine("  async _ensureInstance() {");
                sb.AppendLine("    const session = await getSharpFlareSession();");
                sb.AppendLine("    if (!this._idPromise) {");
                sb.AppendLine("      const ownerRef = new WeakRef(this);");
                sb.AppendLine($"      this._idPromise = Promise.resolve(session.createDurableObject(\"sharpflare_do_create_{doName}\", this._state, this._env))");
                sb.AppendLine("        .then((id) => {");
                sb.AppendLine("          const owner = ownerRef.deref();");
                sb.AppendLine("          if (owner) {");
                sb.AppendLine($"            doFinalizer.register(owner, {{ releaseExport: \"sharpflare_do_release_{doName}\", id }});");
                sb.AppendLine("          } else {");
                sb.AppendLine($"            session.releaseDurableObject(\"sharpflare_do_release_{doName}\", id);");
                sb.AppendLine("          }");
                sb.AppendLine("          return id;");
                sb.AppendLine("        })");
                sb.AppendLine("        .catch((err) => {");
                sb.AppendLine("          this._idPromise = null;");
                sb.AppendLine("          throw err;");
                sb.AppendLine("        });");
                sb.AppendLine("    }");
                sb.AppendLine("    const id = await this._idPromise;");
                sb.AppendLine("    return { session, id };");
                sb.AppendLine("  }");
            }
            else
            {
                sb.AppendLine("  constructor(state, env) {");
                sb.AppendLine("    this._state = state;");
                sb.AppendLine("    this._env = env;");
                sb.AppendLine("    this._box = { instancePromise: null };");
                sb.AppendLine("  }");
                sb.AppendLine("  _ensureInstance() {");
                sb.AppendLine("    if (!this._box.instancePromise) {");
                sb.AppendLine("      return openDurableObjectInstance(");
                sb.AppendLine("        new WeakRef(this),");
                sb.AppendLine("        this._box,");
                sb.AppendLine("        this._state,");
                sb.AppendLine("        this._env,");
                sb.AppendLine($"        \"sharpflare_do_create_{doName}\",");
                sb.AppendLine($"        \"sharpflare_do_release_{doName}\"");
                sb.AppendLine("      );");
                sb.AppendLine("    }");
                sb.AppendLine("    return this._box.instancePromise;");
                sb.AppendLine("  }");
            }

            if (hasDoFetch)
            {
                sb.AppendLine("  async fetch(request) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      return await session.durableObjectFetch(\"sharpflare_do_fetch_{doName}\", id, request);");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoAlarm)
            {
                sb.AppendLine("  async alarm() {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      await session.durableObjectAlarm(\"sharpflare_do_alarm_{doName}\", id);");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoWsMsg)
            {
                sb.AppendLine("  async webSocketMessage(ws, message) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      await session.durableObjectWsMessage(\"sharpflare_do_ws_message_{doName}\", id, ws, message);");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoWsClose)
            {
                sb.AppendLine("  async webSocketClose(ws, code, reason, wasClean) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      await session.durableObjectWsClose(\"sharpflare_do_ws_close_{doName}\", id, ws, code, reason ?? \"\", Boolean(wasClean));");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }
            if (hasDoWsError)
            {
                sb.AppendLine("  async webSocketError(ws, error) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      const { session, id } = await this._ensureInstance();");
                sb.AppendLine($"      await session.durableObjectWsError(\"sharpflare_do_ws_error_{doName}\", id, ws, String(error ?? \"WebSocket error\"));");
                sb.AppendLine("    } finally {");
                sb.AppendLine("      flushConsole();");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
            }

            sb.AppendLine("}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string BuildManifest(
        string assemblyName,
        string runtime,
        long wasmSize,
        bool hasFetch,
        bool hasScheduled,
        bool hasQueue,
        bool hasTail,
        List<string> durableObjects,
        bool sharedDurableObjectSession)
    {
        var handlers = new List<string>();
        if (hasFetch) handlers.Add("\"fetch\"");
        if (hasScheduled) handlers.Add("\"scheduled\"");
        if (hasQueue) handlers.Add("\"queue\"");
        if (hasTail) handlers.Add("\"tail\"");

        var doList = string.Join(", ", durableObjects.Select(d => $"\"{d}\""));
        var doSessionMode = sharedDurableObjectSession ? "shared" : "per-object";
        return $$"""
        {
          "assemblyName": "{{assemblyName}}",
          "runtime": "{{runtime}}",
          "wasmFile": "{{assemblyName}}.wasm",
          "wasmSizeBytes": {{wasmSize}},
          "entrypoint": "shim.mjs",
          "handlers": [{{string.Join(", ", handlers)}}],
          "durableObjects": [{{doList}}],
          "durableObjectSessionMode": "{{doSessionMode}}"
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
