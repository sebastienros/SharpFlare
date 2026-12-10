using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Workers AI (<c>Ai</c>) binding (<c>env.AI</c>) for running serverless machine learning
/// model inference on GPUs across Cloudflare's global network.
/// </summary>
/// <remarks>
/// <para>
/// Obtain an instance via <see cref="CfEnv.GetAi"/>. Workers AI has no local simulation; during local
/// development (<c>wrangler dev</c> / <c>cf dev</c>), inference calls execute remotely on Cloudflare's
/// network when remote bindings are enabled.
/// </para>
/// <para>
/// Requests invoked through the Workers AI binding can also be routed through Cloudflare AI Gateway
/// to apply caching, logging, spend limits, and rate limiting.
/// </para>
/// </remarks>
public sealed class CfAi : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript Workers AI binding (<c>Ai</c>) handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfAi(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript Workers AI binding (<c>Ai</c>) handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly (<c>NETWASM</c>) runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfAi(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Runs a Workers AI model (<c>env.AI.run(model, inputs)</c>) with a JSON input payload and returns
    /// the raw JSON response string.
    /// </summary>
    /// <param name="model">
    /// The Workers AI model identifier to run (for example, <c>"@cf/meta/llama-3.1-8b-instruct"</c>).
    /// </param>
    /// <param name="inputJson">
    /// A JSON object string containing the model's input parameters (for example, <c>{"prompt":"..."}</c>).
    /// </param>
    /// <returns>
    /// A task that resolves to the JSON-serialized inference result returned by <c>env.AI.run()</c>.
    /// </returns>
    public Task<string> RunJsonAsync(string model, string inputJson)
        => CfInterop.AiRunJsonAsync(NativeHandle, model, inputJson);

    /// <summary>
    /// Runs a Workers AI model (<c>env.AI.run(model, inputs)</c>) with a strongly typed request payload
    /// and deserializes the JSON result using explicit AOT-compatible <see cref="JsonTypeInfo{T}"/> metadata.
    /// </summary>
    /// <typeparam name="TInput">The request payload type serialized as JSON for the model inputs.</typeparam>
    /// <typeparam name="TOutput">The response payload type deserialized from the model output JSON.</typeparam>
    /// <param name="model">
    /// The Workers AI model identifier to run (for example, <c>"@cf/meta/llama-3.1-8b-instruct"</c>).
    /// </param>
    /// <param name="input">The input object to serialize and pass to <c>env.AI.run()</c>.</param>
    /// <param name="inputTypeInfo">The source-generated JSON metadata used to serialize <paramref name="input"/>.</param>
    /// <param name="outputTypeInfo">The source-generated JSON metadata used to deserialize the response.</param>
    /// <returns>
    /// A task that resolves to the deserialized model output, or <see langword="null"/> if the response is JSON <c>null</c>.
    /// </returns>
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

    /// <summary>
    /// Runs a Workers AI model (<c>env.AI.run(model, inputs)</c>) with a strongly typed request payload
    /// and deserializes the JSON result using resolvers registered in <see cref="CfJson"/>.
    /// </summary>
    /// <typeparam name="TInput">The request payload type registered in <see cref="CfJson"/>.</typeparam>
    /// <typeparam name="TOutput">The response payload type registered in <see cref="CfJson"/>.</typeparam>
    /// <param name="model">
    /// The Workers AI model identifier to run (for example, <c>"@cf/meta/llama-3.1-8b-instruct"</c>).
    /// </param>
    /// <param name="input">The input object to serialize and pass to <c>env.AI.run()</c>.</param>
    /// <returns>
    /// A task that resolves to the deserialized model output, or <see langword="null"/> if the response is JSON <c>null</c>.
    /// </returns>
    /// <remarks>
    /// Requires <typeparamref name="TInput"/> and <typeparamref name="TOutput"/> to be registered via
    /// <see cref="CfJson.Configure"/>, <see cref="CfJson.AddResolver"/>, or <see cref="WorkerAttribute.JsonContext"/>.
    /// </remarks>
    public Task<TOutput?> RunAsync<TInput, TOutput>(string model, TInput input)
        => RunAsync(model, input, CfJson.GetRequiredTypeInfo<TInput>(), CfJson.GetRequiredTypeInfo<TOutput>());

    /// <summary>
    /// Runs a Workers AI model (<c>env.AI.run(model, inputs)</c>) and returns the raw binary output
    /// as a byte array.
    /// </summary>
    /// <param name="model">
    /// The Workers AI model identifier to run (for example, a text-to-image or text-to-speech model).
    /// </param>
    /// <param name="inputJson">
    /// A JSON object string containing the model's input parameters.
    /// </param>
    /// <returns>
    /// A task that resolves to the binary output bytes (<c>Uint8Array</c>, <c>ArrayBuffer</c>, or drained
    /// <c>ReadableStream</c>), or UTF-8 encoded JSON bytes if the model returns a JSON object.
    /// </returns>
    public Task<byte[]> RunBytesAsync(string model, string inputJson)
        => CfInterop.AiRunBytesAsync(NativeHandle, model, inputJson);

    /// <summary>
    /// Runs a Workers AI model (<c>env.AI.run(model, inputs)</c>) and returns its streaming
    /// <see cref="CfBodyStream"/> (for LLM token / Server-Sent Events streaming) without buffering
    /// the output in Wasm memory.
    /// </summary>
    /// <param name="model">
    /// The Workers AI model identifier to run (for example, <c>"@cf/meta/llama-3.1-8b-instruct"</c>).
    /// </param>
    /// <param name="inputJson">
    /// A JSON object string containing the model's input parameters. Set <c>"stream": true</c> for
    /// models that support incremental Server-Sent Events (<c>text/event-stream</c>) streaming.
    /// </param>
    /// <returns>
    /// A task that resolves to a <see cref="CfBodyStream"/> wrapping the returned <c>ReadableStream</c>
    /// (or a stream over the binary/JSON response if the model returns a non-streaming payload).
    /// </returns>
    public async Task<CfBodyStream> RunStreamAsync(string model, string inputJson)
        => new(await CfInterop.AiRunStreamAsync(NativeHandle, model, inputJson).ConfigureAwait(false));

    /// <summary>
    /// Releases the underlying JavaScript Workers AI binding handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
