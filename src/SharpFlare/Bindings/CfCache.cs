using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps the Cloudflare Workers Cache API (<c>caches.default</c> and <c>caches.open(name)</c>) for
/// fine-grained programmatic reading and writing of responses in the Cloudflare global network cache.
/// </summary>
/// <remarks>
/// <para>
/// Cache API entries are local to the originating Cloudflare data center and do not replicate across
/// data centers. <c>cache.put()</c> is not compatible with tiered caching; use the Fetch API for
/// tiered caching. Cache API operations are functional on Workers deployed to custom domains and on
/// Pages Functions, but have no effect in the Workers dashboard editor or Playground previews.
/// </para>
/// <para>
/// Unlike the browser Cache API, the Cloudflare Workers Cache API respects HTTP caching headers
/// (<c>Cache-Control</c>, <c>Cache-Tag</c>, <c>ETag</c>, <c>Expires</c>, and <c>Last-Modified</c>)
/// on responses passed to <c>put()</c>, as well as conditional and range headers (<c>Range</c>,
/// <c>If-Modified-Since</c>, and <c>If-None-Match</c>) on requests passed to <c>match()</c>. The
/// <c>stale-while-revalidate</c> and <c>stale-if-error</c> directives, as well as the browser
/// <c>ignoreSearch</c> and <c>ignoreVary</c> options, are not supported.
/// </para>
/// </remarks>
public sealed class CfCache : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>Cache</c> object handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfCache(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>Cache</c> object handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly (<c>NETWASM</c>) runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfCache(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Gets the single global default cache instance exposed by the Cloudflare Workers runtime (<c>caches.default</c>).
    /// </summary>
    public static CfCache Default => new(CfInterop.CacheDefault());

    /// <summary>
    /// Opens or creates a named <see cref="CfCache"/> instance via <c>caches.open(cacheName)</c>.
    /// </summary>
    /// <param name="cacheName">The name identifying the custom cache namespace to open.</param>
    /// <returns>A task that resolves to the opened <see cref="CfCache"/> instance.</returns>
    public static async Task<CfCache> OpenAsync(string cacheName)
        => new(await CfInterop.CacheOpenAsync(cacheName).ConfigureAwait(false));

    /// <summary>
    /// Checks the cache for a response matching the specified URL (<c>cache.match(url, options)</c>).
    /// </summary>
    /// <param name="url">
    /// The URL string used as the cache lookup key (interpreted as the URL for a new <c>Request</c> object).
    /// </param>
    /// <param name="ignoreMethod">
    /// When <see langword="true"/>, considers the request method to be <c>GET</c> regardless of its actual value.
    /// Defaults to <see langword="false"/>.
    /// </param>
    /// <returns>
    /// A task that resolves to the cached <see cref="CfResponse"/> if found, or <see langword="null"/>
    /// if the entry is missing or expired. Never sends a subrequest to the origin.
    /// </returns>
    /// <remarks>
    /// Responses returned by <c>cache.match()</c> do not include the <c>Cache-Tag</c> header.
    /// </remarks>
    public async Task<CfResponse?> MatchAsync(string url, bool ignoreMethod = false)
    {
        var handle = await CfInterop.CacheMatchUrlAsync(NativeHandle, url, ignoreMethod).ConfigureAwait(false);
        return handle is null ? null : new CfResponse(handle);
    }

    /// <summary>
    /// Checks the cache for a response matching the specified request (<c>cache.match(request, options)</c>).
    /// </summary>
    /// <param name="request">
    /// The <see cref="CfRequest"/> used as the cache lookup key. Supports <c>Range</c> (returning <c>206</c>),
    /// <c>If-Modified-Since</c> (returning <c>304</c>), and <c>If-None-Match</c> (returning <c>304</c>) headers.
    /// </param>
    /// <param name="ignoreMethod">
    /// When <see langword="true"/>, considers the request method to be <c>GET</c> regardless of its actual value.
    /// Defaults to <see langword="false"/>.
    /// </param>
    /// <returns>
    /// A task that resolves to the cached <see cref="CfResponse"/> if found, or <see langword="null"/>
    /// if the entry is missing or expired. Never sends a subrequest to the origin.
    /// </returns>
    /// <remarks>
    /// Responses returned by <c>cache.match()</c> do not include the <c>Cache-Tag</c> header.
    /// </remarks>
    public async Task<CfResponse?> MatchAsync(CfRequest request, bool ignoreMethod = false)
    {
        var handle = await CfInterop.CacheMatchRequestAsync(NativeHandle, request.NativeHandle, ignoreMethod).ConfigureAwait(false);
        return handle is null ? null : new CfResponse(handle);
    }

    /// <summary>
    /// Attempts to store a response in the cache keyed by the specified URL (<c>cache.put(url, response)</c>).
    /// </summary>
    /// <param name="url">
    /// The URL string to use as the cache key (interpreted as the URL for a new <c>GET</c> <c>Request</c>).
    /// </param>
    /// <param name="response">The <see cref="CfResponse"/> to store under the given key.</param>
    /// <returns>
    /// A task that completes when the cache operation finishes, regardless of whether the response was stored.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Respects <c>Cache-Control</c>, <c>Cache-Tag</c>, <c>ETag</c>, <c>Expires</c>, and <c>Last-Modified</c>
    /// headers on <paramref name="response"/>. Responses containing a <c>Set-Cookie</c> header are never
    /// cached unless the header is removed or <c>Cache-Control: private=Set-Cookie</c> is set.
    /// </para>
    /// <para>
    /// Throws an error if <paramref name="response"/> has status <c>206 Partial Content</c> or contains
    /// <c>Vary: *</c>, and fails with a <c>413</c> error if <c>Cache-Control</c> forbids caching or the
    /// response exceeds the maximum cacheable size.
    /// </para>
    /// </remarks>
    public Task PutAsync(string url, CfResponse response)
        => CfInterop.CachePutUrlAsync(NativeHandle, url, response.NativeHandle);

    /// <summary>
    /// Attempts to store a response in the cache keyed by the specified request (<c>cache.put(request, response)</c>).
    /// </summary>
    /// <param name="request">The <see cref="CfRequest"/> to use as the cache key. Must use the <c>GET</c> method.</param>
    /// <param name="response">The <see cref="CfResponse"/> to store under the given key.</param>
    /// <returns>
    /// A task that completes when the cache operation finishes, regardless of whether the response was stored.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Respects <c>Cache-Control</c>, <c>Cache-Tag</c>, <c>ETag</c>, <c>Expires</c>, and <c>Last-Modified</c>
    /// headers on <paramref name="response"/>. Responses containing a <c>Set-Cookie</c> header are never
    /// cached unless the header is removed or <c>Cache-Control: private=Set-Cookie</c> is set.
    /// </para>
    /// <para>
    /// Throws an error if <paramref name="request"/> uses a method other than <c>GET</c>, if
    /// <paramref name="response"/> has status <c>206 Partial Content</c>, or if <paramref name="response"/>
    /// contains <c>Vary: *</c>. Fails with a <c>413</c> error if <c>Cache-Control</c> forbids caching or the
    /// response is too large.
    /// </para>
    /// </remarks>
    public Task PutAsync(CfRequest request, CfResponse response)
        => CfInterop.CachePutRequestAsync(NativeHandle, request.NativeHandle, response.NativeHandle);

    /// <summary>
    /// Deletes the cached response matching the specified URL from the local data center's cache
    /// (<c>cache.delete(url, options)</c>).
    /// </summary>
    /// <param name="url">
    /// The URL string used as the cache lookup key (interpreted as the URL for a new <c>Request</c> object).
    /// </param>
    /// <param name="ignoreMethod">
    /// When <see langword="true"/>, considers the request method to be <c>GET</c> regardless of its actual value.
    /// Defaults to <see langword="false"/>.
    /// </param>
    /// <returns>
    /// A task that resolves to <see langword="true"/> if the response was cached and has now been deleted,
    /// or <see langword="false"/> if the response was not in the cache at the time of deletion.
    /// </returns>
    /// <remarks>
    /// <c>cache.delete()</c> only purges content in the Cloudflare data center where the Worker was invoked.
    /// </remarks>
    public Task<bool> DeleteAsync(string url, bool ignoreMethod = false)
        => CfInterop.CacheDeleteUrlAsync(NativeHandle, url, ignoreMethod);

    /// <summary>
    /// Deletes the cached response matching the specified request from the local data center's cache
    /// (<c>cache.delete(request, options)</c>).
    /// </summary>
    /// <param name="request">The <see cref="CfRequest"/> used as the cache lookup key.</param>
    /// <param name="ignoreMethod">
    /// When <see langword="true"/>, considers the request method to be <c>GET</c> regardless of its actual value.
    /// Defaults to <see langword="false"/>.
    /// </param>
    /// <returns>
    /// A task that resolves to <see langword="true"/> if the response was cached and has now been deleted,
    /// or <see langword="false"/> if the response was not in the cache at the time of deletion.
    /// </returns>
    /// <remarks>
    /// <c>cache.delete()</c> only purges content in the Cloudflare data center where the Worker was invoked.
    /// </remarks>
    public Task<bool> DeleteAsync(CfRequest request, bool ignoreMethod = false)
        => CfInterop.CacheDeleteRequestAsync(NativeHandle, request.NativeHandle, ignoreMethod);

    /// <summary>
    /// Releases the underlying JavaScript <c>Cache</c> handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
