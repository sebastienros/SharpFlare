#!/usr/bin/env node
import { spawn } from "node:child_process";
import assert from "node:assert/strict";
import { createServer } from "node:net";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const rootDir = path.resolve(__dirname, "..");

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms));
}

async function startWrangler(args, cwd, port) {
  const fullArgs = [
    "--yes",
    "wrangler",
    "dev",
    "--ip",
    "127.0.0.1",
    "--port",
    String(port),
    "--inspector-port",
    String(port + 1000),
    ...args,
  ];

  const proc = spawn("npx", fullArgs, {
    cwd,
    detached: true,
    stdio: ["ignore", "pipe", "pipe"],
    env: { ...process.env, CI: "1", WRANGLER_SEND_METRICS: "false" },
  });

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

  const deadline = Date.now() + 120_000;
  const readyMarker = `127.0.0.1:${port}`;
  while (Date.now() < deadline) {
    if (proc.exitCode !== null) {
      throw new Error(`Wrangler exited prematurely (code ${proc.exitCode}):\n${logs}`);
    }
    if (logs.includes("Ready on") && logs.includes(readyMarker)) {
      await sleep(300);
      return {
        url: `http://127.0.0.1:${port}`,
        getLogs: () => logs,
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
    await sleep(200);
  }
  killTree("SIGKILL");
  proc.stdout?.destroy();
  proc.stderr?.destroy();
  throw new Error(`Timed out waiting for Wrangler on port ${port}:\n${logs}`);
}

async function runSuite(name, fn) {
  process.stdout.write(`\n▶ Running suite: ${name}...\n`);
  const start = Date.now();
  try {
    await fn();
    console.log(`✅ PASSED: ${name} (${Date.now() - start} ms)`);
  } catch (err) {
    console.error(`❌ FAILED: ${name}`);
    console.error(err);
    throw err;
  }
}

async function testHelloWorker() {
  const dir = path.join(rootDir, "samples", "HelloWorker");
  const server = await startWrangler(["--var", "API_SECRET:test-secret-123"], dir, 18801);
  try {
    // 1. Root info JSON + middleware header + CORS
    const r1 = await fetch(`${server.url}/`);
    if (r1.status !== 200) {
      throw new Error(`GET / returned ${r1.status}: ${await r1.text()}\nWrangler logs:\n${server.getLogs()}`);
    }
    assert.equal(r1.status, 200);
    assert.equal(r1.headers.get("x-powered-by"), "SharpFlare/NetWasm");
    assert.equal(r1.headers.get("access-control-allow-origin"), "*");
    const info = await r1.json();
    assert.equal(info.Environment, "local-dev");
    assert.equal(info.HasApiSecret, true);
    assert.equal(info.Method, "GET");
    assert.equal(info.Path, "/");

    // 2. Route param + query string + HEAD fallback
    const r2 = await fetch(`${server.url}/hello/SharpFlare?greeting=Bonjour`);
    assert.equal(r2.status, 200);
    assert.equal(await r2.text(), "Bonjour, SharpFlare from C# on Cloudflare Workers!");

    const rHead = await fetch(`${server.url}/hello/SharpFlare`, { method: "HEAD" });
    assert.equal(rHead.status, 200);
    assert.equal(await rHead.text(), "");

    // 3. Secret check (401 then 200)
    const r3a = await fetch(`${server.url}/secret-check`);
    assert.equal(r3a.status, 401);
    const r3b = await fetch(`${server.url}/secret-check`, {
      headers: { "X-Api-Key": "test-secret-123" },
    });
    assert.equal(r3b.status, 200);
    assert.equal(await r3b.text(), "Authorized");

    // 4. POST JSON echo + CORS preflight
    const rPreflight = await fetch(`${server.url}/echo`, {
      method: "OPTIONS",
      headers: {
        Origin: "https://example.com",
        "Access-Control-Request-Method": "POST",
      },
    });
    assert.equal(rPreflight.status, 204);
    assert.equal(rPreflight.headers.get("access-control-allow-origin"), "*");

    const r4 = await fetch(`${server.url}/echo?tag=v1`, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ Message: "SharpFlare" }),
    });
    assert.equal(r4.status, 200);
    const echo = await r4.json();
    assert.equal(echo.Received, "SharpFlare");
    assert.equal(echo.Length, 10);
    assert.equal(echo.Reversed, "eralFprahS");
    assert.equal(echo.Tag, "v1");

    // 5. Cookies
    const rCookies = await fetch(`${server.url}/cookies`, {
      headers: { Cookie: "session=hello-cookie" },
    });
    assert.equal(rCookies.status, 200);
    assert.equal(await rCookies.text(), "cookie=hello-cookie");
    const setCookies = rCookies.headers.getSetCookie();
    assert.equal(setCookies.length, 2);
    assert.ok(setCookies.some((c) => c.startsWith("session=abc;")));
    assert.ok(setCookies.some((c) => c.startsWith("theme=dark;")));

    // 6. Multipart FormData
    const form = new FormData();
    form.append("title", "hello-upload");
    form.append("file", new Blob(["file-bytes-content"], { type: "text/plain" }), "note.txt");
    const rForm = await fetch(`${server.url}/form`, { method: "POST", body: form });
    assert.equal(rForm.status, 200);
    const formEcho = await rForm.json();
    assert.equal(formEcho.Title, "hello-upload");
    assert.equal(formEcho.FileSummary, "note.txt:18:file-bytes-content");

    // 7. Server-Sent Events (SSE)
    const rSse = await fetch(`${server.url}/sse`);
    assert.equal(rSse.status, 200);
    assert.ok((rSse.headers.get("content-type") ?? "").includes("text/event-stream"));
    const sseText = await rSse.text();
    assert.ok(sseText.includes("event: update\n"));
    assert.ok(sseText.includes("data: tick-1\n"));
    assert.ok(sseText.includes("data: tick-2\n"));

    // 8. Binary bytes & wildcard
    const r5 = await fetch(`${server.url}/bytes`);
    assert.equal(r5.status, 200);
    const buf = new Uint8Array(await r5.arrayBuffer());
    assert.equal(new TextDecoder().decode(buf), "SharpFlare binary payload");

    const r6 = await fetch(`${server.url}/files/docs/2026/readme.md`);
    assert.equal(r6.status, 200);
    assert.equal(await r6.text(), "Wildcard path: docs/2026/readme.md");

    // 9. 404 and 405 with RFC 9110 Allow header
    const r7 = await fetch(`${server.url}/does-not-exist`);
    assert.equal(r7.status, 404);
    const r8 = await fetch(`${server.url}/`, { method: "DELETE" });
    assert.equal(r8.status, 405);
    assert.equal(r8.headers.get("allow"), "GET, HEAD");
  } finally {
    await server.stop();
  }
}

