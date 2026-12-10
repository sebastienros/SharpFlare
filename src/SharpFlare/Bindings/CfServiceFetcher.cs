using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Service Binding (<c>Fetcher</c>) for zero-overhead Worker-to-Worker HTTP calls
/// (<c>env.SERVICE.fetch()</c>) without going through a publicly accessible URL, or a Static Assets
/// binding (<c>env.ASSETS.fetch()</c>) for dynamically serving deployed static assets.
/// </summary>
/// <remarks>
/// <para>
/// Obtain an instance via <see cref="CfEnv.GetService"/> (for Worker-to-Worker Service Bindings) or
/// <see cref="CfEnv.GetAssets"/> (for Static Assets).
/// </para>
/// <para>
/// Service Binding invocations incur zero added network latency or extra cost: by default both
/// Workers run on the same thread of the same Cloudflare server (or in optimal locations when Smart
/// Placement is enabled). Each call counts toward the subrequest limit and the 32-invocation-per-request
/// Worker limit, but does not count toward simultaneous open connection limits.
/// </para>
/// <para>
/// When used with a Static Assets binding (<c>env.ASSETS</c>), only the URL pathname is matched
/// case-sensitively against the current Worker version's deployed assets (including configured HTML
/// handling and missing-asset fallbacks); the hostname in the request URL is ignored.
/// </para>
/// </remarks>
public sealed class CfServiceFetcher : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>Fetcher</c> binding handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfServiceFetcher(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>Fetcher</c> binding handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly (<c>NETWASM</c>) runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfServiceFetcher(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Sends an HTTP <see cref="CfRequest"/> directly to the bound target Worker's <c>fetch()</c>
    /// handler or Static Assets binding (<c>fetcher.fetch(request)</c>).
    /// </summary>
    /// <param name="request">
    /// The incoming or manually constructed <see cref="CfRequest"/> to forward. Manually constructed
    /// requests must specify a valid, fully qualified URL with a hostname (for example,
    /// <c>https://assets.local/path</c> for Static Assets).
    /// </param>
    /// <returns>
    /// A task that resolves to the <see cref="CfResponse"/> once response headers are received.
    /// </returns>
    /// <remarks>
    /// Awaiting this method resolves when response headers arrive; the body may still be streaming.
    /// Return the response to the client, consume its body, or cancel its body stream to avoid
    /// leaking resources or prematurely canceling downstream work.
    /// </remarks>
    public async Task<CfResponse> FetchAsync(CfRequest request)
        => new(await CfInterop.ServiceFetchRequestAsync(NativeHandle, request.NativeHandle).ConfigureAwait(false));

    /// <summary>
    /// Sends an HTTP request for the specified URL directly to the bound target Worker's <c>fetch()</c>
    /// handler or Static Assets binding (<c>fetcher.fetch(url, init)</c>).
    /// </summary>
    /// <param name="url">
    /// A valid, fully qualified URL with a hostname (for example, <c>https://service.internal/items</c>
    /// or <c>https://assets.local/index.html</c>). For Static Assets, only the pathname is matched.
    /// </param>
    /// <param name="init">
    /// Optional request configuration specifying the HTTP method (defaults to <c>"GET"</c>), headers,
    /// and text or binary request body.
    /// </param>
    /// <returns>
    /// A task that resolves to the <see cref="CfResponse"/> once response headers are received.
    /// </returns>
    public async Task<CfResponse> FetchAsync(string url, CfFetchInit? init = null)
        => new(await CfInterop.ServiceFetchUrlAsync(
            NativeHandle,
            url,
            init?.Method ?? "GET",
            init?.Headers?.NativeHandle,
            init?.TextBody,
            init?.BytesBody).ConfigureAwait(false));

    /// <summary>
    /// Releases the underlying JavaScript <c>Fetcher</c> binding handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
