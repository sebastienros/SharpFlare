#if !NETWASM
using System.Collections.Concurrent;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare.Testing;

/// <summary>
/// Intercepts outbound Cloudflare Workers <c>fetch()</c> calls (<see cref="CfFetch"/> and <see cref="CfFetchHttpMessageHandler"/>)
/// on desktop .NET using an <see cref="AsyncLocal{T}"/> scope so parallel unit tests remain isolated.
/// </summary>
/// <remarks>
/// Mirrors the global Cloudflare Workers Fetch API <c>fetch(request, init)</c> in desktop unit tests.
/// Calling any <see cref="CfFetch"/> method on desktop without an active interception scope throws <see cref="InvalidOperationException"/>.
/// Scopes may be nested; disposing an inner scope restores the previously registered handler.
/// </remarks>
public static class FakeCfFetch
{
    private static readonly AsyncLocal<Func<CfRequest, CfFetchInit?, Task<CfResponse>>?> CurrentHandler = new();

    internal static Func<CfRequest, CfFetchInit?, Task<CfResponse>>? ActiveHandler => CurrentHandler.Value;

    /// <summary>
    /// Installs an asynchronous handler to intercept <see cref="CfFetch"/> and <see cref="CfFetchHttpMessageHandler"/> calls
    /// within the current async execution flow, receiving both the <see cref="CfRequest"/> and any <see cref="CfFetchInit"/> options.
    /// </summary>
    /// <param name="handler">An asynchronous callback receiving the outbound <see cref="CfRequest"/> and optional <see cref="CfFetchInit"/> (including Cloudflare <c>cf</c> cache options) and returning a <see cref="CfResponse"/>.</param>
    /// <returns>An <see cref="IDisposable"/> scope that restores the previous handler when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
    public static IDisposable Intercept(Func<CfRequest, CfFetchInit?, Task<CfResponse>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var previous = CurrentHandler.Value;
        CurrentHandler.Value = handler;
        return new Scope(previous);
    }

    /// <summary>
    /// Installs an asynchronous handler to intercept <see cref="CfFetch"/> and <see cref="CfFetchHttpMessageHandler"/> calls
    /// within the current async execution flow.
    /// </summary>
    /// <param name="handler">An asynchronous callback receiving the outbound <see cref="CfRequest"/> and returning a <see cref="CfResponse"/>.</param>
    /// <returns>An <see cref="IDisposable"/> scope that restores the previous handler when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
    public static IDisposable Intercept(Func<CfRequest, Task<CfResponse>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Intercept((req, _) => handler(req));
    }

    /// <summary>
    /// Installs a synchronous handler to intercept <see cref="CfFetch"/> and <see cref="CfFetchHttpMessageHandler"/> calls
    /// within the current async execution flow.
    /// </summary>
    /// <param name="handler">A synchronous callback receiving the outbound <see cref="CfRequest"/> and returning a <see cref="CfResponse"/>.</param>
    /// <returns>An <see cref="IDisposable"/> scope that restores the previous handler when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
    public static IDisposable Intercept(Func<CfRequest, CfResponse> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Intercept((req, _) => Task.FromResult(handler(req)));
    }

    private sealed class Scope(Func<CfRequest, CfFetchInit?, Task<CfResponse>>? previous) : IDisposable
    {
        public void Dispose() => CurrentHandler.Value = previous;
    }
}

/// <summary>
/// In-memory test double for the Cloudflare Workers Cache API (<c>Cache</c> / <c>caches.default</c>), backing <see cref="CfCache"/>.
/// </summary>
/// <remarks>
/// Stores cloned responses in memory keyed by HTTP method and URL, supporting <c>cache.match()</c>, <c>cache.put()</c>,
/// and <c>cache.delete()</c> semantics (including <c>ignoreMethod</c>) in desktop .NET unit tests.
/// Call <see cref="UseAsDefault"/> to isolate <see cref="CfCache.Default"/> per test via <see cref="AsyncLocal{T}"/>.
/// </remarks>
public sealed class FakeCfCache
{
    private static readonly AsyncLocal<FakeCfCache?> CurrentDefault = new();
    private readonly ConcurrentDictionary<string, DesktopResponseState> _entries = new(StringComparer.Ordinal);

    internal static FakeCfCache? ActiveDefault => CurrentDefault.Value;

    /// <summary>
    /// Installs this <see cref="FakeCfCache"/> as the active <see cref="AsyncLocal{T}"/> default cache returned by
    /// <see cref="CfCache.Default"/> (<c>caches.default</c>) for the current async execution flow.
    /// </summary>
    /// <returns>An <see cref="IDisposable"/> scope that restores the previously active default cache when disposed.</returns>
    public IDisposable UseAsDefault()
    {
        var previous = CurrentDefault.Value;
        CurrentDefault.Value = this;
        return new Scope(previous);
    }

    internal DesktopResponseState? Match(string key)
        => _entries.TryGetValue(key, out var resp) ? resp.Clone() : null;

    internal void Put(string key, DesktopResponseState response)
        => _entries[key] = response.Clone();

    internal bool Delete(string key) => _entries.TryRemove(key, out _);

    /// <summary>
    /// Creates a <see cref="CfCache"/> runtime wrapper backed by this in-memory test cache.
    /// </summary>
    /// <returns>A <see cref="CfCache"/> instance backed by this <see cref="FakeCfCache"/>.</returns>
    public CfCache Build() => new(new DesktopJsHandle(this));

    private sealed class Scope(FakeCfCache? previous) : IDisposable
    {
        public void Dispose() => CurrentDefault.Value = previous;
    }
}
#endif
