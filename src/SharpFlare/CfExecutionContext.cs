using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps Cloudflare Workers' <c>ExecutionContext</c> (<c>ctx</c>), enabling background tasks via
/// <see cref="WaitUntil"/> and origin failover via <see cref="PassThroughOnException"/>.
/// </summary>
public sealed class CfExecutionContext
{
    public JSObject Handle { get; }

    public CfExecutionContext(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    /// <summary>
    /// Extends the lifetime of the Worker event handler until <paramref name="task"/> completes
    /// without blocking the HTTP response.
    /// </summary>
    public void WaitUntil(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var deferred = CfInterop.CtxWaitUntilDeferred(Handle);
        _ = SettleDeferredAsync(task, deferred);
    }

    internal static async Task SettleDeferredAsync(Task task, JSObject deferred)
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
    }

    /// <summary>
    /// Instructs Cloudflare to fail open and proxy the request to the origin server if the Worker throws an unhandled exception.
    /// </summary>
    public void PassThroughOnException()
        => CfInterop.CtxPassThroughOnException(Handle);
}
