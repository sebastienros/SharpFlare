#if !NETWASM
using System.Collections.Concurrent;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare.Testing;

/// <summary>
/// Intercepts <see cref="CfFetch"/> and <see cref="CfFetchHttpMessageHandler"/> calls on desktop .NET
/// using an <see cref="AsyncLocal{T}"/> handler so parallel unit tests remain isolated.
/// </summary>
public static class FakeCfFetch
{
    private static readonly AsyncLocal<Func<CfRequest, CfFetchInit?, Task<CfResponse>>?> CurrentHandler = new();

    internal static Func<CfRequest, CfFetchInit?, Task<CfResponse>>? ActiveHandler => CurrentHandler.Value;

    public static IDisposable Intercept(Func<CfRequest, CfFetchInit?, Task<CfResponse>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var previous = CurrentHandler.Value;
        CurrentHandler.Value = handler;
        return new Scope(previous);
    }

    public static IDisposable Intercept(Func<CfRequest, Task<CfResponse>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Intercept((req, _) => handler(req));
    }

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
/// In-memory test double for Cloudflare Workers Cache API (<see cref="CfCache"/>).
/// </summary>
public sealed class FakeCfCache
{
    private static readonly AsyncLocal<FakeCfCache?> CurrentDefault = new();
    private readonly ConcurrentDictionary<string, DesktopResponseState> _entries = new(StringComparer.Ordinal);

    internal static FakeCfCache? ActiveDefault => CurrentDefault.Value;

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

    public CfCache Build() => new(new DesktopJsHandle(this));

    private sealed class Scope(FakeCfCache? previous) : IDisposable
    {
        public void Dispose() => CurrentDefault.Value = previous;
    }
}
#endif
