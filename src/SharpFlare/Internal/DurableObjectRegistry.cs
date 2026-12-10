using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Bindings;

namespace SharpFlare.Internal;

/// <summary>
/// Manages active C# <see cref="DurableObjectBase"/> instances within the NetWasm isolate.
/// Called by source-generated <c>[JSExport]</c> bridges.
/// </summary>
public static class DurableObjectRegistry
{
    private static readonly Dictionary<int, DurableObjectBase> Instances = new();
    private static int _nextId = 1;

    public static int Register(DurableObjectBase instance, JSObject state, JSObject env)
        => RegisterInternal(instance, new CfDurableObjectState(state), new CfEnv(env));

    internal static int RegisterInternal(DurableObjectBase instance, CfDurableObjectState state, CfEnv env)
    {
        instance.Initialize(state, env);
        var id = _nextId++;
        Instances[id] = instance;
        return id;
    }

    public static DurableObjectBase Get(int id)
        => Instances.TryGetValue(id, out var instance)
            ? instance
            : throw new SharpFlareException($"Durable Object instance '{id}' was not found.");

    public static void Release(int id)
    {
        if (Instances.Remove(id, out var instance))
        {
            instance.Dispose();
        }
    }
}
