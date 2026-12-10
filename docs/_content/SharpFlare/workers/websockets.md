---
title: WebSockets
description: Accept and handle real-time WebSocket connections at the edge using CfWebSocketPair.
---

SharpFlare exposes Cloudflare's `WebSocketPair` API via `CfWebSocketPair` and `CfWebSocket`.

## WebSocket echo handler

```csharp title="Worker.cs"
#:sdk SharpFlare.Sdk@0.2.0

using SharpFlare;

[Worker]
public sealed class Worker : WorkerEntrypoint
{
    public override Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        if (!string.Equals(request.Headers.Get("Upgrade"), "websocket", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(CfResponse.Error("Expected Upgrade: websocket", 426));
        }

        var pair = CfWebSocketPair.Create();
        pair.Server.Accept();
        pair.Server.OnMessage((text, bytes) =>
        {
            if (text is not null) pair.Server.Send($"[Echo] {text}");
            else if (bytes is not null) pair.Server.Send(bytes);
        });
        pair.Server.OnClose((code, reason, wasClean) =>
        {
            Console.WriteLine($"WebSocket closed: {code} ({reason})");
        });

        return Task.FromResult(CfResponse.WebSocketUpgrade(pair.Client));
    }
}
```

For long-lived stateful rooms or fan-out across connections, combine WebSockets with [Durable Objects](durable-objects.md) using `State.AcceptWebSocket(pair.Server)`.

See the live WebSocket echo sample in `samples/ServiceBindingsWorker/FrontendWorker`.
