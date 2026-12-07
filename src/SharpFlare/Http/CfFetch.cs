using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Options for outbound <see cref="CfFetch"/> requests.
/// </summary>
public sealed class CfFetchInit
{
    public string Method { get; set; } = "GET";
    public CfHeaders? Headers { get; set; }
    public string? TextBody { get; set; }
    public byte[]? BytesBody { get; set; }
    public int? CacheTtl { get; set; }
    public bool? CacheEverything { get; set; }
    public string? CacheKey { get; set; }
}

/// <summary>
/// Performs outbound HTTP requests via Cloudflare Workers' global <c>fetch()</c> API.
/// </summary>
public static class CfFetch
{
    public static async Task<CfResponse> FetchAsync(string url, CfFetchInit? init = null)
    {
        var cfJson = SerializeCfOptions(init);
        var handle = await CfInterop.FetchUrlAsync(
            url,
            init?.Method ?? "GET",
            init?.Headers?.Handle,
            init?.TextBody,
            init?.BytesBody,
            cfJson);
        return new CfResponse(handle);
    }

    public static async Task<CfResponse> FetchAsync(CfRequest request, CfFetchInit? cfOptions = null)
    {
        var cfJson = SerializeCfOptions(cfOptions);
        var handle = await CfInterop.FetchRequestAsync(request.Handle, cfJson);
        return new CfResponse(handle);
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
