using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents an individual message inside a Cloudflare Queues consumer batch.
/// </summary>
public sealed class CfQueueMessage : IDisposable
{
    private bool _disposed;

#if NETWASM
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

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfQueueMessage(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
        var metaJson = CfInterop.QueueMessageGetMetaJson(nativeHandle);
        (Id, Timestamp, Attempts) = ParseMeta(metaJson);
    }
#endif

    public string Id { get; }
    public DateTimeOffset Timestamp { get; }
    public int Attempts { get; }

    public string BodyText => CfInterop.QueueMessageGetBodyText(NativeHandle);

    public byte[]? BodyBytes => CfInterop.QueueMessageGetBodyBytes(NativeHandle);

    public T? DeserializeBody<T>(JsonTypeInfo<T> jsonTypeInfo)
        => JsonSerializer.Deserialize(BodyText, jsonTypeInfo);

    public T? DeserializeBody<T>()
        => DeserializeBody(CfJson.GetRequiredTypeInfo<T>());

    public void Ack() => CfInterop.QueueMessageAck(NativeHandle);

    public void Retry(int? delaySeconds = null) => CfInterop.QueueMessageRetry(NativeHandle, delaySeconds);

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
public sealed class CfMessageBatch : IDisposable
{
    private IReadOnlyList<CfQueueMessage>? _messages;
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfMessageBatch(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfMessageBatch(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfMessageBatch(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public string Queue => CfInterop.QueueBatchGetQueueName(NativeHandle);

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

    public void AckAll() => CfInterop.QueueBatchAckAll(NativeHandle);

    public void RetryAll(int? delaySeconds = null) => CfInterop.QueueBatchRetryAll(NativeHandle, delaySeconds);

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
