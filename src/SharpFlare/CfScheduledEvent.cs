using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps Cloudflare Workers' <c>ScheduledController</c> passed to Cron Trigger
/// <see cref="WorkerEntrypoint.ScheduledAsync"/> handlers.
/// </summary>
public sealed class CfScheduledEvent : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>ScheduledController</c> handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new instance of the <see cref="CfScheduledEvent"/> class wrapping the specified
    /// JavaScript <c>ScheduledController</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the <c>ScheduledController</c>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfScheduledEvent(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>ScheduledController</c> handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new instance of the <see cref="CfScheduledEvent"/> class wrapping the specified
    /// JavaScript <c>ScheduledController</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the <c>ScheduledController</c>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public CfScheduledEvent(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfScheduledEvent(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Gets the exact Cron Trigger expression string that started this scheduled execution
    /// (<c>controller.cron</c>, for example <c>"*/5 * * * *"</c>).
    /// </summary>
    /// <remarks>
    /// When multiple Cron Triggers are configured for a single Worker, compare this value character-for-character
    /// (including spacing) against your configured schedules to dispatch schedule-specific logic.
    /// </remarks>
    public string Cron => CfInterop.ScheduledGetCron(NativeHandle);

    /// <summary>
    /// Gets the scheduled UTC timestamp when this Cron Trigger event was scheduled to execute
    /// (<c>controller.scheduledTime</c>).
    /// </summary>
    public DateTimeOffset ScheduledTime
        => DateTimeOffset.FromUnixTimeMilliseconds((long)CfInterop.ScheduledGetTimeMs(NativeHandle));

    /// <summary>
    /// Calls <c>controller.noRetry()</c> to instruct the Workers runtime not to retry this scheduled
    /// invocation if the handler fails.
    /// </summary>
    public void NoRetry() => CfInterop.ScheduledNoRetry(NativeHandle);

    /// <summary>
    /// Releases the underlying host handle associated with this <see cref="CfScheduledEvent"/> instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
