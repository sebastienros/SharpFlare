#!/usr/bin/env node
import { spawn, execSync } from "node:child_process";
import fs from "node:fs";
import http from "node:http";
import net from "node:net";
import os from "node:os";
import path from "node:path";
import zlib from "node:zlib";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const rootDir = path.resolve(__dirname, "..");

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms));
}

function percentile(sorted, p) {
  if (sorted.length === 0) return 0;
  const idx = Math.min(sorted.length - 1, Math.floor((p / 100) * sorted.length));
  return sorted[idx];
}

function stats(values) {
  const sorted = [...values].sort((a, b) => a - b);
  const sum = sorted.reduce((a, b) => a + b, 0);
  return {
    mean: Number((sum / Math.max(1, sorted.length)).toFixed(3)),
    p50: Number(percentile(sorted, 50).toFixed(3)),
    p95: Number(percentile(sorted, 95).toFixed(3)),
    p99: Number(percentile(sorted, 99).toFixed(3)),
    min: Number((sorted[0] ?? 0).toFixed(3)),
    max: Number((sorted[sorted.length - 1] ?? 0).toFixed(3)),
  };
}

function parseServerTiming(header) {
  if (!header) return null;
  const m = header.match(/dur=([0-9.]+)/);
  return m ? Number(m[1]) : null;
}

function findWorkerdInNodeModules(nmDir) {
  const cfDir = path.join(nmDir, "@cloudflare");
  if (!fs.existsSync(cfDir)) return null;
  const exeName = process.platform === "win32" ? "workerd.exe" : "workerd";
  for (const entry of fs.readdirSync(cfDir)) {
    if (!entry.startsWith("workerd-")) continue;
    const candidate = path.join(cfDir, entry, "bin", exeName);
    if (fs.existsSync(candidate)) return candidate;
  }
  return null;
}

function resolveWorkerdBin() {
  if (process.env.WORKERD_BIN && fs.existsSync(process.env.WORKERD_BIN)) {
    return process.env.WORKERD_BIN;
  }

  // Check local node_modules walking up from rootDir
  let cur = rootDir;
  while (true) {
    const found = findWorkerdInNodeModules(path.join(cur, "node_modules"));
    if (found) return found;
    const parent = path.dirname(cur);
    if (parent === cur) break;
    cur = parent;
  }

  // Check PATH
  try {
    const cmd = process.platform === "win32" ? "where workerd" : "which workerd";
    const onPath = execSync(cmd, { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] })
      .trim()
      .split(/\r?\n/)[0];
    if (onPath && fs.existsSync(onPath)) return onPath;
  } catch {}

  // Check npm _npx cache (populated by `npx --yes wrangler --version`)
  let npmCache = path.join(os.homedir(), ".npm");
  try {
    npmCache = execSync("npm config get cache", { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] }).trim() || npmCache;
  } catch {}
  const npxDir = path.join(npmCache, "_npx");
  if (fs.existsSync(npxDir)) {
    const candidates = [];
    for (const hash of fs.readdirSync(npxDir)) {
      const found = findWorkerdInNodeModules(path.join(npxDir, hash, "node_modules"));
      if (found) {
        candidates.push({ bin: found, mtimeMs: fs.statSync(found).mtimeMs });
      }
    }
    candidates.sort((a, b) => b.mtimeMs - a.mtimeMs);
    if (candidates.length > 0) return candidates[0].bin;
  }

  throw new Error("Unable to locate workerd binary. Set WORKERD_BIN or ensure wrangler is installed.");
}

