using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Represents an individual message entry in a batch sent via <see cref="CfQueue.SendBatchAsync"/> (<c>MessageSendRequest</c>).
/// </summary>
public sealed class CfQueueSendRequest
{
    /// <summary>
    /// Gets the raw JSON-encoded message body payload (must be valid JSON and less than 128 KB).
    /// </summary>
    public required string RawJsonBody { get; init; }

    /// <summary>
    /// Gets the explicit Cloudflare Queues content type (<c>QueuesContentType</c>) for the message.
    /// Defaults to <c>"json"</c>.
    /// </summary>
    /// <remarks>
    /// Valid values in Cloudflare Queues are <c>"json"</c> (default), <c>"text"</c>, <c>"bytes"</c>, and <c>"v8"</c>.
    /// Specifying an invalid content type or one that does not match the payload type causes the send operation to fail.
    /// </remarks>
    public string ContentType { get; init; } = "json";

    /// <summary>
    /// Gets the optional number of seconds to delay this message in the queue before it can be delivered to a consumer (<c>delaySeconds</c>).
    /// </summary>
    /// <remarks>
    /// Must be an integer between <c>0</c> and <c>86400</c> (24 hours).
    /// Setting this value to <c>0</c> explicitly prevents delaying the message even if a default queue-level delay is configured.
    /// </remarks>
    public int? DelaySeconds { get; init; }
}

/// <summary>
/// Wraps a Cloudflare Queues producer binding (<c>Queue</c>) for publishing single messages and batches.
/// </summary>
public sealed class CfQueue : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>Queue</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfQueue(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>Queue</c> handle when running inside the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfQueue(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Sends a plain-text message with content type <c>"text"</c> to the queue (<c>Queue.send</c>).
    /// </summary>
    /// <param name="body">The text payload to enqueue (maximum message size 128 KB).</param>
    /// <param name="delaySeconds">
    /// Optional delay in seconds (between <c>0</c> and <c>86400</c>) before the message becomes available to consumers.
    /// Passing <c>0</c> overrides any default queue-level delay.
    /// </param>
    /// <returns>A task that completes when the message is confirmed written to disk by Cloudflare Queues.</returns>
    public Task SendTextAsync(string body, int? delaySeconds = null)
        => CfInterop.QueueSendTextAsync(NativeHandle, body, "text", delaySeconds);

    /// <summary>
    /// Sends a pre-serialized JSON message with content type <c>"json"</c> to the queue (<c>Queue.send</c>).
    /// </summary>
    /// <param name="rawJson">The raw JSON string payload to enqueue (maximum message size 128 KB).</param>
    /// <param name="delaySeconds">
    /// Optional delay in seconds (between <c>0</c> and <c>86400</c>) before the message becomes available to consumers.
    /// Passing <c>0</c> overrides any default queue-level delay.
    /// </param>
    /// <returns>A task that completes when the message is confirmed written to disk by Cloudflare Queues.</returns>
    public Task SendJsonAsync(string rawJson, int? delaySeconds = null)
        => CfInterop.QueueSendJsonAsync(NativeHandle, rawJson, delaySeconds);

    /// <summary>
    /// Serializes <paramref name="value"/> to JSON using <paramref name="jsonTypeInfo"/> and sends it to the queue (<c>Queue.send</c>).
    /// </summary>
    /// <typeparam name="T">The type of payload to serialize.</typeparam>
    /// <param name="value">The value to serialize and enqueue (serialized message must be less than 128 KB).</param>
    /// <param name="jsonTypeInfo">The source-generated JSON metadata used to serialize <paramref name="value"/>.</param>
    /// <param name="delaySeconds">
    /// Optional delay in seconds (between <c>0</c> and <c>86400</c>) before the message becomes available to consumers.
    /// </param>
    /// <returns>A task that completes when the message is confirmed written to disk by Cloudflare Queues.</returns>
    public Task SendJsonAsync<T>(T value, JsonTypeInfo<T> jsonTypeInfo, int? delaySeconds = null)
    {
        var rawJson = JsonSerializer.Serialize(value, jsonTypeInfo);
        return SendJsonAsync(rawJson, delaySeconds);
    }

    /// <summary>
    /// Serializes <paramref name="value"/> to JSON using the registered <see cref="CfJson"/> serializer context and sends it to the queue (<c>Queue.send</c>).
    /// </summary>
    /// <typeparam name="T">The type of payload to serialize.</typeparam>
    /// <param name="value">The value to serialize and enqueue (serialized message must be less than 128 KB).</param>
    /// <param name="delaySeconds">
    /// Optional delay in seconds (between <c>0</c> and <c>86400</c>) before the message becomes available to consumers.
    /// </param>
    /// <returns>A task that completes when the message is confirmed written to disk by Cloudflare Queues.</returns>
    public Task SendJsonAsync<T>(T value, int? delaySeconds = null)
        => SendJsonAsync(value, CfJson.GetRequiredTypeInfo<T>(), delaySeconds);

    /// <summary>
    /// Sends a binary message with content type <c>"bytes"</c> to the queue (<c>Queue.send</c>).
    /// </summary>
    /// <param name="body">The binary payload to enqueue (maximum message size 128 KB).</param>
    /// <param name="delaySeconds">
    /// Optional delay in seconds (between <c>0</c> and <c>86400</c>) before the message becomes available to consumers.
    /// Passing <c>0</c> overrides any default queue-level delay.
    /// </param>
    /// <returns>A task that completes when the message is confirmed written to disk by Cloudflare Queues.</returns>
    public Task SendBytesAsync(byte[] body, int? delaySeconds = null)
        => CfInterop.QueueSendBytesAsync(NativeHandle, body, delaySeconds);

    /// <summary>
    /// Sends a batch of messages to the queue in a single operation (<c>Queue.sendBatch</c>).
    /// </summary>
    /// <param name="messages">
    /// The sequence of messages to send. A batch may contain up to 100 messages, with each item limited to 128 KB
    /// and a total batch size limit of 256 KB.
    /// </param>
    /// <param name="delaySeconds">
    /// Optional default delay in seconds (between <c>0</c> and <c>86400</c>) applied to all messages in the batch
    /// that do not specify their own <see cref="CfQueueSendRequest.DelaySeconds"/>.
    /// </param>
    /// <returns>A task that completes when all messages in the batch are confirmed written to disk by Cloudflare Queues.</returns>
    public Task SendBatchAsync(IEnumerable<CfQueueSendRequest> messages, int? delaySeconds = null)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var msg in messages)
            {
                writer.WriteStartObject();
                writer.WritePropertyName("body"u8);
                writer.WriteRawValue(msg.RawJsonBody);
                writer.WriteString("contentType"u8, msg.ContentType);
                if (msg.DelaySeconds.HasValue)
                {
                    writer.WriteNumber("delaySeconds"u8, msg.DelaySeconds.Value);
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        var batchJson = Encoding.UTF8.GetString(buffer.WrittenSpan);
        return CfInterop.QueueSendBatchJsonAsync(NativeHandle, batchJson, delaySeconds);
    }

    /// <summary>
    /// Releases the underlying native binding handle associated with this queue producer.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
