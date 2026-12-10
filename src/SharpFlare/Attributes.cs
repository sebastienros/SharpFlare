namespace SharpFlare;

/// <summary>
/// Marks a <see cref="WorkerEntrypoint"/> subclass as the Cloudflare Worker entry point.
/// The SharpFlare source generator emits NetWasm <c>[JSExport]</c> bridges for it at compile time.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class WorkerAttribute : Attribute
{
    /// <summary>
    /// Optional <see cref="System.Text.Json.Serialization.JsonSerializerContext"/> type to auto-register
    /// with <see cref="CfJson"/> at isolate startup, enabling <c>JsonAsync&lt;T&gt;()</c> and
    /// <c>CfResponse.Json&lt;T&gt;(value)</c> without passing <c>JsonTypeInfo&lt;T&gt;</c> at every call site.
    /// </summary>
    public Type? JsonContext { get; set; }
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

    /// <summary>
    /// Optional <see cref="System.Text.Json.Serialization.JsonSerializerContext"/> type to auto-register
    /// with <see cref="CfJson"/> at isolate startup.
    /// </summary>
    public Type? JsonContext { get; set; }

    public DurableObjectAttribute(string? exportName = null)
    {
        ExportName = exportName;
    }
}