async function warmHttpClient() {
  const srv = http.createServer((req, res) => {
    req.resume();
    req.on("end", () => {
      res.writeHead(200, {
        "content-type": "text/plain",
        "server-timing": "handler;dur=0.001",
      });
      res.end("Hello, World!");
    });
  });
  await new Promise((resolve) => srv.listen(0, "127.0.0.1", resolve));
  const addr = srv.address();
  const url = `http://127.0.0.1:${addr.port}/`;
  try {
    await Promise.all(
      Array.from({ length: 16 }, async () => {
        for (let i = 0; i < 100; i++) {
          const r1 = await fetch(url);
          parseServerTiming(r1.headers.get("server-timing"));
          await r1.arrayBuffer();
          const r2 = await fetch(url, {
            method: "POST",
            headers: { "content-type": "application/json" },
            body: '{"id":1}',
          });
          parseServerTiming(r2.headers.get("server-timing"));
          await r2.arrayBuffer();
        }
      })
    );
  } finally {
    await new Promise((resolve) => srv.close(resolve));
  }
}

function prepareBundle(workerDir, extraEnv = {}) {
  const outDir = fs.mkdtempSync(path.join(os.tmpdir(), "sharpflare-bench-"));
  execSync(`npx --yes wrangler deploy --dry-run --outdir "${outDir}"`, {
    cwd: workerDir,
    stdio: "pipe",
    env: { ...process.env, ...extraEnv, CI: "1", WRANGLER_SEND_METRICS: "false" },
  });

  let totalRaw = 0;
  let totalGzip = 0;
  let totalBrotli = 0;
  let wasmRaw = 0;
  let wasmGzip = 0;
  let wasmBrotli = 0;
  let jsRaw = 0;
  let jsGzip = 0;
  let jsBrotli = 0;
  const jsFiles = [];
  const wasmFiles = [];
  const brotliOpts = { params: { [zlib.constants.BROTLI_PARAM_QUALITY]: 11 } };

  function walk(dir, relPrefix = "") {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      const rel = relPrefix ? `${relPrefix}/${entry.name}` : entry.name;
      if (entry.isDirectory()) {
        walk(full, rel);
      } else {
        // Wrangler --outdir writes unuploaded source maps (*.map) and README.md; skip them
        // so bundle size matches Wrangler's actual uploaded Worker payload.
        if (entry.name.endsWith(".map") || entry.name === "README.md") {
          continue;
        }
        const bytes = fs.readFileSync(full);
        const gz = zlib.gzipSync(bytes, { level: 9 });
        const br = zlib.brotliCompressSync(bytes, brotliOpts);
        totalRaw += bytes.length;
        totalGzip += gz.length;
        totalBrotli += br.length;
        if (entry.name.endsWith(".wasm")) {
          wasmRaw += bytes.length;
          wasmGzip += gz.length;
          wasmBrotli += br.length;
          wasmFiles.push(rel);
        } else {
          jsRaw += bytes.length;
          jsGzip += gz.length;
          jsBrotli += br.length;
          if (entry.name.endsWith(".js") || entry.name.endsWith(".mjs")) {
            jsFiles.push(rel);
          }
        }
      }
    }
  }
  walk(outDir);

  if (jsFiles.length === 0) {
    fs.rmSync(outDir, { recursive: true, force: true });
    throw new Error(`No JS entry module emitted in ${outDir} for ${workerDir}`);
  }

  // Write minimal in-process KV backing service for workerd's kvNamespace binding
  fs.writeFileSync(
    path.join(outDir, "__bench_kv.mjs"),
    `const store = new Map();
export default {
  async fetch(req) {
    const key = new URL(req.url).pathname;
    if (req.method === "PUT") {
      store.set(key, await req.arrayBuffer());
      return new Response(null, { status: 200 });
    }
    if (req.method === "GET") {
      const val = store.get(key);
      return val !== undefined ? new Response(val, { status: 200 }) : new Response(null, { status: 404 });
    }
    if (req.method === "DELETE") {
      store.delete(key);
      return new Response(null, { status: 200 });
    }
    return new Response(null, { status: 405 });
  }
};
`
  );

  const entryFile = jsFiles[0];
  const otherJsFiles = jsFiles.slice(1);
  const moduleEntries = [
    `(name = ${JSON.stringify(entryFile)}, esModule = embed ${JSON.stringify(entryFile)})`,
    ...otherJsFiles.map((f) => `(name = ${JSON.stringify(f)}, esModule = embed ${JSON.stringify(f)})`),
    ...wasmFiles.map((w) => `(name = ${JSON.stringify(w)}, wasm = embed ${JSON.stringify(w)})`),
  ].join(",\n    ");

  return {
    outDir,
    moduleEntries,
    bundle: {
      totalRawKb: Number((totalRaw / 1024).toFixed(1)),
      totalGzipKb: Number((totalGzip / 1024).toFixed(1)),
      totalBrotliKb: Number((totalBrotli / 1024).toFixed(1)),
      wasmRawKb: Number((wasmRaw / 1024).toFixed(1)),
      wasmGzipKb: Number((wasmGzip / 1024).toFixed(1)),
      wasmBrotliKb: Number((wasmBrotli / 1024).toFixed(1)),
      jsRawKb: Number((jsRaw / 1024).toFixed(1)),
      jsGzipKb: Number((jsGzip / 1024).toFixed(1)),
      jsBrotliKb: Number((jsBrotli / 1024).toFixed(1)),
    },
    cleanup() {
      fs.rmSync(outDir, { recursive: true, force: true });
    },
  };
}

