using System.Collections;
using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Workers <c>Headers</c> object representing HTTP request or response headers.
/// </summary>
/// <remarks>
/// Header names are case-insensitive. When a header name has multiple values, <see cref="Get"/> returns them concatenated
/// as a single comma-delimited string, except for <c>Set-Cookie</c> headers which RFC 6265 prohibits folding and must be
/// retrieved individually with <see cref="GetSetCookie"/>.
/// </remarks>
public sealed class CfHeaders : IEnumerable<KeyValuePair<string, string>>, IDisposable
{
    private bool _disposed;

#if NETWASM
    internal JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new, empty <see cref="CfHeaders"/> collection.
    /// </summary>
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

    /// <summary>
    /// Initializes a new, empty <see cref="CfHeaders"/> collection.
    /// </summary>
    public CfHeaders()
    {
        NativeHandle = CfInterop.HeadersCreate();
    }

    internal CfHeaders(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Returns the value of the specified header, or <see langword="null"/> if the header is not present,
    /// equivalent to <c>headers.get(name)</c>.
    /// </summary>
    /// <param name="name">The case-insensitive HTTP header name.</param>
    /// <returns>
    /// The header value (with multiple values concatenated as a single comma-delimited string),
    /// or <see langword="null"/> if the header does not exist.
    /// </returns>
    public string? Get(string name) => CfInterop.HeadersGet(NativeHandle, name);

    /// <summary>
    /// Gets or sets the value of the specified HTTP header.
    /// </summary>
    /// <param name="name">The case-insensitive HTTP header name.</param>
    /// <value>
    /// The header value if present, or <see langword="null"/> if absent. Assigning <see langword="null"/> deletes the header
    /// via <see cref="Delete"/>; assigning a non-null string replaces any existing value via <see cref="Set"/>.
    /// </value>
    public string? this[string name]
    {
        get => Get(name);
        set
        {
            if (value is null) Delete(name);
            else Set(name, value);
        }
    }

    /// <summary>
    /// Sets a new value for an existing header or adds the header if it does not already exist,
    /// equivalent to <c>headers.set(name, value)</c>.
    /// </summary>
    /// <param name="name">The HTTP header name.</param>
    /// <param name="value">The header value to set.</param>
    public void Set(string name, string value) => CfInterop.HeadersSet(NativeHandle, name, value);

    /// <summary>
    /// Appends a new value onto an existing header or adds the header if it does not already exist,
    /// equivalent to <c>headers.append(name, value)</c>.
    /// </summary>
    /// <param name="name">The HTTP header name.</param>
    /// <param name="value">The header value to append.</param>
    /// <remarks>
    /// For <c>Set-Cookie</c> headers, appending creates an additional separate <c>Set-Cookie</c> header rather than
    /// comma-folding values, in compliance with RFC 6265.
    /// </remarks>
    public void Append(string name, string value) => CfInterop.HeadersAppend(NativeHandle, name, value);

    /// <summary>
    /// Deletes a header from this collection, equivalent to <c>headers.delete(name)</c>.
    /// </summary>
    /// <param name="name">The case-insensitive HTTP header name to remove.</param>
    public void Delete(string name) => CfInterop.HeadersDelete(NativeHandle, name);

    /// <summary>
    /// Determines whether this collection contains a header with the specified name, equivalent to <c>headers.has(name)</c>.
    /// </summary>
    /// <param name="name">The case-insensitive HTTP header name to check.</param>
    /// <returns><see langword="true"/> if the header exists; otherwise, <see langword="false"/>.</returns>
    public bool Has(string name) => CfInterop.HeadersHas(NativeHandle, name);

    /// <summary>
    /// Returns all <c>Set-Cookie</c> header values individually without comma-folding, equivalent to Fetch <c>headers.getSetCookie()</c>
    /// and Cloudflare Workers <c>headers.getAll("Set-Cookie")</c>.
    /// </summary>
    /// <returns>A read-only list of individual <c>Set-Cookie</c> header values.</returns>
    public IReadOnlyList<string> GetSetCookie() => CfInterop.HeadersGetSetCookie(NativeHandle);

    /// <summary>
    /// Returns all header name/value pairs in this collection, equivalent to iterating <c>headers.entries()</c>.
    /// </summary>
    /// <returns>A read-only list of header key-value pairs.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> GetAll()
    {
        var json = CfInterop.HeadersEntriesJson(NativeHandle);
        return SharpFlareJson.ReadStringPairs(json);
    }

    /// <summary>
    /// Returns an enumerator that iterates through all header name/value pairs in this collection.
    /// </summary>
    /// <returns>An enumerator over the header entries.</returns>
    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => GetAll().GetEnumerator();

    /// <summary>
    /// Returns a non-generic enumerator that iterates through all header name/value pairs in this collection.
    /// </summary>
    /// <returns>A non-generic enumerator over the header entries.</returns>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Releases the underlying JavaScript <c>Headers</c> handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
