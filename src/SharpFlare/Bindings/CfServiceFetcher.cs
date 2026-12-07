using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Service Binding (<c>Fetcher</c>) for zero-overhead Worker-to-Worker HTTP calls.
/// </summary>
public sealed class CfServiceFetcher
{
    public JSObject Handle { get; }

    internal CfServiceFetcher(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public async Task<CfResponse> FetchAsync(CfRequest request)
        => new(await CfInterop.ServiceFetchRequestAsync(Handle, request.Handle));

    public async Task<CfResponse> FetchAsync(string url, CfFetchInit? init = null)
        => new(await CfInterop.ServiceFetchUrlAsync(
            Handle,
            url,
            init?.Method ?? "GET",
            init?.Headers?.Handle,
            init?.TextBody,
            init?.BytesBody));
}
