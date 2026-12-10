using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Bindings;

namespace SharpFlare.Internal;

/// <summary>
/// Manages active C# <see cref="DurableObjectBase"/> instances within the WebAssembly isolate,
/// mapping integer handles returned to the JavaScript host to live managed instances.
/// </summary>
/// <remarks>
/// Called by SharpFlare source-generated host export bridges (such as NetWasm <c>[JSExport]</c> and
/// NativeAOT WASI entry points).
/// </remarks>
public static class DurableObjectRegistry
{
    private static readonly Dictionary<int, DurableObjectBase> Instances = new();
    private static int _nextId = 1;

    /// <summary>
    /// Initializes and registers a newly constructed <see cref="DurableObjectBase"/> instance with
    /// the specified JavaScript <c>DurableObjectState</c> and <c>env</c> handles.
    /// </summary>
    /// <param name="instance">The managed <see cref="DurableObjectBase"/> instance to register.</param>
    /// <param name="state">The JavaScript <see cref="JSObject"/> handle representing <c>DurableObjectState</c>.</param>
    /// <param name="env">The JavaScript <see cref="JSObject"/> handle representing the Worker <c>env</c> bindings.</param>
    /// <returns>A unique positive integer identifier assigned to the registered Durable Object instance.</returns>
    public static int Register(DurableObjectBase instance, JSObject state, JSObject env)
        => RegisterInternal(instance, new CfDurableObjectState(state), new CfEnv(env));

    internal static int RegisterInternal(DurableObjectBase instance, CfDurableObjectState state, CfEnv env)
    {
        instance.Initialize(state, env);
        var id = _nextId++;
        Instances[id] = instance;
        return id;
    }

    /// <summary>
    /// Retrieves a registered <see cref="DurableObjectBase"/> instance by its registry identifier.
    /// </summary>
    /// <param name="id">The integer identifier previously returned by <see cref="Register"/>.</param>
    /// <returns>The active <see cref="DurableObjectBase"/> instance associated with <paramref name="id"/>.</returns>
    /// <exception cref="SharpFlareException">Thrown when no active instance is registered for <paramref name="id"/>.</exception>
    public static DurableObjectBase Get(int id)
        => Instances.TryGetValue(id, out var instance)
            ? instance
            : throw new SharpFlareException($"Durable Object instance '{id}' was not found.");

    /// <summary>
    /// Removes the <see cref="DurableObjectBase"/> instance identified by <paramref name="id"/> from the
    /// registry and disposes it if found.
    /// </summary>
    /// <param name="id">The integer identifier of the Durable Object instance to release.</param>
    public static void Release(int id)
    {
        if (Instances.Remove(id, out var instance))
        {
            instance.Dispose();
        }
    }
}