function getWorkerdRssMb(pid) {
  if (process.platform === "win32") return null;
  try {
    const out = execSync(`ps -o rss= -p ${pid}`, { encoding: "utf8" }).trim();
    const rssKb = Number(out);
    if (!Number.isFinite(rssKb) || rssKb <= 0) return null;
    return Number((rssKb / 1024).toFixed(1));
  } catch {
    return null;
  }
}

async function waitForTcpPort(port, proc, getLogs, deadline) {
  while (Date.now() < deadline) {
    if (proc.exitCode !== null) {
      throw new Error(`workerd exited prematurely (${proc.exitCode}):\n${getLogs()}`);
    }
    const connected = await new Promise((resolve) => {
      const sock = net.connect({ host: "127.0.0.1", port }, () => {
        sock.destroy();
        resolve(true);
      });
      sock.on("error", () => {
        sock.destroy();
        resolve(false);
      });
    });
    if (connected) return;
    await sleep(25);
  }
  throw new Error(`Timed out waiting for workerd port ${port}:\n${getLogs()}`);
}

async function startWorkerd(workerdBin, prepared, fallbackPort) {
  const useControlFd = process.platform !== "win32";
  const bindPort = useControlFd ? 0 : fallbackPort;
  const capnpPath = path.join(prepared.outDir, `bench-${fallbackPort}.capnp`);
  fs.writeFileSync(
    capnpPath,
    `using Workerd = import "/workerd/workerd.capnp";

const config :Workerd.Config = (
  services = [
    (name = "main", worker = .mainWorker),
    (name = "kv", worker = .kvWorker),
  ],
  sockets = [
    (name = "http", address = "127.0.0.1:${bindPort}", http = (), service = "main"),
  ],
);

const mainWorker :Workerd.Worker = (
  modules = [
    ${prepared.moduleEntries}
  ],
  compatibilityDate = "2026-01-01",
  bindings = [
    (name = "BENCH_KV", kvNamespace = "kv"),
  ],
);

const kvWorker :Workerd.Worker = (
  modules = [
    (name = "__bench_kv.mjs", esModule = embed "__bench_kv.mjs"),
  ],
  compatibilityDate = "2026-01-01",
);
`
  );

  const args = useControlFd ? ["serve", "--control-fd", "3", capnpPath] : ["serve", capnpPath];
  const stdio = useControlFd ? ["ignore", "pipe", "pipe", "pipe"] : ["ignore", "pipe", "pipe"];
  const proc = spawn(workerdBin, args, {
    cwd: prepared.outDir,
    stdio,
  });

  let logs = "";
  proc.stdout.on("data", (d) => { logs += d.toString(); });
  proc.stderr.on("data", (d) => { logs += d.toString(); });

  async function stop() {
    if (proc.exitCode === null) {
      try { proc.kill("SIGTERM"); } catch {}
      await Promise.race([
        new Promise((resolve) => proc.once("exit", resolve)),
        sleep(2500),
      ]);
      if (proc.exitCode === null) {
        try { proc.kill("SIGKILL"); } catch {}
        await Promise.race([
          new Promise((resolve) => proc.once("exit", resolve)),
          sleep(1000),
        ]);
      }
    }
    proc.stdout?.destroy();
    proc.stderr?.destroy();
    proc.stdio[3]?.destroy();
  }

  const deadline = Date.now() + 30_000;
  try {
    let listeningPort = fallbackPort;
    if (useControlFd) {
      listeningPort = await new Promise((resolve, reject) => {
        let ctrlBuf = "";
        const timer = setTimeout(() => {
          reject(new Error(`Timed out waiting for workerd control-fd:\n${logs}`));
        }, Math.max(1, deadline - Date.now()));

        proc.stdio[3].on("data", (chunk) => {
          ctrlBuf += chunk.toString();
          const lines = ctrlBuf.split("\n");
          ctrlBuf = lines.pop() ?? "";
          for (const line of lines) {
            if (!line.trim()) continue;
            try {
              const msg = JSON.parse(line);
              if (msg.event === "listen" && msg.socket === "http" && typeof msg.port === "number") {
                clearTimeout(timer);
                resolve(msg.port);
                return;
              }
            } catch {}
          }
        });

        proc.once("exit", (code) => {
          clearTimeout(timer);
          reject(new Error(`workerd exited prematurely (${code}):\n${logs}`));
        });
      });
    } else {
      await waitForTcpPort(fallbackPort, proc, () => logs, deadline);
    }

    return {
      pid: proc.pid,
      url: `http://127.0.0.1:${listeningPort}`,
      stop,
    };
  } catch (err) {
    await stop();
    throw err;
  }
}

