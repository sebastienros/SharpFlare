using System.Collections;
using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Workers <c>Headers</c> object.
/// </summary>
public sealed class CfHeaders : IEnumerable<KeyValuePair<string, string>>, IDisposable
{
    private bool _disposed;

#if NETWASM
    internal JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfHeaders()
    {
        Handle = CfInterop.HeadersCreate();
    }

    internal CfHeaders(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    internal JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfHeaders()
    {
        NativeHandle = CfInterop.HeadersCreate();
    }

    internal CfHeaders(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public string? Get(string name) => CfInterop.HeadersGet(NativeHandle, name);

    public string? this[string name]
    {
        get => Get(name);
        set
        {
            if (value is null) Delete(name);
            else Set(name, value);
        }
    }

    public void Set(string name, string value) => CfInterop.HeadersSet(NativeHandle, name, value);

    public void Append(string name, string value) => CfInterop.HeadersAppend(NativeHandle, name, value);

    public void Delete(string name) => CfInterop.HeadersDelete(NativeHandle, name);

    public bool Has(string name) => CfInterop.HeadersHas(NativeHandle, name);

    /// <summary>
    /// Returns all <c>Set-Cookie</c> header values individually (equivalent to Fetch <c>headers.getSetCookie()</c>).
    /// </summary>
    public IReadOnlyList<string> GetSetCookie() => CfInterop.HeadersGetSetCookie(NativeHandle);

    public IReadOnlyList<KeyValuePair<string, string>> GetAll()
    {
        var json = CfInterop.HeadersEntriesJson(NativeHandle);
        return SharpFlareJson.ReadStringPairs(json);
    }

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => GetAll().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
