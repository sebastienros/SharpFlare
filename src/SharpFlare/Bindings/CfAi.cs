using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps Cloudflare Workers AI (<c>Ai</c>) binding for running serverless ML inference at the edge.
/// </summary>
public sealed class CfAi
{
    public JSObject Handle { get; }

    internal CfAi(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public Task<string> RunJsonAsync(string model, string inputJson)
        => CfInterop.AiRunJsonAsync(Handle, model, inputJson);

    public async Task<TOutput?> RunAsync<TInput, TOutput>(
        string model,
        TInput input,
        JsonTypeInfo<TInput> inputTypeInfo,
        JsonTypeInfo<TOutput> outputTypeInfo)
    {
        var inputJson = JsonSerializer.Serialize(input, inputTypeInfo);
        var outputJson = await RunJsonAsync(model, inputJson);
        return JsonSerializer.Deserialize(outputJson, outputTypeInfo);
    }

    public Task<byte[]> RunBytesAsync(string model, string inputJson)
        => CfInterop.AiRunBytesAsync(Handle, model, inputJson);
}
