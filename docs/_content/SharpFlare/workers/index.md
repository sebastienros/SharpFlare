---
title: Worker types
description: Overview of all Cloudflare Worker triggers and handlers supported by SharpFlare.
---

SharpFlare supports every Cloudflare Worker trigger available in Rust (`workers-rs`) and TypeScript. A single `[Worker]` class can implement one or multiple handlers, and the same assembly can also export one or more `[DurableObject]` classes.

| Worker Type | C# Entrypoint | Wrangler Config |
| :--- | :--- | :--- |
| [HTTP Workers](http.md) | `FetchAsync(CfRequest, CfEnv, CfExecutionContext)` | Default (`main`) |
| [Scheduled / Cron Workers](scheduled.md) | `ScheduledAsync(CfScheduledEvent, CfEnv, CfExecutionContext)` | `triggers.crons` |
| [Durable Objects](durable-objects.md) | `[DurableObject]` + `DurableObjectBase` | `durable_objects.bindings` |
| [Queue Workers](queues.md) | `QueueAsync(CfMessageBatch, CfEnv, CfExecutionContext)` | `queues.consumers` |
| [Service Bindings](service-bindings.md) | `env.GetService("NAME").FetchAsync(...)` | `services` |
| [WebSockets](websockets.md) | `CfWebSocketPair.Create()` / `CfResponse.WebSocketUpgrade(...)` | Default (`main`) |
| [Tail Workers](tail-workers.md) | `TailAsync(IReadOnlyList<CfTailItem>, CfEnv, CfExecutionContext)` | `tail_consumers` |

:::tip[Pay only for what you implement]
`SharpFlare.SourceGenerator` inspects which virtual methods your `[Worker]` overrides and emits NetWasm `[JSExport]` bridges only for those handlers. Unused handlers are tree-shaken out of the `.wasm` binary.
:::
