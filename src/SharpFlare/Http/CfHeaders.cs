using System.Collections;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Workers <c>Headers</c> object.
/// </summary>
public sealed class CfHeaders : IEnumerable<KeyValuePair<string, string>>
{
    internal JSObject Handle { get; }

    public CfHeaders()
    {
        Handle = CfInterop.HeadersCreate();
    }

    internal CfHeaders(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public string? Get(string name) => CfInterop.HeadersGet(Handle, name);

    public string? this[string name]
    {
        get => Get(name);
        set
        {
            if (value is null) Delete(name);
            else Set(name, value);
        }
    }

    public void Set(string name, string value) => CfInterop.HeadersSet(Handle, name, value);

    public void Append(string name, string value) => CfInterop.HeadersAppend(Handle, name, value);

    public void Delete(string name) => CfInterop.HeadersDelete(Handle, name);

    public bool Has(string name) => CfInterop.HeadersHas(Handle, name);

    public IReadOnlyList<KeyValuePair<string, string>> GetAll()
    {
        var json = CfInterop.HeadersEntriesJson(Handle);
        var pairs = JsonSerializer.Deserialize(json, SharpFlareJsonContext.Default.StringArrayArray) ?? [];
        var list = new List<KeyValuePair<string, string>>(pairs.Length);
        foreach (var pair in pairs)
        {
            if (pair.Length >= 2)
            {
                list.Add(new KeyValuePair<string, string>(pair[0], pair[1]));
            }
        }
        return list;
    }

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => GetAll().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
