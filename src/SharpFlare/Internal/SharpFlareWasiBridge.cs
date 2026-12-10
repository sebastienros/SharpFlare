#if SHARPFLARE_WASI
using System.ComponentModel;
using System.Text;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare.Internal;

/// <summary>
/// Runtime bridge invoked by source-generated <c>[UnmanagedCallersOnly]</c> entry points on
/// .NET 12 NativeAOT WASI to dispatch Cloudflare Workers and Durable Object lifecycle callbacks.
/// </summary>
/// <remarks>
/// This class is intended for use by SharpFlare's source generator and should not be called directly
/// by application code.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SharpFlareWasiBridge
{
    /// <summary>
    /// Dispatches a Cloudflare Workers <c>fetch</c> invocation to <see cref="WorkerEntrypoint.FetchAsync"/>
    /// and drains the WASI host event loop.
    /// </summary>
    /// <param name="worker">The singleton <see cref="WorkerEntrypoint"/> instance handling the request.</param>
    /// <param name="requestHandle">Host handle ID for the incoming JavaScript <c>Request</c>.</param>
    /// <param name="envHandle">Host handle ID for the JavaScript <c>env</c> bindings object.</param>
    /// <param name="ctxHandle">Host handle ID for the JavaScript <c>ExecutionContext</c>.</param>
    /// <param name="callId">Host promise correlation ID resolved with the response handle or rejected on error.</param>
    public static void Fetch(WorkerEntrypoint worker, int requestHandle, int envHandle, int ctxHandle, int callId)
    {
        _ = RunFetchAsync(worker, requestHandle, envHandle, ctxHandle, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunFetchAsync(WorkerEntrypoint worker, int requestHandle, int envHandle, int ctxHandle, int callId)
    {
        var cfReq = new CfRequest(new WasiJsHandle(requestHandle));
        var cfEnv = new CfEnv(new WasiJsHandle(envHandle));
        var cfCtx = new CfExecutionContext(new WasiJsHandle(ctxHandle));
        try
        {
            var response = await worker.FetchAsync(cfReq, cfEnv, cfCtx);
            WasiHostRuntime.HostResolveExport(callId, response.NativeHandle.Id);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            cfCtx.DisposeAfterTurn(cfReq, cfEnv);
        }
    }

    /// <summary>
    /// Dispatches a Cloudflare Workers Cron Trigger <c>scheduled</c> invocation to
    /// <see cref="WorkerEntrypoint.ScheduledAsync"/> and drains the WASI host event loop.
    /// </summary>
    /// <param name="worker">The <see cref="WorkerEntrypoint"/> instance handling the scheduled event.</param>
    /// <param name="controllerHandle">Host handle ID for the JavaScript <c>ScheduledController</c>.</param>
    /// <param name="envHandle">Host handle ID for the JavaScript <c>env</c> bindings object.</param>
    /// <param name="ctxHandle">Host handle ID for the JavaScript <c>ExecutionContext</c>.</param>
    /// <param name="callId">Host promise correlation ID resolved upon completion or rejected on error.</param>
    public static void Scheduled(WorkerEntrypoint worker, int controllerHandle, int envHandle, int ctxHandle, int callId)
    {
        _ = RunScheduledAsync(worker, controllerHandle, envHandle, ctxHandle, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunScheduledAsync(WorkerEntrypoint worker, int controllerHandle, int envHandle, int ctxHandle, int callId)
    {
        var cfEvt = new CfScheduledEvent(new WasiJsHandle(controllerHandle));
        var cfEnv = new CfEnv(new WasiJsHandle(envHandle));
        var cfCtx = new CfExecutionContext(new WasiJsHandle(ctxHandle));
        try
        {
            await worker.ScheduledAsync(cfEvt, cfEnv, cfCtx);
            WasiHostRuntime.HostResolveExport(callId, 0);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            cfCtx.DisposeAfterTurn(cfEvt, cfEnv);
        }
    }

    /// <summary>
    /// Dispatches a Cloudflare Queues consumer <c>queue</c> batch invocation to
    /// <see cref="WorkerEntrypoint.QueueAsync"/> and drains the WASI host event loop.
    /// </summary>
    /// <param name="worker">The <see cref="WorkerEntrypoint"/> instance handling the message batch.</param>
    /// <param name="batchHandle">Host handle ID for the JavaScript <c>MessageBatch</c>.</param>
    /// <param name="envHandle">Host handle ID for the JavaScript <c>env</c> bindings object.</param>
    /// <param name="ctxHandle">Host handle ID for the JavaScript <c>ExecutionContext</c>.</param>
    /// <param name="callId">Host promise correlation ID resolved upon completion or rejected on error.</param>
    public static void Queue(WorkerEntrypoint worker, int batchHandle, int envHandle, int ctxHandle, int callId)
    {
        _ = RunQueueAsync(worker, batchHandle, envHandle, ctxHandle, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunQueueAsync(WorkerEntrypoint worker, int batchHandle, int envHandle, int ctxHandle, int callId)
    {
        var cfBatch = new CfMessageBatch(new WasiJsHandle(batchHandle));
        var cfEnv = new CfEnv(new WasiJsHandle(envHandle));
        var cfCtx = new CfExecutionContext(new WasiJsHandle(ctxHandle));
        try
        {
            await worker.QueueAsync(cfBatch, cfEnv, cfCtx);
            WasiHostRuntime.HostResolveExport(callId, 0);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            cfCtx.DisposeAfterTurn(cfBatch, cfEnv);
        }
    }

    /// <summary>
    /// Dispatches a Cloudflare Tail Worker <c>tail</c> invocation to <see cref="WorkerEntrypoint.TailAsync"/>
    /// and drains the WASI host event loop.
    /// </summary>
    /// <param name="worker">The <see cref="WorkerEntrypoint"/> instance handling the tail events.</param>
    /// <param name="eventsHandle">Host handle ID for the JavaScript array of <c>TraceItem</c> objects.</param>
    /// <param name="envHandle">Host handle ID for the JavaScript <c>env</c> bindings object.</param>
    /// <param name="ctxHandle">Host handle ID for the JavaScript <c>ExecutionContext</c>.</param>
    /// <param name="callId">Host promise correlation ID resolved upon completion or rejected on error.</param>
    public static void Tail(WorkerEntrypoint worker, int eventsHandle, int envHandle, int ctxHandle, int callId)
    {
        _ = RunTailAsync(worker, eventsHandle, envHandle, ctxHandle, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunTailAsync(WorkerEntrypoint worker, int eventsHandle, int envHandle, int ctxHandle, int callId)
    {
        var cfEnv = new CfEnv(new WasiJsHandle(envHandle));
        var cfCtx = new CfExecutionContext(new WasiJsHandle(ctxHandle));
        var eventsWasiHandle = new WasiJsHandle(eventsHandle);
        try
        {
            IReadOnlyList<CfTailItem> items;
            try
            {
                items = CfTailItem.FromNativeArray(eventsWasiHandle);
            }
            finally
            {
                eventsWasiHandle.Dispose();
            }
            await worker.TailAsync(items, cfEnv, cfCtx);
            WasiHostRuntime.HostResolveExport(callId, 0);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            cfCtx.DisposeAfterTurn(cfEnv);
        }
    }

    /// <summary>
    /// Registers a newly instantiated <see cref="DurableObjectBase"/> with <see cref="DurableObjectRegistry"/>
    /// using the provided WASI host handles for state and environment bindings.
    /// </summary>
    /// <param name="instance">The managed <see cref="DurableObjectBase"/> instance to register.</param>
    /// <param name="stateHandle">Host handle ID for the JavaScript <c>DurableObjectState</c>.</param>
    /// <param name="envHandle">Host handle ID for the JavaScript <c>env</c> bindings object.</param>
    /// <returns>The integer registry ID assigned to <paramref name="instance"/>.</returns>
    public static int CreateDurableObject(DurableObjectBase instance, int stateHandle, int envHandle)
    {
        try
        {
            return DurableObjectRegistry.RegisterInternal(
                instance,
                new CfDurableObjectState(new WasiJsHandle(stateHandle)),
                new CfEnv(new WasiJsHandle(envHandle)));
        }
        finally
        {
            WasiHostRuntime.DrainEventLoop();
        }
    }

    /// <summary>
    /// Releases and disposes a registered <see cref="DurableObjectBase"/> instance by its registry ID.
    /// </summary>
    /// <param name="id">The registry ID previously returned by <see cref="CreateDurableObject"/>.</param>
    public static void ReleaseDurableObject(int id)
    {
        try
        {
            DurableObjectRegistry.Release(id);
        }
        finally
        {
            WasiHostRuntime.DrainEventLoop();
        }
    }

    /// <summary>
    /// Dispatches an HTTP <c>fetch</c> request to the registered Durable Object's
    /// <see cref="DurableObjectBase.FetchAsync"/> handler.
    /// </summary>
    /// <param name="id">The registry ID of the target Durable Object instance.</param>
    /// <param name="requestHandle">Host handle ID for the incoming JavaScript <c>Request</c>.</param>
    /// <param name="callId">Host promise correlation ID resolved with the response handle or rejected on error.</param>
    public static void DurableObjectFetch(int id, int requestHandle, int callId)
    {
        _ = RunDoFetchAsync(id, requestHandle, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunDoFetchAsync(int id, int requestHandle, int callId)
    {
        var req = new CfRequest(new WasiJsHandle(requestHandle));
        try
        {
            var response = await DurableObjectRegistry.Get(id).FetchAsync(req);
            WasiHostRuntime.HostResolveExport(callId, response.NativeHandle.Id);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            req.Dispose();
        }
    }

    /// <summary>
    /// Dispatches a scheduled Durable Object <c>alarm</c> callback to the registered Durable Object's
    /// <see cref="DurableObjectBase.AlarmAsync"/> handler.
    /// </summary>
    /// <param name="id">The registry ID of the target Durable Object instance.</param>
    /// <param name="callId">Host promise correlation ID resolved upon completion or rejected on error.</param>
    public static void DurableObjectAlarm(int id, int callId)
    {
        _ = RunDoAlarmAsync(id, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunDoAlarmAsync(int id, int callId)
    {
        try
        {
            await DurableObjectRegistry.Get(id).AlarmAsync();
            WasiHostRuntime.HostResolveExport(callId, 0);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
    }

    /// <summary>
    /// Dispatches a Hibernatable WebSocket <c>webSocketMessage</c> callback to the registered Durable Object's
    /// <see cref="DurableObjectBase.WebSocketMessageAsync"/> handler.
    /// </summary>
    /// <param name="id">The registry ID of the target Durable Object instance.</param>
    /// <param name="wsHandle">Host handle ID for the JavaScript <c>WebSocket</c> that received the message.</param>
    /// <param name="textPtr">Linear memory pointer to the UTF-8 encoded text payload when <paramref name="textLen"/> is non-negative.</param>
    /// <param name="textLen">Byte length of the UTF-8 text payload, or negative if the message is binary.</param>
    /// <param name="bytesPtr">Linear memory pointer to the binary payload when <paramref name="bytesLen"/> is non-negative.</param>
    /// <param name="bytesLen">Byte length of the binary payload, or negative if the message is text.</param>
    /// <param name="callId">Host promise correlation ID resolved upon completion or rejected on error.</param>
    public static unsafe void DurableObjectWsMessage(int id, int wsHandle, int textPtr, int textLen, int bytesPtr, int bytesLen, int callId)
    {
        var text = textLen < 0 ? null : (textLen == 0 ? string.Empty : Encoding.UTF8.GetString((byte*)(nint)textPtr, textLen));
        byte[]? bytes = null;
        if (bytesLen >= 0)
        {
            bytes = bytesLen == 0 ? [] : new ReadOnlySpan<byte>((void*)(nint)bytesPtr, bytesLen).ToArray();
        }
        _ = RunDoWsMessageAsync(id, wsHandle, text, bytes, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunDoWsMessageAsync(int id, int wsHandle, string? text, byte[]? bytes, int callId)
    {
        var ws = new CfWebSocket(new WasiJsHandle(wsHandle));
        try
        {
            await DurableObjectRegistry.Get(id).WebSocketMessageAsync(ws, text, bytes);
            WasiHostRuntime.HostResolveExport(callId, 0);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            ws.Dispose();
        }
    }

    /// <summary>
    /// Dispatches a Hibernatable WebSocket <c>webSocketClose</c> callback to the registered Durable Object's
    /// <see cref="DurableObjectBase.WebSocketCloseAsync"/> handler.
    /// </summary>
    /// <param name="id">The registry ID of the target Durable Object instance.</param>
    /// <param name="wsHandle">Host handle ID for the closed JavaScript <c>WebSocket</c>.</param>
    /// <param name="code">The WebSocket close status code sent by the peer.</param>
    /// <param name="reasonPtr">Linear memory pointer to the UTF-8 encoded close reason string.</param>
    /// <param name="reasonLen">Byte length of the close reason string, or <c>0</c> if empty.</param>
    /// <param name="wasClean">Non-zero if the connection closed cleanly; <c>0</c> otherwise.</param>
    /// <param name="callId">Host promise correlation ID resolved upon completion or rejected on error.</param>
    public static unsafe void DurableObjectWsClose(int id, int wsHandle, int code, int reasonPtr, int reasonLen, int wasClean, int callId)
    {
        var reason = reasonLen <= 0 ? string.Empty : Encoding.UTF8.GetString((byte*)(nint)reasonPtr, reasonLen);
        _ = RunDoWsCloseAsync(id, wsHandle, code, reason, wasClean != 0, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunDoWsCloseAsync(int id, int wsHandle, int code, string reason, bool wasClean, int callId)
    {
        var ws = new CfWebSocket(new WasiJsHandle(wsHandle));
        try
        {
            await DurableObjectRegistry.Get(id).WebSocketCloseAsync(ws, code, reason, wasClean);
            WasiHostRuntime.HostResolveExport(callId, 0);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            ws.Dispose();
        }
    }

    /// <summary>
    /// Dispatches a Hibernatable WebSocket <c>webSocketError</c> callback to the registered Durable Object's
    /// <see cref="DurableObjectBase.WebSocketErrorAsync"/> handler.
    /// </summary>
    /// <param name="id">The registry ID of the target Durable Object instance.</param>
    /// <param name="wsHandle">Host handle ID for the JavaScript <c>WebSocket</c> that errored.</param>
    /// <param name="errorPtr">Linear memory pointer to the UTF-8 encoded error message.</param>
    /// <param name="errorLen">Byte length of the error message; if non-positive, defaults to <c>"WebSocket error"</c>.</param>
    /// <param name="callId">Host promise correlation ID resolved upon completion or rejected on error.</param>
    public static unsafe void DurableObjectWsError(int id, int wsHandle, int errorPtr, int errorLen, int callId)
    {
        var error = errorLen <= 0 ? "WebSocket error" : Encoding.UTF8.GetString((byte*)(nint)errorPtr, errorLen);
        _ = RunDoWsErrorAsync(id, wsHandle, error, callId);
        WasiHostRuntime.DrainEventLoop();
    }

    private static async Task RunDoWsErrorAsync(int id, int wsHandle, string error, int callId)
    {
        var ws = new CfWebSocket(new WasiJsHandle(wsHandle));
        try
        {
            await DurableObjectRegistry.Get(id).WebSocketErrorAsync(ws, error);
            WasiHostRuntime.HostResolveExport(callId, 0);
        }
        catch (Exception ex)
        {
            WasiHostRuntime.RejectExport(callId, ex);
        }
        finally
        {
            ws.Dispose();
        }
    }
}
#endif
