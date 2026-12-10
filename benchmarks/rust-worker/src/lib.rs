use serde::{Deserialize, Serialize};
use wasm_bindgen::prelude::*;
use worker::*;

#[wasm_bindgen]
extern "C" {
    #[wasm_bindgen(js_namespace = performance, js_name = now)]
    fn performance_now() -> f64;
}

#[derive(Deserialize)]
struct JsonInput {
    id: i32,
    message: String,
    values: Vec<i32>,
}

#[derive(Serialize)]
struct JsonOutput {
    id: i32,
    reversed: String,
    sum: i64,
    count: usize,
    runtime: &'static str,
}

#[derive(Serialize)]
struct ComputeOutput {
    limit: usize,
    count: usize,
    sum: u64,
    runtime: &'static str,
}

fn sieve_primes(limit: usize) -> (usize, u64) {
    if limit < 2 {
        return (0, 0);
    }
    let mut is_composite = vec![0u8; limit + 1];
    let mut p = 2usize;
    while p * p <= limit {
        if is_composite[p] == 0 {
            let mut m = p * p;
            while m <= limit {
                is_composite[m] = 1;
                m += p;
            }
        }
        p += 1;
    }
    let mut count = 0usize;
    let mut sum = 0u64;
    for i in 2..=limit {
        if is_composite[i] == 0 {
            count += 1;
            sum += i as u64;
        }
    }
    (count, sum)
}

#[event(fetch)]
async fn fetch(mut req: Request, env: Env, _ctx: Context) -> Result<Response> {
    let start = performance_now();
    let url = req.url()?;
    let path = url.path();
    let method = req.method();

    let mut resp = match (method, path) {
        (Method::Get, "/plaintext") => Response::ok("Hello, World!")?,
        (Method::Post, "/json") => {
            let input: JsonInput = req.json().await?;
            let reversed: String = input.message.chars().rev().collect();
            let sum: i64 = input.values.iter().map(|&v| v as i64).sum();
            let out = JsonOutput {
                id: input.id,
                reversed,
                sum,
                count: input.values.len(),
                runtime: "rust",
            };
            Response::from_json(&out)?
        }
        (Method::Get, "/compute") => {
            let n = url
                .query_pairs()
                .find(|(k, _)| k == "n")
                .and_then(|(_, v)| v.parse::<usize>().ok())
                .unwrap_or(50000)
                .clamp(2, 500000);
            let (count, sum) = sieve_primes(n);
            Response::from_json(&ComputeOutput {
                limit: n,
                count,
                sum,
                runtime: "rust",
            })?
        }
        (Method::Put, p) if p.starts_with("/kv/") => {
            let key = &p[4..];
            let body = req.text().await?;
            let kv = env.kv("BENCH_KV")?;
            kv.put(key, body)?.execute().await?;
            Response::ok("ok")?
        }
        (Method::Get, p) if p.starts_with("/kv/") => {
            let key = &p[4..];
            let kv = env.kv("BENCH_KV")?;
            match kv.get(key).text().await? {
                Some(val) => Response::ok(val)?,
                None => Response::error("not found", 404)?,
            }
        }
        _ => Response::error("not found", 404)?,
    };

    let dur = performance_now() - start;
    resp.headers_mut().set("server-timing", &format!("handler;dur={:.3}", dur))?;
    Ok(resp)
}