async function testScheduledWorker() {
  const dir = path.join(rootDir, "samples", "ScheduledWorker");
  const server = await startWrangler(["--test-scheduled", "--persist-to", ".wrangler/test-sched"], dir, 18802);
  try {
    const r0 = await fetch(`${server.url}/`);
    assert.equal(r0.status, 200);
    const initial = await r0.json();
    const startRuns = initial.TotalRuns;

    const trig1 = await fetch(`${server.url}/__scheduled?cron=*/5+*+*+*+*`);
    assert.equal(trig1.status, 200);

    const r1 = await fetch(`${server.url}/`);
    const after1 = await r1.json();
    assert.equal(after1.TotalRuns, startRuns + 1);
    assert.equal(after1.RecentRuns.at(-1).Cron, "*/5 * * * *");

    const trig2 = await fetch(`${server.url}/__scheduled?cron=0+0+*+*+*`);
    assert.equal(trig2.status, 200);

    const r2 = await fetch(`${server.url}/`);
    const after2 = await r2.json();
    assert.equal(after2.TotalRuns, startRuns + 2);
    assert.equal(after2.RecentRuns.at(-1).Cron, "0 0 * * *");
  } finally {
    await server.stop();
  }
}

async function testStorageWorker() {
  const dir = path.join(rootDir, "samples", "StorageWorker");
  const server = await startWrangler(["--persist-to", ".wrangler/test-storage"], dir, 18803);
  try {
    // KV
    assert.equal((await fetch(`${server.url}/kv/hello`, { method: "PUT", body: "world-from-kv" })).status, 200);
    assert.equal(await (await fetch(`${server.url}/kv/hello`)).text(), "world-from-kv");
    const kvList = await (await fetch(`${server.url}/kv?prefix=he`)).json();
    assert.ok(kvList.Keys.includes("hello"));
    assert.equal((await fetch(`${server.url}/kv/hello`, { method: "DELETE" })).status, 204);
    assert.equal((await fetch(`${server.url}/kv/hello`)).status, 404);

    // R2 zero-copy streaming + conditional If-None-Match 304
    const putR2 = await fetch(`${server.url}/r2/sample.txt`, {
      method: "PUT",
      headers: { "content-type": "text/plain" },
      body: "hello-r2-storage",
    });
    assert.equal(putR2.status, 200);
    const getR2 = await fetch(`${server.url}/r2/sample.txt`);
    assert.equal(getR2.status, 200);
    assert.equal(await getR2.text(), "hello-r2-storage");
    const etag = getR2.headers.get("etag");
    assert.ok(etag);
    const r2NotModified = await fetch(`${server.url}/r2/sample.txt`, {
      headers: { "if-none-match": etag },
    });
    assert.equal(r2NotModified.status, 304);
    const r2List = await (await fetch(`${server.url}/r2`)).json();
    assert.ok(r2List.Keys.includes("sample.txt"));
    assert.equal((await fetch(`${server.url}/r2/sample.txt`, { method: "DELETE" })).status, 204);
    assert.equal((await fetch(`${server.url}/r2/sample.txt`)).status, 404);

    // D1 CRUD + 64-bit integer precision (> 2^53 - 1)
    assert.equal((await fetch(`${server.url}/d1/init`, { method: "POST" })).status, 200);
    const ins1 = await fetch(`${server.url}/d1/notes`, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ Title: "First Note", Body: "Stored in D1 from C#" }),
    });
    assert.equal(ins1.status, 201);
    const notes = await (await fetch(`${server.url}/d1/notes`)).json();
    assert.ok(notes.Notes.some((n) => n.title === "First Note" && n.body === "Stored in D1 from C#"));

    const bigIntRes = await fetch(`${server.url}/d1/bigint/9007199254740993`, { method: "POST" });
    assert.equal(bigIntRes.status, 200);
    assert.equal(await bigIntRes.text(), "9007199254740993");
  } finally {
    await server.stop();
  }
}

