using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps the Cloudflare Workers Cache API (<c>caches.default</c> and <c>caches.open(name)</c>).
/// </summary>
public sealed class CfCache : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfCache(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfCache(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public static CfCache Default => new(CfInterop.CacheDefault());

    public static async Task<CfCache> OpenAsync(string cacheName)
        => new(await CfInterop.CacheOpenAsync(cacheName).ConfigureAwait(false));

    public async Task<CfResponse?> MatchAsync(string url, bool ignoreMethod = false)
    {
        var handle = await CfInterop.CacheMatchUrlAsync(NativeHandle, url, ignoreMethod).ConfigureAwait(false);
        return handle is null ? null : new CfResponse(handle);
    }

    public async Task<CfResponse?> MatchAsync(CfRequest request, bool ignoreMethod = false)
    {
        var handle = await CfInterop.CacheMatchRequestAsync(NativeHandle, request.NativeHandle, ignoreMethod).ConfigureAwait(false);
        return handle is null ? null : new CfResponse(handle);
    }

    public Task PutAsync(string url, CfResponse response)
        => CfInterop.CachePutUrlAsync(NativeHandle, url, response.NativeHandle);

    public Task PutAsync(CfRequest request, CfResponse response)
        => CfInterop.CachePutRequestAsync(NativeHandle, request.NativeHandle, response.NativeHandle);

    public Task<bool> DeleteAsync(string url, bool ignoreMethod = false)
        => CfInterop.CacheDeleteUrlAsync(NativeHandle, url, ignoreMethod);

    public Task<bool> DeleteAsync(CfRequest request, bool ignoreMethod = false)
        => CfInterop.CacheDeleteRequestAsync(NativeHandle, request.NativeHandle, ignoreMethod);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
