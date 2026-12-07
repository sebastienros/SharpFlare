using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps the Cloudflare Workers Cache API (<c>caches.default</c> and <c>caches.open(name)</c>).
/// </summary>
public sealed class CfCache
{
    public JSObject Handle { get; }

    internal CfCache(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public static CfCache Default => new(CfInterop.CacheDefault());

    public static async Task<CfCache> OpenAsync(string cacheName)
        => new(await CfInterop.CacheOpenAsync(cacheName));

    public async Task<CfResponse?> MatchAsync(string url, bool ignoreMethod = false)
    {
        var handle = await CfInterop.CacheMatchUrlAsync(Handle, url, ignoreMethod);
        return handle is null ? null : new CfResponse(handle);
    }

    public async Task<CfResponse?> MatchAsync(CfRequest request, bool ignoreMethod = false)
    {
        var handle = await CfInterop.CacheMatchRequestAsync(Handle, request.Handle, ignoreMethod);
        return handle is null ? null : new CfResponse(handle);
    }

    public Task PutAsync(string url, CfResponse response)
        => CfInterop.CachePutUrlAsync(Handle, url, response.Handle);

    public Task PutAsync(CfRequest request, CfResponse response)
        => CfInterop.CachePutRequestAsync(Handle, request.Handle, response.Handle);

    public Task<bool> DeleteAsync(string url, bool ignoreMethod = false)
        => CfInterop.CacheDeleteUrlAsync(Handle, url, ignoreMethod);

    public Task<bool> DeleteAsync(CfRequest request, bool ignoreMethod = false)
        => CfInterop.CacheDeleteRequestAsync(Handle, request.Handle, ignoreMethod);
}
