using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps Cloudflare Workers' <c>ExecutionContext</c> (<c>ctx</c>), providing methods to manage
/// the lifecycle of a Worker invocation, including extending execution for background tasks via
/// <see cref="WaitUntil"/> and failing open to an origin server via <see cref="PassThroughOnException"/>.
/// </summary>
public sealed class CfExecutionContext : IDisposable
{
    private List<Task>? _pendingTasks;
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>ExecutionContext</c> handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new instance of the <see cref="CfExecutionContext"/> class wrapping the specified
    /// JavaScript <c>ExecutionContext</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the Worker's <c>ctx</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfExecutionContext(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>ExecutionContext</c> handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new instance of the <see cref="CfExecutionContext"/> class wrapping the specified
    /// JavaScript <c>ExecutionContext</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the Worker's <c>ctx</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public CfExecutionContext(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfExecutionContext(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Extends the lifetime of the Worker invocation until <paramref name="task"/> settles, allowing
    /// asynchronous work (such as analytics reporting or Cache API writes) to continue after a response
    /// has been returned without blocking the client.
    /// </summary>
    /// <param name="task">The asynchronous task that the Workers runtime should await before terminating the invocation.</param>
    /// <remarks>
    /// <para>
    /// Asynchronous operations that are neither awaited nor registered with <see cref="WaitUntil"/> may be
    /// canceled when the handler completes, dropping logs or leaving writes unfinished.
    /// </para>
    /// <para>
    /// <see cref="WaitUntil"/> may be called multiple times; similar to JavaScript's <c>Promise.allSettled</c>,
    /// a faulted task does not cancel other tasks passed to <see cref="WaitUntil"/>. For work that may exceed
    /// the <c>waitUntil()</c> time limit or requires reliable retries, use Cloudflare Queues; for emitting logs
    /// and uncaught exceptions even on handler failure, prefer Tail Workers.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="task"/> is <see langword="null"/>.</exception>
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
    /// Disposes turn-scoped resources (<paramref name="items"/> and this context) immediately when no
    /// <see cref="WaitUntil"/> tasks are pending, or asynchronously once all pending background tasks settle.
    /// </summary>
    /// <param name="items">Turn-scoped disposable handles (such as request, batch, or environment wrappers) to dispose once the turn finishes.</param>
    /// <remarks>
    /// Used by SharpFlare's generated Worker entry-point glue so that host handles remain alive while
    /// background <see cref="WaitUntil"/> tasks are still executing.
    /// </remarks>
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
    /// Instructs Cloudflare to fail open and proxy the incoming request through to the origin server
    /// if the Worker throws an unhandled exception.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Useful when deploying a Worker in front of an existing origin so that unexpected code errors fall back
    /// to the origin service. This protects against uncaught code exceptions only; it does not mitigate
    /// runtime limit failures such as exceeding CPU or memory limits.
    /// </para>
    /// <para>
    /// Because the Workers runtime streams request bodies without buffering them, if an unhandled exception
    /// occurs after the request body has already been consumed, the fallback request sent to the origin will
    /// not contain the original body.
    /// </para>
    /// </remarks>
    public void PassThroughOnException()
        => CfInterop.CtxPassThroughOnException(NativeHandle);

    /// <summary>
    /// Releases the underlying host handle associated with this <see cref="CfExecutionContext"/> instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
