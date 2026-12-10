using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Queues consumer <c>Message</c> delivered inside a <see cref="CfMessageBatch"/>.
/// </summary>
public sealed class CfQueueMessage : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>Message</c> object handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfQueueMessage(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
        var metaJson = CfInterop.QueueMessageGetMetaJson(handle);
        (Id, Timestamp, Attempts) = ParseMeta(metaJson);
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>Message</c> object handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfQueueMessage(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
        var metaJson = CfInterop.QueueMessageGetMetaJson(nativeHandle);
        (Id, Timestamp, Attempts) = ParseMeta(metaJson);
    }
#endif

    /// <summary>
    /// Gets the unique, system-generated identifier for this message (<c>message.id</c>).
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the UTC timestamp indicating when the message was sent to the queue (<c>message.timestamp</c>).
    /// </summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>
    /// Gets the number of times a consumer has attempted to process this message (<c>message.attempts</c>).
    /// Starts at <c>1</c> on the initial delivery.
    /// </summary>
    public int Attempts { get; }

    /// <summary>
    /// Gets the message body represented as text (strings are returned verbatim; structured objects are JSON-serialized).
    /// </summary>
    public string BodyText => CfInterop.QueueMessageGetBodyText(NativeHandle);

    /// <summary>
    /// Gets the raw binary payload of the message body, or <see langword="null"/> if the message does not carry a binary body.
    /// </summary>
    public byte[]? BodyBytes => CfInterop.QueueMessageGetBodyBytes(NativeHandle);

    /// <summary>
    /// Deserializes <see cref="BodyText"/> as JSON into <typeparamref name="T"/> using the provided AOT-safe <paramref name="jsonTypeInfo"/>.
    /// </summary>
    /// <typeparam name="T">The target CLR type to deserialize.</typeparam>
    /// <param name="jsonTypeInfo">The source-generated <see cref="JsonTypeInfo{T}"/> metadata for <typeparamref name="T"/>.</param>
    /// <returns>The deserialized value, or <see langword="null"/> if the JSON payload represents <c>null</c>.</returns>
    public T? DeserializeBody<T>(JsonTypeInfo<T> jsonTypeInfo)
        => JsonSerializer.Deserialize(BodyText, jsonTypeInfo);

    /// <summary>
    /// Deserializes <see cref="BodyText"/> as JSON into <typeparamref name="T"/> using the <see cref="JsonTypeInfo{T}"/>
    /// registered with <see cref="CfJson"/>.
    /// </summary>
    /// <typeparam name="T">The target CLR type to deserialize.</typeparam>
    /// <returns>The deserialized value, or <see langword="null"/> if the JSON payload represents <c>null</c>.</returns>
    /// <exception cref="SharpFlareException">
    /// Thrown when no resolver is configured in <see cref="CfJson"/> or <typeparamref name="T"/> is not registered.
    /// </exception>
    public T? DeserializeBody<T>()
        => DeserializeBody(CfJson.GetRequiredTypeInfo<T>());

    /// <summary>
    /// Explicitly acknowledges this message as successfully delivered (<c>message.ack()</c>), regardless of
    /// whether the <see cref="WorkerEntrypoint.QueueAsync"/> consumer handler later throws or fails.
    /// </summary>
    public void Ack() => CfInterop.QueueMessageAck(NativeHandle);

    /// <summary>
    /// Marks this message to be retried in a subsequent batch (<c>message.retry()</c>), even if the consumer
    /// handler completes without throwing.
    /// </summary>
    /// <param name="delaySeconds">
    /// Optional positive integer number of seconds to delay the message within the queue before it becomes
    /// eligible for redelivery to a consumer. When <see langword="null"/>, the queue's default retry delay is used.
    /// </param>
    public void Retry(int? delaySeconds = null) => CfInterop.QueueMessageRetry(NativeHandle, delaySeconds);

    /// <summary>
    /// Releases the underlying host handle associated with this <see cref="CfQueueMessage"/> instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }

    private static (string Id, DateTimeOffset Timestamp, int Attempts) ParseMeta(string metaJson)
    {
        var bytes = Encoding.UTF8.GetBytes(metaJson);
        var reader = new Utf8JsonReader(bytes);
        string id = string.Empty;
        double tsMs = 0;
        int attempts = 0;
        if (reader.Read() && reader.TokenType == JsonTokenType.StartObject)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.ValueTextEquals("id"u8)) { reader.Read(); id = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
                else if (reader.ValueTextEquals("timestampMs"u8)) { reader.Read(); tsMs = SharpFlareJson.GetNullableDouble(ref reader) ?? 0; }
                else if (reader.ValueTextEquals("attempts"u8)) { reader.Read(); attempts = SharpFlareJson.GetNullableInt32(ref reader) ?? 0; }
                else { reader.Read(); reader.Skip(); }
            }
        }
        return (id, DateTimeOffset.FromUnixTimeMilliseconds((long)tsMs), attempts);
    }
}