async function runLoad(url, init, totalRequests, concurrency, warmupRequests = 40) {
  // Warmup
  for (let i = 0; i < warmupRequests; i++) {
    const res = await fetch(url, init);
    if (!res.ok) throw new Error(`Warmup failed (${res.status}): ${await res.text()}`);
    await res.arrayBuffer();
  }

  const latencies = [];
  const serverTimings = [];
  let nextIdx = 0;
  const startedAt = performance.now();

  async function workerLoop() {
    while (true) {
      const idx = nextIdx++;
      if (idx >= totalRequests) return;
      const t0 = performance.now();
      const res = await fetch(url, init);
      await res.arrayBuffer();
      const t1 = performance.now();
      if (!res.ok) throw new Error(`Request failed (${res.status})`);
      latencies.push(t1 - t0);
      const st = parseServerTiming(res.headers.get("server-timing"));
      if (st !== null) serverTimings.push(st);
    }
  }

  await Promise.all(Array.from({ length: concurrency }, () => workerLoop()));
  const totalSec = (performance.now() - startedAt) / 1000;
  return {
    requests: totalRequests,
    concurrency,
    rps: Number((totalRequests / totalSec).toFixed(1)),
    latencyMs: stats(latencies),
    handlerMs: serverTimings.length > 0 ? stats(serverTimings) : null,
  };
}

