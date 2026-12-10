using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Options for outbound <see cref="CfFetch"/> requests, combining standard Fetch <c>RequestInit</c> properties
/// with Cloudflare-specific <c>RequestInitCfProperties</c> (<c>cf</c>) caching directives.
/// </summary>
public sealed class CfFetchInit
{
    /// <summary>
    /// Gets or sets the HTTP request method. Defaults to <c>"GET"</c>.
    /// </summary>
    /// <remarks>
    /// Cloudflare Workers supports all standard HTTP request methods except <c>CONNECT</c>.
    /// Requests using <c>GET</c> or <c>HEAD</c> cannot include a body.
    /// </remarks>
    public string Method { get; set; } = "GET";

    /// <summary>
    /// Gets or sets optional HTTP headers to send with the outbound request.
    /// </summary>
    public CfHeaders? Headers { get; set; }

    /// <summary>
    /// Gets or sets an optional UTF-8 string body for the outbound request.
    /// </summary>
    public string? TextBody { get; set; }

    /// <summary>
    /// Gets or sets an optional binary body for the outbound request.
    /// </summary>
    public byte[]? BytesBody { get; set; }

    /// <summary>
    /// Gets or sets the Cloudflare <c>cf.cacheTtl</c> directive in seconds, forcing Cloudflare to cache the response
    /// for the specified duration regardless of origin cache headers.
    /// </summary>
    /// <remarks>
    /// Equivalent to setting both the Edge Cache TTL and Cache Level (Cache Everything) Page Rules.
    /// Must be zero or a positive integer (<c>0</c> expires the cached asset immediately). Applies to <c>GET</c> and <c>HEAD</c> requests only.
    /// </remarks>
    public int? CacheTtl { get; set; }

    /// <summary>
    /// Gets or sets the Cloudflare <c>cf.cacheEverything</c> directive, which treats all content as static and caches
    /// all file types beyond Cloudflare's default cached extensions while respecting origin cache headers.
    /// </summary>
    /// <remarks>
    /// Equivalent to setting the Page Rule Cache Level to Cache Everything. Defaults to <see langword="false"/> when unset.
    /// Applies to <c>GET</c> and <c>HEAD</c> requests only.
    /// </remarks>
    public bool? CacheEverything { get; set; }

    /// <summary>
    /// Gets or sets the Cloudflare <c>cf.cacheKey</c> custom cache key used to determine whether two requests
    /// map to the same cached response on Cloudflare's global network.
    /// </summary>
    public string? CacheKey { get; set; }
}

/// <summary>
/// Performs outbound HTTP requests via Cloudflare Workers' global <c>fetch()</c> API
/// and creates standard .NET <see cref="HttpClient"/> instances backed by <see cref="CfFetchHttpMessageHandler"/>.
/// </summary>
/// <remarks>
/// Asynchronous I/O operations such as <c>fetch()</c> must be invoked inside an active Worker handler context
/// (calling <c>fetch()</c> during global script startup throws an error in the Workers runtime).
/// Worker-to-Worker requests require Service bindings or the <c>global_fetch_strictly_public</c> compatibility flag.
/// </remarks>
public static class CfFetch
{
    /// <summary>
    /// Sends an asynchronous outbound HTTP request to the specified URL using Cloudflare Workers' global <c>fetch()</c>.
    /// </summary>
    /// <param name="url">The target absolute URL to fetch.</param>
    /// <param name="init">Optional request method, headers, body, and Cloudflare <c>cf</c> cache options.</param>
    /// <returns>A task that resolves with a disposable <see cref="CfResponse"/> returned by the remote server or cache.</returns>
    public static async Task<CfResponse> FetchAsync(string url, CfFetchInit? init = null)
    {
        var cfJson = SerializeCfOptions(init);
        var handle = await CfInterop.FetchUrlAsync(
            url,
            init?.Method ?? "GET",
            init?.Headers?.NativeHandle,
            init?.TextBody,
            init?.BytesBody,
            cfJson);
        return new CfResponse(handle);
    }

    /// <summary>
    /// Sends an asynchronous outbound HTTP request using an existing <see cref="CfRequest"/> via Cloudflare Workers' global <c>fetch()</c>.
    /// </summary>
    /// <param name="request">The <see cref="CfRequest"/> to dispatch (for example, a forwarded incoming request or one created via <see cref="CfRequest.Create"/>).</param>
    /// <param name="cfOptions">Optional Cloudflare <c>cf</c> caching directives (<see cref="CfFetchInit.CacheTtl"/>, <see cref="CfFetchInit.CacheEverything"/>, <see cref="CfFetchInit.CacheKey"/>) to apply to the subrequest.</param>
    /// <returns>A task that resolves with a disposable <see cref="CfResponse"/> returned by the remote server or cache.</returns>
    public static async Task<CfResponse> FetchAsync(CfRequest request, CfFetchInit? cfOptions = null)
    {
        var cfJson = SerializeCfOptions(cfOptions);
        var handle = await CfInterop.FetchRequestAsync(request.NativeHandle, cfJson);
        return new CfResponse(handle);
    }

    /// <summary>
    /// Creates a standard <see cref="HttpClient"/> backed by <see cref="CfFetchHttpMessageHandler"/>
    /// so AOT-compatible .NET HTTP clients work natively on Cloudflare Workers.
    /// </summary>
    /// <param name="baseAddress">Optional base URI for relative requests issued by the returned <see cref="HttpClient"/>.</param>
    /// <returns>A new <see cref="HttpClient"/> configured to route requests through <see cref="CfFetch"/>.</returns>
    public static HttpClient CreateHttpClient(Uri? baseAddress = null)
    {
        var client = new HttpClient(new CfFetchHttpMessageHandler(), disposeHandler: true);
        if (baseAddress is not null)
        {
            client.BaseAddress = baseAddress;
        }
        return client;
    }

    private static string? SerializeCfOptions(CfFetchInit? init)
    {
        if (init is null || (!init.CacheTtl.HasValue && !init.CacheEverything.HasValue && init.CacheKey is null))
        {
            return null;
        }

        return SharpFlareJson.WriteObject(w =>
        {
            if (init.CacheTtl.HasValue) w.WriteNumber("cacheTtl"u8, init.CacheTtl.Value);
            if (init.CacheEverything.HasValue) w.WriteBoolean("cacheEverything"u8, init.CacheEverything.Value);
            if (init.CacheKey is not null) w.WriteString("cacheKey"u8, init.CacheKey);
        });
    }
}
