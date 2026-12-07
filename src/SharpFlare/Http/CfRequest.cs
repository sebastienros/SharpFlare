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

    public string Path => Uri.AbsolutePath;

    public IReadOnlyDictionary<string, string> Query => _query ??= ParseQueryString(Uri.Query);

    public string? GetQuery(string name) => Query.TryGetValue(name, out var value) ? value : null;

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
                    var dto = JsonSerializer.Deserialize(json, SharpFlareJsonContext.Default.CfRequestPropertiesDto);
                    if (dto is not null)
                    {
                        _cf = CfRequestProperties.FromDto(dto);
                    }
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

    internal static Dictionary<string, string> ParseQueryString(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(query)) return dict;

        var span = query.AsSpan();
        if (span[0] == '?') span = span[1..];
        if (span.IsEmpty) return dict;

        while (!span.IsEmpty)
        {
            var amp = span.IndexOf('&');
            var part = amp >= 0 ? span[..amp] : span;
            span = amp >= 0 ? span[(amp + 1)..] : ReadOnlySpan<char>.Empty;

            if (part.IsEmpty) continue;
            var eq = part.IndexOf('=');
            if (eq >= 0)
            {
                var k = Uri.UnescapeDataString(part[..eq].ToString().Replace('+', ' '));
                var v = Uri.UnescapeDataString(part[(eq + 1)..].ToString().Replace('+', ' '));
                dict[k] = v;
            }
            else
            {
                var k = Uri.UnescapeDataString(part.ToString().Replace('+', ' '));
                dict[k] = string.Empty;
            }
        }
        return dict;
    }
}