async function benchmarkRuntime(workerdBin, name, workerDir, basePort, extraEnv = {}) {
  console.log(`\n========================================`);
  console.log(`Benchmarking: ${name}`);
  console.log(`========================================`);

  const prepared = prepareBundle(workerDir, extraEnv);
  try {
    const { bundle } = prepared;
    console.log(
      `Bundle: ${bundle.totalRawKb} KB raw / ${bundle.totalGzipKb} KB gzip / ${bundle.totalBrotliKb} KB brotli11 (wasm: ${bundle.wasmRawKb} KB raw / ${bundle.wasmGzipKb} KB gzip / ${bundle.wasmBrotliKb} KB brotli11, js: ${bundle.jsRawKb} KB raw / ${bundle.jsGzipKb} KB gzip / ${bundle.jsBrotliKb} KB brotli11)`
    );

    // Cold-start measurement: 5 fresh workerd starts, measuring first GET /plaintext
    const coldFirstRequestMs = [];
    const coldHandlerMs = [];
    for (let i = 0; i < 5; i++) {
      const srv = await startWorkerd(workerdBin, prepared, basePort + i);
      try {
        const t0 = performance.now();
        const res = await fetch(`${srv.url}/plaintext`);
        const text = await res.text();
        const t1 = performance.now();
        if (res.status !== 200 || text !== "Hello, World!") {
          throw new Error(`Unexpected plaintext response: ${res.status} ${text}`);
        }
        coldFirstRequestMs.push(t1 - t0);
        const st = parseServerTiming(res.headers.get("server-timing"));
        if (st !== null) coldHandlerMs.push(st);
      } finally {
        await srv.stop();
      }
    }
    const coldStart = {
      firstRequestMs: stats(coldFirstRequestMs),
      handlerMs: coldHandlerMs.length > 0 ? stats(coldHandlerMs) : null,
    };
    console.log(`Cold first request: p50=${coldStart.firstRequestMs.p50} ms, mean=${coldStart.firstRequestMs.mean} ms`);

    // Warm benchmarks on a single running workerd instance
    const srv = await startWorkerd(workerdBin, prepared, basePort + 20);
    try {
      const kvPayload = "sharpflare-kv-benchmark-payload-value-0123456789";
      const seedRes = await fetch(`${srv.url}/kv/bench-key`, {
        method: "PUT",
        body: kvPayload,
      });
      if (!seedRes.ok) throw new Error(`KV seed failed: ${seedRes.status}`);
      await seedRes.arrayBuffer();

      const verifyRes = await fetch(`${srv.url}/kv/bench-key`);
      const verifyText = await verifyRes.text();
      if (verifyRes.status !== 200 || verifyText !== kvPayload) {
        throw new Error(`KV verification failed: ${verifyRes.status} ${verifyText}`);
      }

      const rssIdleMb = getWorkerdRssMb(srv.pid);

      const plaintext = await runLoad(`${srv.url}/plaintext`, undefined, 600, 16, 80);
      console.log(
        `Plaintext:     ${plaintext.rps} req/s | p50=${plaintext.latencyMs.p50}ms p95=${plaintext.latencyMs.p95}ms p99=${plaintext.latencyMs.p99}ms | handler=${plaintext.handlerMs?.mean ?? "n/a"}ms`
      );

      const jsonBody = JSON.stringify({
        id: 42,
        message: "Cloudflare Workers Edge Benchmark Payload",
        values: Array.from({ length: 100 }, (_, i) => i + 1),
      });
      const jsonBench = await runLoad(
        `${srv.url}/json`,
        { method: "POST", headers: { "content-type": "application/json" }, body: jsonBody },
        600,
        16,
        80
      );
      console.log(
        `JSON POST:     ${jsonBench.rps} req/s | p50=${jsonBench.latencyMs.p50}ms p95=${jsonBench.latencyMs.p95}ms p99=${jsonBench.latencyMs.p99}ms | handler=${jsonBench.handlerMs?.mean ?? "n/a"}ms`
      );

      const computeBench = await runLoad(`${srv.url}/compute?n=100000`, undefined, 300, 8, 80);
      console.log(
        `CPU Sieve 100k:${computeBench.rps} req/s | p50=${computeBench.latencyMs.p50}ms p95=${computeBench.latencyMs.p95}ms p99=${computeBench.latencyMs.p99}ms | handler=${computeBench.handlerMs?.mean ?? "n/a"}ms`
      );

      const kvBench = await runLoad(`${srv.url}/kv/bench-key`, undefined, 500, 16, 60);
      console.log(
        `KV Read:       ${kvBench.rps} req/s | p50=${kvBench.latencyMs.p50}ms p95=${kvBench.latencyMs.p95}ms p99=${kvBench.latencyMs.p99}ms | handler=${kvBench.handlerMs?.mean ?? "n/a"}ms`
      );

      const rssPeakMb = getWorkerdRssMb(srv.pid);
      console.log(`workerd RSS:   idle=${rssIdleMb ?? "n/a"} MB, peak=${rssPeakMb ?? "n/a"} MB`);

      return {
        name,
        bundle,
        coldStart,
        memory: { workerdIdleRssMb: rssIdleMb, workerdPeakRssMb: rssPeakMb },
        workloads: {
          plaintext,
          json: jsonBench,
          compute100k: computeBench,
          kvRead: kvBench,
        },
      };
    } finally {
      await srv.stop();
    }
  } finally {
    prepared.cleanup();
  }
}

