using System.Collections;
using System.Text.Json;
using Microsoft.Build.Framework;
using SharpFlare.Sdk.Tasks;
using Xunit;

namespace SharpFlare.Tests;

public sealed class GenerateSharpFlareWorkerTaskTests : IDisposable
{
    private readonly string _tempRoot;

    public GenerateSharpFlareWorkerTaskTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "sharpflare-sdk-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private sealed class MockBuildEngine : IBuildEngine
    {
        public List<BuildErrorEventArgs> Errors { get; } = [];
        public List<BuildMessageEventArgs> Messages { get; } = [];
        public bool ContinueOnError => false;
        public int LineNumberOfTaskNode => 0;
        public int ColumnNumberOfTaskNode => 0;
        public string ProjectFileOfTaskNode => "test.csproj";

        public bool BuildProjectFile(string projectFileName, string[] targetNames, IDictionary globalProperties, IDictionary targetOutputs) => true;
        public void LogCustomEvent(CustomBuildEventArgs e) { }
        public void LogErrorEvent(BuildErrorEventArgs e) => Errors.Add(e);
        public void LogMessageEvent(BuildMessageEventArgs e) => Messages.Add(e);
        public void LogWarningEvent(BuildWarningEventArgs e) { }
    }

    private (GenerateSharpFlareWorkerTask Task, MockBuildEngine Engine, string OutputDir) CreateTask(string interopJson, string assemblyName = "TestWorker")
    {
        var targetDir = Path.Combine(_tempRoot, "bin");
        var hostingDir = Path.Combine(_tempRoot, "hosting");
        var outputDir = Path.Combine(_tempRoot, "worker-out");
        var hostScript = Path.Combine(_tempRoot, "sharpflare-host.mjs");

        Directory.CreateDirectory(targetDir);
        Directory.CreateDirectory(hostingDir);

        File.WriteAllBytes(Path.Combine(targetDir, $"{assemblyName}.wasm"), [0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00]);
        File.WriteAllText(Path.Combine(targetDir, $"{assemblyName}.netwasm.raw-adapter.mjs"), "export function createAdapter() {} export const rawAdapterMetadata = {};");
        File.WriteAllText(Path.Combine(targetDir, "interop.json"), interopJson);
        File.WriteAllText(Path.Combine(targetDir, "runtime-layout.json"), "{\"target\":\"wasm32\"}");
        File.WriteAllText(hostScript, "export function createSharpFlareHost() { return {}; }");

        // Mix of required browser/edge modules and excluded Node-only / local launcher modules
        File.WriteAllText(Path.Combine(hostingDir, "raw-export-session.mjs"), "export function openRawExportSession() {}");
        File.WriteAllText(Path.Combine(hostingDir, "wasi-platform.mjs"), "export function createWasiPlatform() {}");
        File.WriteAllText(Path.Combine(hostingDir, "wasi-filesystem.mjs"), "export function createWasiFilesystem() {}");
        File.WriteAllText(Path.Combine(hostingDir, "launcher-node.mjs"), "// should be excluded");
        File.WriteAllText(Path.Combine(hostingDir, "local-runner.mjs"), "// should be excluded");
        File.WriteAllText(Path.Combine(hostingDir, "local.mjs"), "// should be excluded");
        File.WriteAllText(Path.Combine(hostingDir, "node-web-platform.mjs"), "import fs from \"node:fs\";");
        File.WriteAllText(Path.Combine(hostingDir, "wasi-tls-node.mjs"), "import tls from 'node:tls';");

        var engine = new MockBuildEngine();
        var task = new GenerateSharpFlareWorkerTask
        {
            BuildEngine = engine,
            AssemblyName = assemblyName,
            TargetDir = targetDir,
            WorkerOutputDir = outputDir,
            NetWasmHostingRoot = hostingDir,
            SharpFlareHostScriptPath = hostScript,
        };

        return (task, engine, outputDir);
    }

