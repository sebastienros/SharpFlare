#if SHARPFLARE_WASI
using System.ComponentModel;
using System.Text;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare.Internal;

/// <summary>
/// Runtime bridge invoked by source-generated <c>[UnmanagedCallersOnly]</c> entrypoints on .NET 12 NativeAOT WASI.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SharpFlareWasiBridge
{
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
