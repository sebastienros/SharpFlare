using System.Text.Json;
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
        string? cfJson = null;
        if (init is not null && (init.CacheTtl.HasValue || init.CacheEverything.HasValue || init.CacheKey is not null))
        {
            cfJson = JsonSerializer.Serialize(new FetchCfOptionsDto
            {
                CacheTtl = init.CacheTtl,
                CacheEverything = init.CacheEverything,
                CacheKey = init.CacheKey,
            }, SharpFlareJsonContext.Default.FetchCfOptionsDto);
        }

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
        string? cfJson = null;
        if (cfOptions is not null && (cfOptions.CacheTtl.HasValue || cfOptions.CacheEverything.HasValue || cfOptions.CacheKey is not null))
        {
            cfJson = JsonSerializer.Serialize(new FetchCfOptionsDto
            {
                CacheTtl = cfOptions.CacheTtl,
                CacheEverything = cfOptions.CacheEverything,
                CacheKey = cfOptions.CacheKey,
            }, SharpFlareJsonContext.Default.FetchCfOptionsDto);
        }

        var handle = await CfInterop.FetchRequestAsync(request.Handle, cfJson);
        return new CfResponse(handle);
    }
}
