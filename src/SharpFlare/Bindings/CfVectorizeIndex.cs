using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

public sealed class CfVectorizeQueryOptions
{
    public int? TopK { get; set; }
    public string? Namespace { get; set; }
    public bool? ReturnValues { get; set; }
    public string? ReturnMetadata { get; set; }
}

/// <summary>
/// Wraps a Cloudflare Vectorize index binding (<c>VectorizeIndex</c>) for semantic/vector similarity search.
/// </summary>
public sealed class CfVectorizeIndex
{
    public JSObject Handle { get; }

    internal CfVectorizeIndex(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public Task<string> QueryJsonAsync(double[] vector, CfVectorizeQueryOptions? options = null)
    {
        string? optionsJson = null;
        if (options is not null && (options.TopK.HasValue || options.Namespace is not null || options.ReturnValues.HasValue || options.ReturnMetadata is not null))
        {
            optionsJson = SharpFlareJson.WriteObject(w =>
            {
                if (options.TopK.HasValue) w.WriteNumber("topK"u8, options.TopK.Value);
                if (options.Namespace is not null) w.WriteString("namespace"u8, options.Namespace);
                if (options.ReturnValues.HasValue) w.WriteBoolean("returnValues"u8, options.ReturnValues.Value);
                if (options.ReturnMetadata is not null) w.WriteString("returnMetadata"u8, options.ReturnMetadata);
            });
        }
        return CfInterop.VectorizeQueryJsonAsync(Handle, vector, optionsJson);
    }

    public Task<string> InsertJsonAsync(string vectorsJson) => CfInterop.VectorizeInsertJsonAsync(Handle, vectorsJson);

    public Task<string> UpsertJsonAsync(string vectorsJson) => CfInterop.VectorizeUpsertJsonAsync(Handle, vectorsJson);

    public Task<string> GetByIdsJsonAsync(params string[] ids) => CfInterop.VectorizeGetByIdsJsonAsync(Handle, ids);

    public Task<string> DeleteByIdsJsonAsync(params string[] ids) => CfInterop.VectorizeDeleteByIdsJsonAsync(Handle, ids);
}