async function testDurableObjectWorker() {
  const dir = path.join(rootDir, "samples", "DurableObjectWorker");
  const server = await startWrangler(["--persist-to", ".wrangler/test-do"], dir, 18804);
  try {
    const key = `counter-${Date.now()}`;
    const v0 = await (await fetch(`${server.url}/counter/${key}/value`)).json();
    assert.equal(v0.Value, 0);

    const v1 = await (await fetch(`${server.url}/counter/${key}/increment`, { method: "POST" })).json();
    assert.equal(v1.Value, 1);

    const v2 = await (await fetch(`${server.url}/counter/${key}/increment`, { method: "POST" })).json();
    assert.equal(v2.Value, 2);

    const v3 = await (await fetch(`${server.url}/counter/${key}/decrement`, { method: "POST" })).json();
    assert.equal(v3.Value, 1);

    // Embedded Durable Object SQLite audit log (State.Storage.Sql)
    const evRes = await (await fetch(`${server.url}/counter/${key}/events`)).json();
    assert.equal(evRes.EventCount, 3);

    // Schedule Durable Object Alarm (250ms) and verify AlarmAsync fires!
    await fetch(`${server.url}/counter/${key}/schedule-alarm`, { method: "POST" });
    let alarmFired = false;
    for (let i = 0; i < 15; i++) {
      await sleep(250);
      const state = await (await fetch(`${server.url}/counter/${key}/value`)).json();
      if (state.AlarmCount >= 1 && state.LastAlarmUtc) {
        alarmFired = true;
        break;
      }
    }
    assert.equal(alarmFired, true, "Durable Object AlarmAsync should have fired");

    // Concurrent background socket I/O across multiple Durable Objects in the same isolate (Issue #1)
    const echoServer = createServer((socket) => {
      socket.on("error", () => {});
      socket.pipe(socket);
    });
    await new Promise((resolve) => echoServer.listen(0, "127.0.0.1", resolve));
    const echoPort = echoServer.address().port;
    try {
      const targetIterations = 6;
      const keyA = `loop-a-${Date.now()}`;
      const keyB = `loop-b-${Date.now()}`;
      const loopQuery = `port=${echoPort}&iterations=${targetIterations}&delayMs=40`;

      await Promise.all([
        fetch(`${server.url}/counter/${keyA}/socket-loop?${loopQuery}`),
        fetch(`${server.url}/counter/${keyB}/socket-loop?${loopQuery}`),
      ]);

      let stateA = null;
      let stateB = null;
      for (let i = 0; i < 25; i++) {
        await sleep(100);
        [stateA, stateB] = await Promise.all([
          fetch(`${server.url}/counter/${keyA}/socket-loop?${loopQuery}`).then((r) => r.json()),
          fetch(`${server.url}/counter/${keyB}/socket-loop?${loopQuery}`).then((r) => r.json()),
        ]);
        if (stateA.Error !== "none" || stateB.Error !== "none") {
          break;
        }
        if (stateA.Completed && stateB.Completed) {
          break;
        }
      }

      assert.equal(stateA?.Error, "none", `DO A background socket loop failed: ${stateA?.Error}`);
      assert.equal(stateB?.Error, "none", `DO B background socket loop failed: ${stateB?.Error}`);
      assert.equal(stateA?.Completed, true, `DO A loop did not complete (iterations=${stateA?.Iterations})`);
      assert.equal(stateB?.Completed, true, `DO B loop did not complete (iterations=${stateB?.Iterations})`);
      assert.equal(stateA?.Iterations, targetIterations);
      assert.equal(stateB?.Iterations, targetIterations);
    } finally {
      echoServer.close();
    }
  } finally {
    await server.stop();
  }
}