/// <summary>
/// Wraps a Cloudflare Queues consumer <c>MessageBatch</c> delivered to <see cref="WorkerEntrypoint.QueueAsync"/>.
/// </summary>
/// <remarks>
/// By default, all messages in a batch are acknowledged once the <see cref="WorkerEntrypoint.QueueAsync"/> handler
/// and any tasks registered with <see cref="CfExecutionContext.WaitUntil"/> complete successfully. If the handler
/// throws or any <see cref="CfExecutionContext.WaitUntil"/> task faults, unacknowledged messages in the batch are
/// retried according to the consumer's retry configuration.
/// </remarks>
public sealed class CfMessageBatch : IDisposable
{
    private IReadOnlyList<CfQueueMessage>? _messages;
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>MessageBatch</c> object handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new instance of the <see cref="CfMessageBatch"/> class wrapping the specified
    /// JavaScript <c>MessageBatch</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the incoming <c>MessageBatch</c>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfMessageBatch(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>MessageBatch</c> object handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new instance of the <see cref="CfMessageBatch"/> class wrapping the specified
    /// JavaScript <c>MessageBatch</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the incoming <c>MessageBatch</c>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public CfMessageBatch(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfMessageBatch(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Gets the name of the Cloudflare Queue from which this batch was delivered (<c>batch.queue</c>).
    /// </summary>
    public string Queue => CfInterop.QueueBatchGetQueueName(NativeHandle);

    /// <summary>
    /// Gets the messages in this batch (<c>batch.messages</c>).
    /// </summary>
    /// <remarks>
    /// Message ordering is best-effort and is not guaranteed to match the exact order in which messages were published.
    /// </remarks>
    public IReadOnlyList<CfQueueMessage> Messages
    {
        get
        {
            if (_messages is null)
            {
                var raw = CfInterop.QueueBatchGetMessages(NativeHandle);
                var list = new List<CfQueueMessage>(raw.Length);
                foreach (var item in raw)
                {
                    list.Add(new CfQueueMessage(item));
                }
                _messages = list;
            }
            return _messages;
        }
    }

    /// <summary>
    /// Marks every message in the batch as successfully delivered (<c>batch.ackAll()</c>), regardless of
    /// whether the <see cref="WorkerEntrypoint.QueueAsync"/> handler returns successfully or throws.
    /// </summary>
    public void AckAll() => CfInterop.QueueBatchAckAll(NativeHandle);

    /// <summary>
    /// Marks every message in the batch to be retried in the next batch (<c>batch.retryAll()</c>).
    /// </summary>
    /// <param name="delaySeconds">
    /// Optional positive integer number of seconds to delay all messages in the batch before they can
    /// be redelivered to a consumer. When <see langword="null"/>, the queue's default retry delay is used.
    /// </param>
    public void RetryAll(int? delaySeconds = null) => CfInterop.QueueBatchRetryAll(NativeHandle, delaySeconds);

    /// <summary>
    /// Releases all materialized <see cref="CfQueueMessage"/> instances and the underlying host handle
    /// associated with this <see cref="CfMessageBatch"/>.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_messages is not null)
        {
            foreach (var msg in _messages)
            {
                msg.Dispose();
            }
        }
        NativeHandle.Dispose();
    }
}