function readPinnedVersions() {
  let netwasm = null;
  let wasiSdk = null;
  try {
    const globalJson = JSON.parse(fs.readFileSync(path.join(rootDir, "global.json"), "utf8"));
    netwasm = globalJson?.["msbuild-sdks"]?.["NetWasm.Sdk"] ?? null;
  } catch {}
  try {
    const props = fs.readFileSync(path.join(rootDir, "Directory.Build.props"), "utf8");
    const m = props.match(/<SharpFlareWasiSdkVersion>([^<]+)<\/SharpFlareWasiSdkVersion>/);
    if (m) wasiSdk = m[1].trim();
  } catch {}
  return { netwasm, wasiSdk };
}

async function main() {
  const wranglerVersion = execSync("npx --yes wrangler --version", { encoding: "utf8" })
    .trim()
    .replace(/\s+/g, " ");
  const workerdBin = resolveWorkerdBin();
  const workerdVersion = execSync(`"${workerdBin}" --version`, { encoding: "utf8" })
    .trim()
    .replace(/\s+/g, " ");
  const pinned = readPinnedVersions();

  await warmHttpClient();

  const results = {
    timestamp: new Date().toISOString(),
    environment: {
      platform: `${process.platform}-${process.arch}`,
      node: process.version,
      wrangler: wranglerVersion,
      workerd: workerdVersion,
      dotnet: execSync("dotnet --version", { encoding: "utf8" }).trim(),
      netwasm: pinned.netwasm,
      wasiSdk: pinned.wasiSdk,
      rustc: execSync("rustc --version", { encoding: "utf8" }).trim(),
    },
    runtimes: {},
  };

  results.runtimes.typescript = await benchmarkRuntime(
    workerdBin,
    "TypeScript (V8 JS)",
    path.join(rootDir, "benchmarks", "ts-worker"),
    18900
  );
  results.runtimes.rust = await benchmarkRuntime(
    workerdBin,
    "Rust (Wasm)",
    path.join(rootDir, "benchmarks", "rust-worker"),
    18940
  );
  // Build and benchmark NetWasm O3 before Oz so benchmarks/csharp-worker finishes in its default Oz state.
  results.runtimes.csharpO3 = await benchmarkRuntime(
    workerdBin,
    "SharpFlare (NetWasm O3)",
    path.join(rootDir, "benchmarks", "csharp-worker"),
    18980,
    { NetWasmOptimization: "O3" }
  );
  results.runtimes.csharp = await benchmarkRuntime(
    workerdBin,
    "SharpFlare (NetWasm Oz)",
    path.join(rootDir, "benchmarks", "csharp-worker"),
    19020,
    { NetWasmOptimization: "Oz" }
  );
  results.runtimes.csharpWasi = await benchmarkRuntime(
    workerdBin,
    "SharpFlare (.NET 12 WASI)",
    path.join(rootDir, "benchmarks", "csharp-wasi-worker"),
    19060
  );

  const outPath = path.join(rootDir, "benchmarks", "results.json");
  fs.writeFileSync(outPath, JSON.stringify(results, null, 2) + "\n");
  console.log(`\nSaved benchmark results to ${outPath}`);
}

main().catch((err) => {
  console.error(err);
  process.exitCode = 1;
});
