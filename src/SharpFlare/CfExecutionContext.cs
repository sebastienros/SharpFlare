using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps Cloudflare Workers' <c>ExecutionContext</c> (<c>ctx</c>), enabling background tasks via
/// <see cref="WaitUntil"/> and origin failover via <see cref="PassThroughOnException"/>.
/// </summary>
public sealed class CfExecutionContext : IDisposable
{
    private List<Task>? _pendingTasks;
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfExecutionContext(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfExecutionContext(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfExecutionContext(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Extends the lifetime of the Worker event handler until <paramref name="task"/> completes
    /// without blocking the HTTP response.
    /// </summary>
    public void WaitUntil(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var deferred = CfInterop.CtxWaitUntilDeferred(NativeHandle);
        var settled = SettleDeferredAsync(task, deferred);
        if (!settled.IsCompleted)
        {
            _pendingTasks ??= [];
            _pendingTasks.Add(settled);
        }
    }

    /// <summary>
    /// Disposes turn-scoped handles (<paramref name="items"/> and this context) immediately when no
    /// <see cref="WaitUntil"/> tasks are pending, or after all pending background tasks complete.
    /// </summary>
    public void DisposeAfterTurn(params IDisposable[] items)
    {
        if (_pendingTasks is null || _pendingTasks.Count == 0)
        {
            DisposeAll(items);
            Dispose();
            return;
        }

        var tasks = _pendingTasks.ToArray();
        _pendingTasks.Clear();
        _ = DisposeAfterTasksAsync(tasks, items);
    }

    private async Task DisposeAfterTasksAsync(Task[] tasks, IDisposable[] items)
    {
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch
        {
            // Background failures are propagated via deferred rejection.
        }
        finally
        {
            DisposeAll(items);
            Dispose();
        }
    }

    private static void DisposeAll(IDisposable[] items)
    {
        foreach (var item in items)
        {
            item.Dispose();
        }
    }

    internal static async Task SettleDeferredAsync(Task task, HostHandle deferred)
    {
        try
        {
            await task;
            CfInterop.DeferredResolve(deferred);
        }
        catch (Exception ex)
        {
            CfInterop.DeferredReject(deferred, ex.ToString());
        }
        finally
        {
            deferred.Dispose();
        }
    }

    /// <summary>
    /// Instructs Cloudflare to fail open and proxy the request to the origin server if the Worker throws an unhandled exception.
    /// </summary>
    public void PassThroughOnException()
        => CfInterop.CtxPassThroughOnException(NativeHandle);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