    [Fact]
    public void Execute_AllHandlersAndDurableObjects_GeneratesCompleteShimAndManifest()
    {
        const string interopJson = """
            {
              "imports": [{ "module": "sharpflare.host", "name": "reqGetMethod" }],
              "exports": [
                { "name": "sharpflare_fetch" },
                { "name": "sharpflare_scheduled" },
                { "name": "sharpflare_queue" },
                { "name": "sharpflare_tail" },
                { "name": "sharpflare_do_create_Counter" },
                { "name": "sharpflare_do_release_Counter" },
                { "name": "sharpflare_do_fetch_Counter" },
                { "name": "sharpflare_do_alarm_Counter" },
                { "name": "sharpflare_do_ws_message_Counter" },
                { "name": "sharpflare_do_ws_close_Counter" },
                { "name": "sharpflare_do_ws_error_Counter" }
              ]
            }
            """;

        var (task, engine, outputDir) = CreateTask(interopJson, "FullWorker");

        var ok = task.Execute();

        Assert.True(ok);
        Assert.Empty(engine.Errors);

        // Verify shim.mjs contents
        var shim = File.ReadAllText(Path.Combine(outputDir, "shim.mjs"));
        Assert.Contains("import wasmModule from \"./FullWorker.wasm\";", shim);
        Assert.Contains("new WebAssembly.Instance(module, imports)", shim);
        Assert.Contains("createConsoleChannel", shim);
        Assert.Contains("flushConsole()", shim);
        Assert.Contains("new FinalizationRegistry", shim);
        Assert.Contains("sharpflare_do_release_Counter", shim);
        Assert.Contains("function openDurableObjectInstance(", shim);
        Assert.Contains("session.close?.().catch?.(() => {});", shim);
        Assert.Contains("new WeakRef(this)", shim);
        Assert.DoesNotContain("wasi-filesystem.mjs", shim);
        Assert.Contains("filesystem: null,", shim);
        Assert.Contains("worker.fetch = async function fetch(request, env, ctx)", shim);
        Assert.Contains("worker.scheduled = async function scheduled(controller, env, ctx)", shim);
        Assert.Contains("worker.queue = async function queue(batch, env, ctx)", shim);
        Assert.Contains("worker.tail = async function tail(events, env, ctx)", shim);
        Assert.Contains("export class Counter {", shim);
        Assert.Contains("async fetch(request)", shim);
        Assert.Contains("async alarm()", shim);
        Assert.Contains("async webSocketMessage(ws, message)", shim);
        Assert.Contains("async webSocketClose(ws, code, reason, wasClean)", shim);
        Assert.Contains("async webSocketError(ws, error)", shim);

        // Verify netwasm/ contents: wasi-filesystem.mjs is preserved on disk (only bundled if imported), while Node/local modules are excluded
        var netwasmDir = Path.Combine(outputDir, "netwasm");
        Assert.True(File.Exists(Path.Combine(netwasmDir, "raw-export-session.mjs")));
        Assert.True(File.Exists(Path.Combine(netwasmDir, "wasi-platform.mjs")));
        Assert.True(File.Exists(Path.Combine(netwasmDir, "wasi-filesystem.mjs")));
        Assert.False(File.Exists(Path.Combine(netwasmDir, "launcher-node.mjs")));
        Assert.False(File.Exists(Path.Combine(netwasmDir, "local-runner.mjs")));
        Assert.False(File.Exists(Path.Combine(netwasmDir, "local.mjs")));
        Assert.False(File.Exists(Path.Combine(netwasmDir, "node-web-platform.mjs")));
        Assert.False(File.Exists(Path.Combine(netwasmDir, "wasi-tls-node.mjs")));

        // Verify sharpflare-manifest.json
        using var manifestDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(outputDir, "sharpflare-manifest.json")));
        var root = manifestDoc.RootElement;
        Assert.Equal("FullWorker", root.GetProperty("assemblyName").GetString());
        Assert.Equal("FullWorker.wasm", root.GetProperty("wasmFile").GetString());
        Assert.Equal(8, root.GetProperty("wasmSizeBytes").GetInt64());
        Assert.Equal("shim.mjs", root.GetProperty("entrypoint").GetString());
        Assert.Equal("per-object", root.GetProperty("durableObjectSessionMode").GetString());
        Assert.Equal<string>(
            ["fetch", "scheduled", "queue", "tail"],
            root.GetProperty("handlers").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Equal<string>(
            ["Counter"],
            root.GetProperty("durableObjects").EnumerateArray().Select(e => e.GetString()!).ToArray());
    }

    [Fact]
    public void Execute_SharedDurableObjectSessionEnabled_UsesModuleSessionForDurableObjects()
    {
        const string interopJson = """
            {
              "imports": [{ "module": "sharpflare.host", "name": "reqGetMethod" }],
              "exports": [
                { "name": "sharpflare_fetch" },
                { "name": "sharpflare_do_create_Counter" },
                { "name": "sharpflare_do_release_Counter" },
                { "name": "sharpflare_do_fetch_Counter" }
              ]
            }
            """;

        var (task, engine, outputDir) = CreateTask(interopJson, "SharedDoWorker");
        task.SharedDurableObjectSession = true;

        Assert.True(task.Execute());
        Assert.Empty(engine.Errors);

        var shim = File.ReadAllText(Path.Combine(outputDir, "shim.mjs"));
        Assert.DoesNotContain("function openDurableObjectInstance(", shim);
        Assert.DoesNotContain("session.close?.()", shim);
        Assert.Contains("export class Counter {", shim);
        Assert.Contains("async _ensureInstance() {\n    const session = await getSharpFlareSession();", shim.Replace("\r\n", "\n"));

        using var manifestDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(outputDir, "sharpflare-manifest.json")));
        Assert.Equal("shared", manifestDoc.RootElement.GetProperty("durableObjectSessionMode").GetString());
    }

    [Fact]
    public void Execute_FetchOnly_OmitsUnusedHandlersAndDurableObjects()
    {
        const string interopJson = """
            {
              "imports": [],
              "exports": [{ "name": "sharpflare_fetch" }]
            }
            """;

        var (task, engine, outputDir) = CreateTask(interopJson);

        Assert.True(task.Execute());
        Assert.Empty(engine.Errors);

        var shim = File.ReadAllText(Path.Combine(outputDir, "shim.mjs"));
        Assert.Contains("worker.fetch =", shim);
        Assert.DoesNotContain("worker.scheduled =", shim);
        Assert.DoesNotContain("worker.queue =", shim);
        Assert.DoesNotContain("worker.tail =", shim);
        Assert.DoesNotContain("export class ", shim);
    }

    [Fact]
    public void Execute_WasmWithWasiFilesystemImport_EmitsCreateWasiFilesystemInShim()
    {
        var (task, engine, outputDir) = CreateTask("{\"exports\":[{\"name\":\"sharpflare_fetch\"}]}", "FsWorker");

        // Build minimal valid Wasm binary with Import Section (id = 2) importing wasi:filesystem/types@0.3.2 :: descriptor (func type 0)
        var modBytes = System.Text.Encoding.UTF8.GetBytes("wasi:filesystem/types@0.3.2");
        var fieldBytes = System.Text.Encoding.UTF8.GetBytes("descriptor");
        var payload = new List<byte>();
        payload.Add(0x01); // 1 import
        payload.Add((byte)modBytes.Length);
        payload.AddRange(modBytes);
        payload.Add((byte)fieldBytes.Length);
        payload.AddRange(fieldBytes);
        payload.Add(0x00); // kind = func
        payload.Add(0x00); // type index = 0

        var wasm = new List<byte> { 0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00 };
        wasm.Add(0x02); // Import section ID
        wasm.Add((byte)payload.Count); // < 128 bytes fits single LEB128 byte
        wasm.AddRange(payload);

        var wasmBytes = wasm.ToArray();
        Assert.True(GenerateSharpFlareWorkerTask.WasmImportsFilesystem(wasmBytes));
        File.WriteAllBytes(Path.Combine(task.TargetDir, "FsWorker.wasm"), wasmBytes);

        Assert.True(task.Execute());
        Assert.Empty(engine.Errors);

        var shim = File.ReadAllText(Path.Combine(outputDir, "shim.mjs"));
        Assert.Contains("import { createWasiFilesystem } from \"./netwasm/wasi-filesystem.mjs\";", shim);
        Assert.Contains("createWasiFilesystem(", shim);
        Assert.Contains("filesystem: fsScope,", shim);
    }

    [Fact]
    public void Execute_MissingWasmFile_ReturnsFalseAndLogsError()
    {
        var (task, engine, _) = CreateTask("{\"exports\":[]}");
        File.Delete(Path.Combine(task.TargetDir, "TestWorker.wasm"));

        var ok = task.Execute();

        Assert.False(ok);
        Assert.Single(engine.Errors);
        Assert.Contains("TestWorker.wasm", engine.Errors[0].Message);
    }

    [Fact]
    public void Execute_SecondRunWithIdenticalInputs_DoesNotRewriteShim()
    {
        var (task, _, outputDir) = CreateTask("{\"exports\":[{\"name\":\"sharpflare_fetch\"}]}");

        Assert.True(task.Execute());
        var shimPath = Path.Combine(outputDir, "shim.mjs");
        var sentinel = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(shimPath, sentinel);

        Assert.True(task.Execute());
        Assert.Equal(sentinel, File.GetLastWriteTimeUtc(shimPath));
    }

    [Fact]
    public void Execute_WasiRuntimeFlavor_ParsesWasmExportsAndCleansStaleNetWasmFiles()
    {
        var targetDir = Path.Combine(_tempRoot, "wasi-publish");
        var outputDir = Path.Combine(_tempRoot, "wasi-worker-out");
        var hostScript = Path.Combine(_tempRoot, "sharpflare-host.mjs");
        var wasiRuntimeScript = Path.Combine(_tempRoot, "sharpflare-wasi-runtime.mjs");

        Directory.CreateDirectory(targetDir);
        Directory.CreateDirectory(Path.Combine(outputDir, "netwasm"));
        File.WriteAllText(Path.Combine(outputDir, "netwasm", "stale.mjs"), "// stale");
        File.WriteAllText(Path.Combine(outputDir, "interop.json"), "{}");
        File.WriteAllText(Path.Combine(outputDir, "runtime-layout.json"), "{}");
        File.WriteAllText(Path.Combine(outputDir, "WasiApp.raw-adapter.mjs"), "// stale");

        File.WriteAllText(hostScript, "export function createSharpFlareHost() { return {}; }");
        File.WriteAllText(wasiRuntimeScript, "export function openSharpFlareWasiSession() { return {}; } export function createConsoleChannel() {}");

        // Build minimal Wasm module with Export section (id = 7)
        string[] exportedFuncs =
        [
            "sharpflare_fetch",
            "sharpflare_scheduled",
            "sharpflare_do_create_Counter",
            "sharpflare_do_release_Counter",
            "sharpflare_do_fetch_Counter",
            "sharpflare_do_alarm_Counter",
        ];

        var exportPayload = new List<byte> { (byte)exportedFuncs.Length };
        for (var i = 0; i < exportedFuncs.Length; i++)
        {
            var nameBytes = System.Text.Encoding.UTF8.GetBytes(exportedFuncs[i]);
            exportPayload.Add((byte)nameBytes.Length);
            exportPayload.AddRange(nameBytes);
            exportPayload.Add(0x00); // kind = func
            exportPayload.Add((byte)i); // func index
        }

        var wasm = new List<byte> { 0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00, 0x07 };
        WriteLebU32(wasm, (uint)exportPayload.Count);
        wasm.AddRange(exportPayload);
        File.WriteAllBytes(Path.Combine(targetDir, "WasiApp.wasm"), wasm.ToArray());

        var engine = new MockBuildEngine();
        var task = new GenerateSharpFlareWorkerTask
        {
            BuildEngine = engine,
            AssemblyName = "WasiApp",
            TargetDir = targetDir,
            WorkerOutputDir = outputDir,
            SharpFlareHostScriptPath = hostScript,
            SharpFlareWasiRuntimeScriptPath = wasiRuntimeScript,
            RuntimeFlavor = "wasi",
        };

        Assert.True(task.Execute());
        Assert.Empty(engine.Errors);

        Assert.False(Directory.Exists(Path.Combine(outputDir, "netwasm")));
        Assert.False(File.Exists(Path.Combine(outputDir, "interop.json")));
        Assert.False(File.Exists(Path.Combine(outputDir, "runtime-layout.json")));
        Assert.False(File.Exists(Path.Combine(outputDir, "WasiApp.raw-adapter.mjs")));
        Assert.True(File.Exists(Path.Combine(outputDir, "sharpflare-wasi-runtime.mjs")));
        Assert.True(File.Exists(Path.Combine(outputDir, "sharpflare-host.mjs")));
        Assert.True(File.Exists(Path.Combine(outputDir, "WasiApp.wasm")));

        var shim = File.ReadAllText(Path.Combine(outputDir, "shim.mjs"));
        Assert.Contains("openSharpFlareWasiSession", shim);
        Assert.Contains("./sharpflare-wasi-runtime.mjs", shim);
        Assert.Contains("worker.fetch = async function fetch(request, env, ctx)", shim);
        Assert.Contains("worker.scheduled = async function scheduled(controller, env, ctx)", shim);
        Assert.DoesNotContain("worker.queue =", shim);
        Assert.Contains("function openDurableObjectInstance(", shim);
        Assert.Contains("session.close?.().catch?.(() => {});", shim);
        Assert.Contains("export class Counter {", shim);
        Assert.Contains("session.durableObjectFetch(\"sharpflare_do_fetch_Counter\", id, request)", shim);
        Assert.Contains("session.durableObjectAlarm(\"sharpflare_do_alarm_Counter\", id)", shim);

        using var manifestDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(outputDir, "sharpflare-manifest.json")));
        Assert.Equal("dotnet-wasi", manifestDoc.RootElement.GetProperty("runtime").GetString());
        Assert.Equal("per-object", manifestDoc.RootElement.GetProperty("durableObjectSessionMode").GetString());
        Assert.Equal<string>(["Counter"], manifestDoc.RootElement.GetProperty("durableObjects").EnumerateArray().Select(e => e.GetString()!).ToArray());

        // Verify SharedDurableObjectSession opt-in on WASI flavor as well
        task.SharedDurableObjectSession = true;
        Assert.True(task.Execute());
        Assert.Empty(engine.Errors);

        var sharedShim = File.ReadAllText(Path.Combine(outputDir, "shim.mjs"));
        Assert.DoesNotContain("function openDurableObjectInstance(", sharedShim);
        Assert.Contains("const session = await getSharpFlareSession();", sharedShim);
        using var sharedManifestDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(outputDir, "sharpflare-manifest.json")));
        Assert.Equal("shared", sharedManifestDoc.RootElement.GetProperty("durableObjectSessionMode").GetString());
    }

    [Fact]
    public void CollectSharpFlareWasmExportsTask_ExtractsOnlyDefinedSharpFlareFunctions()
    {
        var symTable = new List<byte>
        {
            0x03, // 3 symbols
        };

        // 1. Undefined function import: sharpflare_imported (kind=0, flags=0x50 undefined|explicit, index=0, name)
        AppendFuncSymbol(symTable, flags: 0x50, index: 0, "sharpflare_imported");
        // 2. Defined non-sharpflare function: __managed__Main (kind=0, flags=0x20 exported, index=1, name)
        AppendFuncSymbol(symTable, flags: 0x20, index: 1, "__managed__Main");
        // 3. Defined sharpflare function: sharpflare_fetch (kind=0, flags=0x20 exported, index=2, name)
        AppendFuncSymbol(symTable, flags: 0x20, index: 2, "sharpflare_fetch");

        var linkingSection = new List<byte>();
        var sectionName = System.Text.Encoding.UTF8.GetBytes("linking");
        linkingSection.Add((byte)sectionName.Length);
        linkingSection.AddRange(sectionName);
        linkingSection.Add(0x02); // linking version 2
        linkingSection.Add(0x08); // WASM_SYMBOL_TABLE
        WriteLebU32(linkingSection, (uint)symTable.Count);
        linkingSection.AddRange(symTable);

        var wasmObj = new List<byte> { 0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00, 0x00 };
        WriteLebU32(wasmObj, (uint)linkingSection.Count);
        wasmObj.AddRange(linkingSection);

        var objPath = Path.Combine(_tempRoot, "Test.o");
        File.WriteAllBytes(objPath, wasmObj.ToArray());

        var engine = new MockBuildEngine();
        var collectTask = new CollectSharpFlareWasmExportsTask
        {
            BuildEngine = engine,
            NativeObjectPath = objPath,
        };

        Assert.True(collectTask.Execute());
        Assert.Empty(engine.Errors);
        Assert.Equal(["-Wl,--export=sharpflare_fetch"], collectTask.LinkerArgs.Select(i => i.ItemSpec).ToArray());
    }

    private static void AppendFuncSymbol(List<byte> target, byte flags, byte index, string name)
    {
        var utf8 = System.Text.Encoding.UTF8.GetBytes(name);
        target.Add(0x00); // SYMTAB_FUNCTION
        target.Add(flags);
        target.Add(index);
        target.Add((byte)utf8.Length);
        target.AddRange(utf8);
    }

    private static void WriteLebU32(List<byte> target, uint value)
    {
        do
        {
            var b = (byte)(value & 0x7F);
            value >>= 7;
            if (value != 0) b |= 0x80;
            target.Add(b);
        }
        while (value != 0);
    }
}
