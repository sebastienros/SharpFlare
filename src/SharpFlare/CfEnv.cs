using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Bindings;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps the Cloudflare Workers <c>env</c> object, providing typed access to all configured
/// environment bindings: plain-text variables, encrypted secrets, Workers KV namespaces, R2 buckets,
/// D1 databases, Queues producers, Durable Objects namespaces, Service Bindings, Static Assets,
/// Workers AI, Vectorize indexes, Hyperdrive accelerators, and raw JavaScript bindings.
/// </summary>
/// <remarks>
/// Bindings allow a Worker to interact with resources on the Cloudflare Developer Platform without
/// exposing underlying credentials to application code. Because Cloudflare may reuse existing isolates
/// when only bindings change between deployments, avoid caching values or clients derived from
/// <see cref="CfEnv"/> in static or global state across requests.
/// </remarks>
public sealed class CfEnv : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>env</c> object handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new instance of the <see cref="CfEnv"/> class wrapping the specified JavaScript <c>env</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the Worker's <c>env</c> bindings object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfEnv(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>env</c> object handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new instance of the <see cref="CfEnv"/> class wrapping the specified JavaScript <c>env</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the Worker's <c>env</c> bindings object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public CfEnv(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfEnv(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Determines whether a binding, environment variable, or secret with the specified name exists in <c>env</c>.
    /// </summary>
    /// <param name="name">The binding, variable, or secret name as configured in Wrangler.</param>
    /// <returns><see langword="true"/> if <paramref name="name"/> is present on <c>env</c>; otherwise, <see langword="false"/>.</returns>
    public bool HasBinding(string name) => CfInterop.EnvHasBinding(NativeHandle, name);

    /// <summary>
    /// Lists all binding, variable, and secret names present on the Cloudflare <c>env</c> object.
    /// </summary>
    /// <returns>An array containing all property names exposed on <c>env</c>.</returns>
    public string[] GetBindingNames() => CfInterop.EnvListBindings(NativeHandle);

    /// <summary>
    /// Gets a required plain-text environment variable configured in <c>wrangler.jsonc</c> or <c>wrangler.toml</c>.
    /// </summary>
    /// <param name="name">The environment variable name.</param>
    /// <returns>The environment variable value.</returns>
    /// <exception cref="SharpFlareException">Thrown when the variable is not configured in <c>env</c>.</exception>
    public string GetVar(string name)
        => TryGetVar(name) ?? throw new SharpFlareException($"Environment variable '{name}' is not configured.");

    /// <summary>
    /// Gets a plain-text environment variable configured in <c>wrangler.jsonc</c> or <c>wrangler.toml</c>,
    /// or <see langword="null"/> if it is not configured.
    /// </summary>
    /// <param name="name">The environment variable name.</param>
    /// <returns>The environment variable value, or <see langword="null"/> if not found.</returns>
    public string? TryGetVar(string name) => CfInterop.EnvGetString(NativeHandle, name);

    /// <summary>
    /// Gets a required encrypted secret configured via <c>wrangler secret put</c>, the Cloudflare dashboard,
    /// or a local <c>.dev.vars</c> file.
    /// </summary>
    /// <param name="name">The secret binding name.</param>
    /// <returns>The secret value.</returns>
    /// <exception cref="SharpFlareException">Thrown when the secret is not configured in <c>env</c>.</exception>
    public string GetSecret(string name)
        => TryGetSecret(name) ?? throw new SharpFlareException($"Secret '{name}' is not configured.");

    /// <summary>
    /// Gets an encrypted secret configured via <c>wrangler secret put</c> or <c>.dev.vars</c>,
    /// or <see langword="null"/> if it is not configured.
    /// </summary>
    /// <param name="name">The secret binding name.</param>
    /// <returns>The secret value, or <see langword="null"/> if not found.</returns>
    public string? TryGetSecret(string name) => CfInterop.EnvGetString(NativeHandle, name);

    /// <summary>
    /// Returns the raw JavaScript <see cref="JSObject"/> for any binding on <c>env</c>, serving as an escape hatch
    /// for custom, beta, or unwrapped Cloudflare bindings.
    /// </summary>
    /// <param name="name">The binding name on <c>env</c>.</param>
    /// <returns>The raw <see cref="JSObject"/> handle, or <see langword="null"/> if the binding does not exist.</returns>
    /// <exception cref="PlatformNotSupportedException">
    /// Thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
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

    /// <summary>
    /// Gets a Cloudflare Workers KV namespace binding.
    /// </summary>
    /// <param name="bindingName">The KV namespace binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfKvNamespace"/> wrapping the bound KV namespace.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfKvNamespace GetKv(string bindingName) => new(GetRequiredBinding(bindingName, "KV"));

    /// <summary>
    /// Gets a Cloudflare R2 object storage bucket binding.
    /// </summary>
    /// <param name="bindingName">The R2 bucket binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfR2Bucket"/> wrapping the bound R2 bucket.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfR2Bucket GetBucket(string bindingName) => new(GetRequiredBinding(bindingName, "R2 bucket"));

    /// <summary>
    /// Gets a Cloudflare D1 serverless SQLite database binding.
    /// </summary>
    /// <param name="bindingName">The D1 database binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfD1Database"/> wrapping the bound D1 database.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfD1Database GetD1(string bindingName) => new(GetRequiredBinding(bindingName, "D1 database"));

    /// <summary>
    /// Gets a Cloudflare Queues producer binding for publishing messages to a queue.
    /// </summary>
    /// <param name="bindingName">The Queue producer binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfQueue"/> wrapping the bound Queue producer.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfQueue GetQueue(string bindingName) => new(GetRequiredBinding(bindingName, "Queue"));

    /// <summary>
    /// Gets a Service Binding fetcher used to invoke another Cloudflare Worker directly over Cloudflare's internal network.
    /// </summary>
    /// <param name="bindingName">The Service Binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfServiceFetcher"/> wrapping the bound Worker service.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfServiceFetcher GetService(string bindingName) => new(GetRequiredBinding(bindingName, "Service"));

    /// <summary>
    /// Gets a Static Assets fetcher binding for serving deployed static assets from the Worker.
    /// </summary>
    /// <param name="bindingName">The Static Assets binding name configured in Wrangler. Defaults to <c>"ASSETS"</c>.</param>
    /// <returns>A <see cref="CfServiceFetcher"/> wrapping the bound Static Assets fetcher.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfServiceFetcher GetAssets(string bindingName = "ASSETS") => new(GetRequiredBinding(bindingName, "Assets"));

    /// <summary>
    /// Gets a Cloudflare Durable Object namespace binding.
    /// </summary>
    /// <param name="bindingName">The Durable Object namespace binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfDurableObjectNamespace"/> wrapping the bound Durable Object namespace.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfDurableObjectNamespace GetDurableObject(string bindingName) => new(GetRequiredBinding(bindingName, "Durable Object"));

    /// <summary>
    /// Gets a Cloudflare Workers AI binding for running serverless machine learning models.
    /// </summary>
    /// <param name="bindingName">The Workers AI binding name configured in Wrangler. Defaults to <c>"AI"</c>.</param>
    /// <returns>A <see cref="CfAi"/> wrapping the bound Workers AI service.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfAi GetAi(string bindingName = "AI") => new(GetRequiredBinding(bindingName, "Workers AI"));

    /// <summary>
    /// Gets a Cloudflare Vectorize vector database index binding.
    /// </summary>
    /// <param name="bindingName">The Vectorize index binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfVectorizeIndex"/> wrapping the bound Vectorize index.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfVectorizeIndex GetVectorize(string bindingName) => new(GetRequiredBinding(bindingName, "Vectorize"));

    /// <summary>
    /// Gets a Cloudflare Hyperdrive database connection accelerator binding.
    /// </summary>
    /// <param name="bindingName">The Hyperdrive binding name configured in Wrangler.</param>
    /// <returns>A <see cref="CfHyperdrive"/> wrapping the bound Hyperdrive configuration.</returns>
    /// <exception cref="SharpFlareException">Thrown when <paramref name="bindingName"/> is not configured in <c>env</c>.</exception>
    public CfHyperdrive GetHyperdrive(string bindingName) => new(GetRequiredBinding(bindingName, "Hyperdrive"));

    /// <summary>
    /// Releases the underlying host handle associated with this <see cref="CfEnv"/> instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
