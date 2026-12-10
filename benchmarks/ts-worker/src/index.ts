export interface Env {
  BENCH_KV: KVNamespace;
}

interface JsonInput {
  id: number;
  message: string;
  values: number[];
}

function sievePrimes(limit: number): { count: number; sum: number } {
  if (limit < 2) return { count: 0, sum: 0 };
  const isComposite = new Uint8Array(limit + 1);
  for (let p = 2; p * p <= limit; p++) {
    if (isComposite[p] === 0) {
      for (let m = p * p; m <= limit; m += p) {
        isComposite[m] = 1;
      }
    }
  }
  let count = 0;
  let sum = 0;
  for (let i = 2; i <= limit; i++) {
    if (isComposite[i] === 0) {
      count++;
      sum += i;
    }
  }
  return { count, sum };
}

function timedResponse(body: BodyInit | null, status: number, start: number, contentType?: string): Response {
  const dur = (performance.now() - start).toFixed(3);
  const headers: Record<string, string> = { "server-timing": `handler;dur=${dur}` };
  if (contentType) headers["content-type"] = contentType;
  return new Response(body, { status, headers });
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const start = performance.now();
    const url = new URL(request.url);
    const path = url.pathname;

    if (request.method === "GET" && path === "/plaintext") {
      return timedResponse("Hello, World!", 200, start, "text/plain; charset=utf-8");
    }

    if (request.method === "POST" && path === "/json") {
      const input = (await request.json()) as JsonInput;
      const reversed = input.message.split("").reverse().join("");
      let sum = 0;
      for (let i = 0; i < input.values.length; i++) sum += input.values[i];
      const payload = JSON.stringify({
        id: input.id,
        reversed,
        sum,
        count: input.values.length,
        runtime: "typescript",
      });
      return timedResponse(payload, 200, start, "application/json; charset=utf-8");
    }

    if (request.method === "GET" && path === "/compute") {
      const n = Math.min(Math.max(Number(url.searchParams.get("n") ?? "50000"), 2), 500000);
      const { count, sum } = sievePrimes(n);
      const payload = JSON.stringify({ limit: n, count, sum, runtime: "typescript" });
      return timedResponse(payload, 200, start, "application/json; charset=utf-8");
    }

    if (path.startsWith("/kv/")) {
      const key = path.slice(4);
      if (request.method === "PUT") {
        const body = await request.text();
        await env.BENCH_KV.put(key, body);
        return timedResponse("ok", 200, start);
      }
      if (request.method === "GET") {
        const val = await env.BENCH_KV.get(key);
        return val === null
          ? timedResponse("not found", 404, start)
          : timedResponse(val, 200, start);
      }
      return timedResponse("method not allowed", 405, start);
    }

    return timedResponse("not found", 404, start);
  },
};
