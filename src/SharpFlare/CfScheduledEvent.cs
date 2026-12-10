using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps Cloudflare Workers' <c>ScheduledController</c> passed to Cron Trigger <c>scheduled</c> handlers.
/// </summary>
public sealed class CfScheduledEvent : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfScheduledEvent(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfScheduledEvent(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfScheduledEvent(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>The cron schedule expression that triggered this execution (e.g. <c>"*/5 * * * *"</c>).</summary>
    public string Cron => CfInterop.ScheduledGetCron(NativeHandle);

    /// <summary>The scheduled UTC timestamp when this cron trigger was scheduled to run.</summary>
    public DateTimeOffset ScheduledTime
        => DateTimeOffset.FromUnixTimeMilliseconds((long)CfInterop.ScheduledGetTimeMs(NativeHandle));

    /// <summary>Prevents Cloudflare from retrying this scheduled invocation if it fails.</summary>
    public void NoRetry() => CfInterop.ScheduledNoRetry(NativeHandle);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
