using System.Text.Json.Serialization.Metadata;

namespace SharpFlare;

/// <summary>
/// Central AOT-safe registry for source-generated <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>
/// resolvers, allowing SharpFlare JSON methods to omit explicit <see cref="JsonTypeInfo{T}"/> parameters
/// once registered via <see cref="Configure"/>, <see cref="AddResolver"/>, <see cref="WorkerAttribute.JsonContext"/>,
/// or <see cref="DurableObjectAttribute.JsonContext"/>.
/// </summary>
public static class CfJson
{
    private static readonly Lock Sync = new();
    private static readonly List<IJsonTypeInfoResolver> Resolvers = [];
    private static IJsonTypeInfoResolver? _combined;

    /// <summary>
    /// Replaces all currently registered JSON type info resolvers with <paramref name="resolver"/>.
    /// </summary>
    /// <param name="resolver">The <see cref="IJsonTypeInfoResolver"/> (typically a generated <c>JsonSerializerContext.Default</c>) to set as the sole active resolver.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="resolver"/> is <see langword="null"/>.</exception>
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
    /// Appends a JSON type info resolver to the active resolver chain if it is not already registered.
    /// </summary>
    /// <param name="resolver">The <see cref="IJsonTypeInfoResolver"/> to add to the combined resolver chain.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="resolver"/> is <see langword="null"/>.</exception>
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
    /// Clears all registered JSON type info resolvers.
    /// </summary>
    /// <remarks>
    /// Primarily useful for isolating state between unit tests.
    /// </remarks>
    public static void Reset()
    {
        lock (Sync)
        {
            Resolvers.Clear();
            _combined = null;
        }
    }

    /// <summary>
    /// Looks up the AOT-safe <see cref="JsonTypeInfo{T}"/> for <typeparamref name="T"/> from the registered resolvers.
    /// </summary>
    /// <typeparam name="T">The CLR type whose JSON serialization metadata is requested.</typeparam>
    /// <returns>The resolved <see cref="JsonTypeInfo{T}"/> for <typeparamref name="T"/>.</returns>
    /// <exception cref="SharpFlareException">
    /// Thrown when no resolver has been registered, or when <typeparamref name="T"/> is not registered in any configured resolver.
    /// </exception>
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
