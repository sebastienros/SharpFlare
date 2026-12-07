using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps Cloudflare Workers' <c>ScheduledController</c> passed to Cron Trigger <c>scheduled</c> handlers.
/// </summary>
public sealed class CfScheduledEvent
{
    public JSObject Handle { get; }

    public CfScheduledEvent(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    /// <summary>The cron schedule expression that triggered this execution (e.g. <c>"*/5 * * * *"</c>).</summary>
    public string Cron => CfInterop.ScheduledGetCron(Handle);

    /// <summary>The scheduled UTC timestamp when this cron trigger was scheduled to run.</summary>
    public DateTimeOffset ScheduledTime
        => DateTimeOffset.FromUnixTimeMilliseconds((long)CfInterop.ScheduledGetTimeMs(Handle));

    /// <summary>Prevents Cloudflare from retrying this scheduled invocation if it fails.</summary>
    public void NoRetry() => CfInterop.ScheduledNoRetry(Handle);
}
