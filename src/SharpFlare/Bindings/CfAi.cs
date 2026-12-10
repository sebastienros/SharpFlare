using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps Cloudflare Workers AI (<c>Ai</c>) binding for running serverless ML inference at the edge.
/// </summary>
public sealed class CfAi : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfAi(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfAi(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public Task<string> RunJsonAsync(string model, string inputJson)
        => CfInterop.AiRunJsonAsync(NativeHandle, model, inputJson);

    public async Task<TOutput?> RunAsync<TInput, TOutput>(
        string model,
        TInput input,
        JsonTypeInfo<TInput> inputTypeInfo,
        JsonTypeInfo<TOutput> outputTypeInfo)
    {
        var inputJson = JsonSerializer.Serialize(input, inputTypeInfo);
        var outputJson = await RunJsonAsync(model, inputJson).ConfigureAwait(false);
        return JsonSerializer.Deserialize(outputJson, outputTypeInfo);
    }

    public Task<TOutput?> RunAsync<TInput, TOutput>(string model, TInput input)
        => RunAsync(model, input, CfJson.GetRequiredTypeInfo<TInput>(), CfJson.GetRequiredTypeInfo<TOutput>());

    public Task<byte[]> RunBytesAsync(string model, string inputJson)
        => CfInterop.AiRunBytesAsync(NativeHandle, model, inputJson);

    /// <summary>
    /// Runs an AI model and returns its streaming <see cref="CfBodyStream"/> (for LLM token / SSE streaming)
    /// without buffering the output in Wasm memory.
    /// </summary>
    public async Task<CfBodyStream> RunStreamAsync(string model, string inputJson)
        => new(await CfInterop.AiRunStreamAsync(NativeHandle, model, inputJson).ConfigureAwait(false));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
