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

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const start = performance.now();
    const url = new URL(request.url);
    const path = url.pathname;

    let response: Response;
    if (request.method === "GET" && path === "/plaintext") {
      response = new Response("Hello, World!", {
        headers: { "content-type": "text/plain; charset=utf-8" },
      });
    } else if (request.method === "POST" && path === "/json") {
      const input = (await request.json()) as JsonInput;
      const reversed = input.message.split("").reverse().join("");
      let sum = 0;
      for (let i = 0; i < input.values.length; i++) sum += input.values[i];
      response = Response.json({
        id: input.id,
        reversed,
        sum,
        count: input.values.length,
        runtime: "typescript",
      });
    } else if (request.method === "GET" && path === "/compute") {
      const n = Math.min(Math.max(Number(url.searchParams.get("n") ?? "50000"), 2), 500000);
      const { count, sum } = sievePrimes(n);
      response = Response.json({ limit: n, count, sum, runtime: "typescript" });
    } else if (path.startsWith("/kv/")) {
      const key = path.slice(4);
      if (request.method === "PUT") {
        const body = await request.text();
        await env.BENCH_KV.put(key, body);
        response = new Response("ok");
      } else if (request.method === "GET") {
        const val = await env.BENCH_KV.get(key);
        response = val === null ? new Response("not found", { status: 404 }) : new Response(val);
      } else {
        response = new Response("method not allowed", { status: 405 });
      }
    } else {
      response = new Response("not found", { status: 404 });
    }

    const dur = (performance.now() - start).toFixed(3);
    const headers = new Headers(response.headers);
    headers.set("server-timing", `handler;dur=${dur}`);
    return new Response(response.body, { status: response.status, headers });
  },
};
