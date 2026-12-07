using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps an incoming or outgoing Cloudflare Workers <c>Request</c>.
/// </summary>
public sealed class CfRequest
{
    private Uri? _uri;
    private string? _path;
    private CfHeaders? _headers;
    private CfRequestProperties? _cf;
    private bool _cfLoaded;
    private IReadOnlyDictionary<string, string>? _query;

    public JSObject Handle { get; }

    public CfRequest(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public string Method => CfInterop.ReqGetMethod(Handle);

    public string Url => CfInterop.ReqGetUrl(Handle);

    public Uri Uri => _uri ??= new Uri(Url);

    public string Path => _path ??= CfInterop.ReqGetPathname(Handle);

    public IReadOnlyDictionary<string, string> Query => _query ??= LoadQueryDictionary();

    public string? GetQuery(string name)
        => _query is not null
            ? (_query.TryGetValue(name, out var value) ? value : null)
            : CfInterop.ReqGetQueryParam(Handle, name);

    public CfHeaders Headers => _headers ??= new CfHeaders(CfInterop.ReqGetHeaders(Handle));

    public CfRequestProperties? Cf
    {
        get
        {
            if (!_cfLoaded)
            {
                _cfLoaded = true;
                var json = CfInterop.ReqGetCfJson(Handle);
                if (!string.IsNullOrEmpty(json))
                {
                    _cf = CfRequestProperties.FromJson(json);
                }
            }
            return _cf;
        }
    }

    public Task<string> TextAsync() => CfInterop.ReqTextAsync(Handle);

    public Task<byte[]> BytesAsync() => CfInterop.ReqBytesAsync(Handle);

    public async Task<T?> JsonAsync<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var text = await TextAsync();
        return JsonSerializer.Deserialize(text, jsonTypeInfo);
    }

    public async Task<JsonDocument> JsonDocumentAsync()
    {
        var text = await TextAsync();
        return JsonDocument.Parse(text);
    }

    public CfRequest Clone() => new(CfInterop.ReqClone(Handle));

    private Dictionary<string, string> LoadQueryDictionary()
    {
        var pairs = SharpFlareJson.ReadStringPairs(CfInterop.ReqGetQueryJson(Handle));
        var dict = new Dictionary<string, string>(pairs.Count, StringComparer.Ordinal);
        foreach (var pair in pairs)
        {
            dict[pair.Key] = pair.Value;
        }
        return dict;
    }
}
