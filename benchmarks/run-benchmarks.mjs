#!/usr/bin/env node
import { spawn, execSync } from "node:child_process";
import fs from "node:fs";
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

function measureBundleSize(workerDir) {
  const outDir = path.join(workerDir, ".bench-bundle");
  fs.rmSync(outDir, { recursive: true, force: true });
  execSync(`npx --yes wrangler deploy --dry-run --outdir "${outDir}"`, {
    cwd: workerDir,
    stdio: "pipe",
    env: { ...process.env, CI: "1", WRANGLER_SEND_METRICS: "false" },
  });

  let totalRaw = 0;
  let totalGzip = 0;
  let wasmRaw = 0;
  let wasmGzip = 0;
  let jsRaw = 0;
  let jsGzip = 0;

  function walk(dir) {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) {
        walk(full);
      } else {
        // Wrangler --outdir writes unuploaded source maps (*.map) and README.md; skip them
        // so bundle size matches Wrangler's actual uploaded Worker payload.
        if (entry.name.endsWith(".map") || entry.name === "README.md") {
          continue;
        }
        const bytes = fs.readFileSync(full);
        const gz = zlib.gzipSync(bytes, { level: 9 });
        totalRaw += bytes.length;
        totalGzip += gz.length;
        if (entry.name.endsWith(".wasm")) {
          wasmRaw += bytes.length;
          wasmGzip += gz.length;
        } else {
          jsRaw += bytes.length;
          jsGzip += gz.length;
        }
      }
    }
  }
  walk(outDir);
  fs.rmSync(outDir, { recursive: true, force: true });

  return {
    totalRawKb: Number((totalRaw / 1024).toFixed(1)),
    totalGzipKb: Number((totalGzip / 1024).toFixed(1)),
    wasmRawKb: Number((wasmRaw / 1024).toFixed(1)),
    wasmGzipKb: Number((wasmGzip / 1024).toFixed(1)),
    jsRawKb: Number((jsRaw / 1024).toFixed(1)),
    jsGzipKb: Number((jsGzip / 1024).toFixed(1)),
  };
}

function getDescendantWorkerdRssMb(parentPid) {
  try {
    // Find child workerd process(es) spawned by wrangler
    const out = execSync("ps -axo pid=,ppid=,rss=,comm=", { encoding: "utf8" });
    const rows = out
      .split("\n")
      .map((line) => line.trim())
      .filter(Boolean)
      .map((line) => {
        const parts = line.split(/\s+/);
        return {
          pid: Number(parts[0]),
          ppid: Number(parts[1]),
          rssKb: Number(parts[2]),
          comm: parts.slice(3).join(" "),
        };
      });

    const tree = new Set([parentPid]);
    let changed = true;
    while (changed) {
      changed = false;
      for (const r of rows) {
        if (tree.has(r.ppid) && !tree.has(r.pid)) {
          tree.add(r.pid);
          changed = true;
        }
      }
    }

    const workerdRows = rows.filter((r) => tree.has(r.pid) && r.comm.toLowerCase().includes("workerd"));
    if (workerdRows.length === 0) return null;
    const totalKb = workerdRows.reduce((acc, r) => acc + r.rssKb, 0);
    return Number((totalKb / 1024).toFixed(1));
  } catch {
    return null;
  }
}

