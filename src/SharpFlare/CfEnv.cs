using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Provides typed access to all Cloudflare Worker environment bindings:
/// plain-text Vars, Secrets, Workers KV, R2 Buckets, D1 Databases, Queues,
/// Durable Objects, Service Bindings, Static Assets, Workers AI, Vectorize, Hyperdrive, and raw JS bindings.
/// </summary>
public sealed class CfEnv : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfEnv(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfEnv(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfEnv(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Returns true if a binding, variable, or secret with the given name exists in <c>env</c>.
    /// </summary>
    public bool HasBinding(string name) => CfInterop.EnvHasBinding(NativeHandle, name);

    /// <summary>
    /// Lists all binding names present on the Cloudflare <c>env</c> object.
    /// </summary>
    public string[] GetBindingNames() => CfInterop.EnvListBindings(NativeHandle);

    /// <summary>
    /// Gets a plain-text environment variable configured in <c>wrangler.jsonc</c> / <c>wrangler.toml</c>.
    /// Throws <see cref="SharpFlareException"/> if missing.
    /// </summary>
    public string GetVar(string name)
        => TryGetVar(name) ?? throw new SharpFlareException($"Environment variable '{name}' is not configured.");

    /// <summary>
    /// Gets a plain-text environment variable, or <c>null</c> if not configured.
    /// </summary>
    public string? TryGetVar(string name) => CfInterop.EnvGetString(NativeHandle, name);

    /// <summary>
    /// Gets an encrypted secret configured via <c>wrangler secret put</c> or <c>.dev.vars</c>.
    /// Throws <see cref="SharpFlareException"/> if missing.
    /// </summary>
    public string GetSecret(string name)
        => TryGetSecret(name) ?? throw new SharpFlareException($"Secret '{name}' is not configured.");

    /// <summary>
    /// Gets an encrypted secret, or <c>null</c> if not configured.
    /// </summary>
    public string? TryGetSecret(string name) => CfInterop.EnvGetString(NativeHandle, name);

    /// <summary>
    /// Returns the raw <see cref="JSObject"/> for any binding (useful as an escape hatch for custom or preview Cloudflare bindings).
    /// </summary>
    public JSObject? GetRawBinding(string name)
    {
#if NETWASM
        return CfInterop.EnvGetBinding(NativeHandle, name);
#else
        throw new PlatformNotSupportedException("GetRawBinding returning JSObject is only available inside the Cloudflare Workers WebAssembly runtime.");
#endif
    }

    private HostHandle GetRequiredBinding(string name, string kind)
        => CfInterop.EnvGetBinding(NativeHandle, name)
            ?? throw new SharpFlareException($"Cloudflare {kind} binding '{name}' is not configured in env.");

    /// <summary>Gets a Workers KV namespace binding.</summary>
    public CfKvNamespace GetKv(string bindingName) => new(GetRequiredBinding(bindingName, "KV"));

    /// <summary>Gets an R2 object storage bucket binding.</summary>
    public CfR2Bucket GetBucket(string bindingName) => new(GetRequiredBinding(bindingName, "R2 bucket"));

    /// <summary>Gets a D1 SQLite database binding.</summary>
    public CfD1Database GetD1(string bindingName) => new(GetRequiredBinding(bindingName, "D1 database"));

    /// <summary>Gets a Cloudflare Queues producer binding.</summary>
    public CfQueue GetQueue(string bindingName) => new(GetRequiredBinding(bindingName, "Queue"));

    /// <summary>Gets a Service Binding fetcher to call another Worker directly.</summary>
    public CfServiceFetcher GetService(string bindingName) => new(GetRequiredBinding(bindingName, "Service"));

    /// <summary>Gets a Static Assets fetcher binding (defaults to <c>"ASSETS"</c>).</summary>
    public CfServiceFetcher GetAssets(string bindingName = "ASSETS") => new(GetRequiredBinding(bindingName, "Assets"));

    /// <summary>Gets a Durable Object namespace binding.</summary>
    public CfDurableObjectNamespace GetDurableObject(string bindingName) => new(GetRequiredBinding(bindingName, "Durable Object"));

    /// <summary>Gets a Workers AI binding (defaults to <c>"AI"</c>).</summary>
    public CfAi GetAi(string bindingName = "AI") => new(GetRequiredBinding(bindingName, "Workers AI"));

    /// <summary>Gets a Vectorize index binding.</summary>
    public CfVectorizeIndex GetVectorize(string bindingName) => new(GetRequiredBinding(bindingName, "Vectorize"));

    /// <summary>Gets a Hyperdrive database connection accelerator binding.</summary>
    public CfHyperdrive GetHyperdrive(string bindingName) => new(GetRequiredBinding(bindingName, "Hyperdrive"));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
