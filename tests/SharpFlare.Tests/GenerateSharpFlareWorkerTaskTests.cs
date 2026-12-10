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
        Assert.Equal<string>(
            ["fetch", "scheduled", "queue", "tail"],
            root.GetProperty("handlers").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Equal<string>(
            ["Counter"],
            root.GetProperty("durableObjects").EnumerateArray().Select(e => e.GetString()!).ToArray());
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
}
