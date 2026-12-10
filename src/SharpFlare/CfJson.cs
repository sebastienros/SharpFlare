using System.Text.Json.Serialization.Metadata;

namespace SharpFlare;

/// <summary>
/// Central AOT-safe registry for source-generated <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>
/// resolvers, allowing SharpFlare JSON methods to omit explicit <see cref="JsonTypeInfo{T}"/> parameters
/// once registered via <see cref="Configure"/>, <see cref="AddResolver"/>, or <see cref="WorkerAttribute.JsonContext"/>.
/// </summary>
public static class CfJson
{
    private static readonly Lock Sync = new();
    private static readonly List<IJsonTypeInfoResolver> Resolvers = [];
    private static IJsonTypeInfoResolver? _combined;

    /// <summary>
    /// Replaces all registered JSON type info resolvers with <paramref name="resolver"/>.
    /// </summary>
    public static void Configure(IJsonTypeInfoResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        lock (Sync)
        {
            Resolvers.Clear();
            Resolvers.Add(resolver);
            _combined = resolver;
        }
    }

    /// <summary>
    /// Adds a JSON type info resolver to the active resolver chain if not already registered.
    /// </summary>
    public static void AddResolver(IJsonTypeInfoResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        lock (Sync)
        {
            if (Resolvers.Contains(resolver))
            {
                return;
            }
            Resolvers.Add(resolver);
            _combined = Resolvers.Count == 1
                ? Resolvers[0]
                : JsonTypeInfoResolver.Combine([.. Resolvers]);
        }
    }

    /// <summary>
    /// Clears all registered resolvers (primarily useful in unit tests).
    /// </summary>
    public static void Reset()
    {
        lock (Sync)
        {
            Resolvers.Clear();
            _combined = null;
        }
    }

    /// <summary>
    /// Looks up the <see cref="JsonTypeInfo{T}"/> for <typeparamref name="T"/> from registered resolvers.
    /// </summary>
    public static JsonTypeInfo<T> GetRequiredTypeInfo<T>()
    {
        IJsonTypeInfoResolver? resolver;
        lock (Sync)
        {
            resolver = _combined;
        }

        if (resolver is null)
        {
            throw new SharpFlareException(
                $"No AOT JsonSerializerContext resolver is configured for '{typeof(T).Name}'. " +
                "Pass a JsonTypeInfo<T> explicitly, decorate your [Worker(JsonContext = typeof(AppJsonContext))], " +
                "or call CfJson.Configure(AppJsonContext.Default).");
        }

        var options = new System.Text.Json.JsonSerializerOptions { TypeInfoResolver = resolver };
        if (options.TryGetTypeInfo(typeof(T), out var info) && info is JsonTypeInfo<T> typed)
        {
            return typed;
        }

        throw new SharpFlareException(
            $"Type '{typeof(T).Name}' is not registered in the configured JsonSerializerContext. " +
            $"Add [JsonSerializable(typeof({typeof(T).Name}))] to your JsonSerializerContext.");
    }
}
