namespace SharpFlare;

/// <summary>
/// Marks a <see cref="WorkerEntrypoint"/> subclass as the Cloudflare Worker entry point.
/// The SharpFlare source generator emits NetWasm <c>[JSExport]</c> bridges for it at compile time.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class WorkerAttribute : Attribute
{
}

/// <summary>
/// Marks a <see cref="DurableObjectBase"/> subclass as a Cloudflare Durable Object class.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class DurableObjectAttribute : Attribute
{
    /// <summary>
    /// Optional exported JavaScript class name (matches <c>class_name</c> in <c>wrangler.jsonc</c>).
    /// Defaults to the C# class name.
    /// </summary>
    public string? ExportName { get; }

    public DurableObjectAttribute(string? exportName = null)
    {
        ExportName = exportName;
    }
}