async function startWrangler(workerDir, port) {
  const proc = spawn(
    "npx",
    [
      "--yes",
      "wrangler",
      "dev",
      "--ip",
      "127.0.0.1",
      "--port",
      String(port),
      "--inspector-port",
      String(port + 1000),
      "--persist-to",
      ".wrangler/bench-state",
    ],
    {
      cwd: workerDir,
      detached: true,
      stdio: ["ignore", "pipe", "pipe"],
      env: { ...process.env, CI: "1", WRANGLER_SEND_METRICS: "false" },
    }
  );

  function killTree(signal) {
    try {
      process.kill(-proc.pid, signal);
    } catch {
      try { proc.kill(signal); } catch {}
    }
  }

  let logs = "";
  proc.stdout.on("data", (d) => { logs += d.toString(); });
  proc.stderr.on("data", (d) => { logs += d.toString(); });

  const deadline = Date.now() + 60_000;
  const readyMarker = `127.0.0.1:${port}`;
  while (Date.now() < deadline) {
    if (proc.exitCode !== null) {
      throw new Error(`Wrangler exited prematurely (${proc.exitCode}):\n${logs}`);
    }
    if (logs.includes("Ready on") && logs.includes(readyMarker)) {
      await sleep(250);
      return {
        pid: proc.pid,
        url: `http://127.0.0.1:${port}`,
        async stop() {
          if (proc.exitCode === null) {
            killTree("SIGTERM");
            await Promise.race([
              new Promise((resolve) => proc.once("exit", resolve)),
              sleep(2500),
            ]);
            if (proc.exitCode === null) {
              killTree("SIGKILL");
              await Promise.race([
                new Promise((resolve) => proc.once("exit", resolve)),
                sleep(1000),
              ]);
            }
          }
          proc.stdout?.destroy();
          proc.stderr?.destroy();
        },
      };
    }
    await sleep(150);
  }
  killTree("SIGKILL");
  proc.stdout?.destroy();
  proc.stderr?.destroy();
  throw new Error(`Timed out waiting for Wrangler in ${workerDir}:\n${logs}`);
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

async function benchmarkRuntime(name, workerDir, basePort) {
  console.log(`\n========================================`);
  console.log(`Benchmarking: ${name}`);
  console.log(`========================================`);

  const bundle = measureBundleSize(workerDir);
  console.log(`Bundle: ${bundle.totalRawKb} KB raw / ${bundle.totalGzipKb} KB gzip (wasm: ${bundle.wasmRawKb} KB raw / ${bundle.wasmGzipKb} KB gzip, js: ${bundle.jsRawKb} KB raw / ${bundle.jsGzipKb} KB gzip)`);

  // Cold-start measurement: 5 fresh workerd starts, measuring first GET /plaintext
  const coldFirstRequestMs = [];
  const coldHandlerMs = [];
  for (let i = 0; i < 5; i++) {
    const srv = await startWrangler(workerDir, basePort + i);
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
  const srv = await startWrangler(workerDir, basePort + 20);
  try {
    // Seed KV key
    const seedRes = await fetch(`${srv.url}/kv/bench-key`, {
      method: "PUT",
      body: "sharpflare-kv-benchmark-payload-value-0123456789",
    });
    if (!seedRes.ok) throw new Error(`KV seed failed: ${seedRes.status}`);

    const rssIdleMb = getDescendantWorkerdRssMb(srv.pid);

    const plaintext = await runLoad(`${srv.url}/plaintext`, undefined, 600, 16, 50);
    console.log(`Plaintext:     ${plaintext.rps} req/s | p50=${plaintext.latencyMs.p50}ms p95=${plaintext.latencyMs.p95}ms p99=${plaintext.latencyMs.p99}ms | handler=${plaintext.handlerMs?.mean ?? "n/a"}ms`);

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
      50
    );
    console.log(`JSON POST:     ${jsonBench.rps} req/s | p50=${jsonBench.latencyMs.p50}ms p95=${jsonBench.latencyMs.p95}ms p99=${jsonBench.latencyMs.p99}ms | handler=${jsonBench.handlerMs?.mean ?? "n/a"}ms`);

    const computeBench = await runLoad(`${srv.url}/compute?n=100000`, undefined, 300, 8, 30);
    console.log(`CPU Sieve 100k:${computeBench.rps} req/s | p50=${computeBench.latencyMs.p50}ms p95=${computeBench.latencyMs.p95}ms p99=${computeBench.latencyMs.p99}ms | handler=${computeBench.handlerMs?.mean ?? "n/a"}ms`);

    const kvBench = await runLoad(`${srv.url}/kv/bench-key`, undefined, 500, 16, 40);
    console.log(`KV Read:       ${kvBench.rps} req/s | p50=${kvBench.latencyMs.p50}ms p95=${kvBench.latencyMs.p95}ms p99=${kvBench.latencyMs.p99}ms | handler=${kvBench.handlerMs?.mean ?? "n/a"}ms`);

    const rssPeakMb = getDescendantWorkerdRssMb(srv.pid);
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
}

async function main() {
  const results = {
    timestamp: new Date().toISOString(),
    environment: {
      platform: `${process.platform}-${process.arch}`,
      node: process.version,
      wrangler: execSync("npx --yes wrangler --version", { encoding: "utf8" }).trim().replace(/\s+/g, " "),
      dotnet: execSync("dotnet --version", { encoding: "utf8" }).trim(),
      rustc: execSync("rustc --version", { encoding: "utf8" }).trim(),
    },
    runtimes: {},
  };

  results.runtimes.typescript = await benchmarkRuntime("TypeScript (V8 JS)", path.join(rootDir, "benchmarks", "ts-worker"), 18900);
  results.runtimes.rust = await benchmarkRuntime("Rust (Wasm)", path.join(rootDir, "benchmarks", "rust-worker"), 18940);
  results.runtimes.csharp = await benchmarkRuntime("SharpFlare (NetWasm)", path.join(rootDir, "benchmarks", "csharp-worker"), 18980);
  results.runtimes.csharpWasi = await benchmarkRuntime("SharpFlare (.NET 12 WASI)", path.join(rootDir, "benchmarks", "csharp-wasi-worker"), 19020);

  const outPath = path.join(rootDir, "benchmarks", "results.json");
  fs.writeFileSync(outPath, JSON.stringify(results, null, 2) + "\n");
  console.log(`\nSaved benchmark results to ${outPath}`);
}

main().catch((err) => {
  console.error(err);
  process.exitCode = 1;
});
