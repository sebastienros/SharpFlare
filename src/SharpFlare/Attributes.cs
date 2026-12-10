namespace SharpFlare;

/// <summary>
/// Marks a <see cref="WorkerEntrypoint"/> subclass as the Cloudflare Worker entry point.
/// </summary>
/// <remarks>
/// The SharpFlare source generator emits the JavaScript/WebAssembly host export bridges (such as
/// NetWasm <c>[JSExport]</c> or NativeAOT WASI <c>[UnmanagedCallersOnly]</c> entry points) for the
/// annotated class at compile time.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class WorkerAttribute : Attribute
{
    /// <summary>
    /// Gets or sets an optional <see cref="System.Text.Json.Serialization.JsonSerializerContext"/> type
    /// to automatically register with <see cref="CfJson"/> at isolate startup.
    /// </summary>
    /// <remarks>
    /// When configured, AOT-safe JSON helpers such as <c>JsonAsync&lt;T&gt;()</c> and
    /// <c>CfResponse.Json&lt;T&gt;(value)</c> can resolve <see cref="System.Text.Json.Serialization.Metadata.JsonTypeInfo{T}"/>
    /// without passing it explicitly at every call site.
    /// </remarks>
    public Type? JsonContext { get; set; }
}

/// <summary>
/// Marks a <see cref="DurableObjectBase"/> subclass as a Cloudflare Durable Object class.
/// </summary>
/// <remarks>
/// The SharpFlare source generator emits the corresponding JavaScript Durable Object export and
/// binding glue matching the <c>class_name</c> configured in <c>wrangler.jsonc</c> or <c>wrangler.toml</c>.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class DurableObjectAttribute : Attribute
{
    /// <summary>
    /// Gets the optional exported JavaScript class name (matching <c>class_name</c> in
    /// <c>wrangler.jsonc</c> or <c>wrangler.toml</c>).
    /// </summary>
    /// <value>
    /// The custom JavaScript export name, or <see langword="null"/> to default to the C# class name.
    /// </value>
    public string? ExportName { get; }

    /// <summary>
    /// Gets or sets an optional <see cref="System.Text.Json.Serialization.JsonSerializerContext"/> type
    /// to automatically register with <see cref="CfJson"/> at isolate startup.
    /// </summary>
    public Type? JsonContext { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="DurableObjectAttribute"/> class.
    /// </summary>
    /// <param name="exportName">
    /// Optional exported JavaScript class name (matching <c>class_name</c> in Wrangler configuration).
    /// When <see langword="null"/>, the C# class name is used.
    /// </param>
    public DurableObjectAttribute(string? exportName = null)
    {
        ExportName = exportName;
    }
}