async function testQueueWorker() {
  const dir = path.join(rootDir, "samples", "QueueWorker");
  const server = await startWrangler(["--persist-to", ".wrangler/test-queue"], dir, 18805);
  try {
    const jobId = `job-${Date.now()}`;
    const enq = await fetch(`${server.url}/enqueue`, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ JobId: jobId, Action: "thumbnail", Data: "cat.png" }),
    });
    assert.equal(enq.status, 202);

    let found = false;
    for (let i = 0; i < 25; i++) {
      await sleep(300);
      const processed = await (await fetch(`${server.url}/processed`)).json();
      if (processed.Jobs.some((j) => j.JobId === jobId && j.Action === "thumbnail")) {
        found = true;
        break;
      }
    }
    assert.equal(found, true, "QueueAsync consumer should have processed the enqueued job");
  } finally {
    await server.stop();
  }
}

async function testServiceBindingsAndWebSocket() {
  const backendDir = path.join(rootDir, "samples", "ServiceBindingsWorker", "BackendWorker");
  const frontendDir = path.join(rootDir, "samples", "ServiceBindingsWorker", "FrontendWorker");
  const backend = await startWrangler([], backendDir, 18807);
  const server = await startWrangler([], frontendDir, 18806);
  try {
    // 1. Service Binding GET
    const r1 = await fetch(`${server.url}/quote`);
    assert.equal(r1.status, 200);
    assert.equal(r1.headers.get("x-gateway"), "SharpFlare-Frontend");
    const quote = await r1.json();
    assert.equal(quote.Service, "sharpflare-backend-worker");

    // 2. Service Binding POST
    const r2 = await fetch(`${server.url}/shout`, { method: "POST", body: "hello edge" });
    assert.equal(r2.status, 200);
    assert.equal(await r2.text(), "HELLO EDGE");

    // 3. WebSocket Echo
    const wsReply = await new Promise((resolve, reject) => {
      const ws = new WebSocket(`ws://127.0.0.1:18806/ws`);
      const timer = setTimeout(() => {
        ws.close();
        reject(new Error("WebSocket echo timed out"));
      }, 5000);
      ws.addEventListener("open", () => {
        ws.send("ping from SharpFlare test");
      });
      ws.addEventListener("message", (event) => {
        clearTimeout(timer);
        ws.close();
        resolve(String(event.data));
      });
      ws.addEventListener("error", (err) => {
        clearTimeout(timer);
        reject(err);
      });
    });
    assert.equal(wsReply, "[SharpFlare Echo] ping from SharpFlare test");
  } finally {
    await server.stop();
    await backend.stop();
  }
}

async function main() {
  const filterIdx = process.argv.indexOf("--filter");
  const filter = filterIdx >= 0 ? (process.argv[filterIdx + 1] ?? "").toLowerCase() : "";
  const suites = [
    ["HelloWorker (HTTP Router, CORS, Cookies, FormData, SSE, Vars, Secrets, WaitUntil)", testHelloWorker],
    ["ScheduledWorker (Cron Triggers + KV)", testScheduledWorker],
    ["StorageWorker (KV + R2 Streaming/304 + D1 SQL/64-bit)", testStorageWorker],
    ["DurableObjectWorker (Stateful Counter + SQLite + Alarms + Concurrent Socket Isolation)", testDurableObjectWorker],
    ["QueueWorker (Queues Producer + Consumer)", testQueueWorker],
    ["ServiceBindingsWorker (Worker-to-Worker RPC + WebSockets)", testServiceBindingsAndWebSocket],
  ];

  console.log("SharpFlare End-to-End Integration Tests (Cloudflare workerd via Wrangler)");
  for (const [name, fn] of suites) {
    if (filter && !name.toLowerCase().includes(filter)) {
      continue;
    }
    await runSuite(name, fn);
  }
  console.log("\n🎉 ALL SHARPFLARE WORKERD INTEGRATION TESTS PASSED!");
}

main()
  .then(() => {
    process.exit(0);
  })
  .catch((err) => {
    console.error(err);
    process.exit(1);
  });
