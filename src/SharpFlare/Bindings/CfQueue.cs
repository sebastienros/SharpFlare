using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

public sealed class CfQueueSendRequest
{
    public required string RawJsonBody { get; init; }
    public string ContentType { get; init; } = "json";
    public int? DelaySeconds { get; init; }
}

/// <summary>
/// Wraps a Cloudflare Queues producer binding (<c>Queue</c>).
/// </summary>
public sealed class CfQueue : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfQueue(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfQueue(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public Task SendTextAsync(string body, int? delaySeconds = null)
        => CfInterop.QueueSendTextAsync(NativeHandle, body, "text", delaySeconds);

    public Task SendJsonAsync(string rawJson, int? delaySeconds = null)
        => CfInterop.QueueSendJsonAsync(NativeHandle, rawJson, delaySeconds);

    public Task SendJsonAsync<T>(T value, JsonTypeInfo<T> jsonTypeInfo, int? delaySeconds = null)
    {
        var rawJson = JsonSerializer.Serialize(value, jsonTypeInfo);
        return SendJsonAsync(rawJson, delaySeconds);
    }

    public Task SendJsonAsync<T>(T value, int? delaySeconds = null)
        => SendJsonAsync(value, CfJson.GetRequiredTypeInfo<T>(), delaySeconds);

    public Task SendBytesAsync(byte[] body, int? delaySeconds = null)
        => CfInterop.QueueSendBytesAsync(NativeHandle, body, delaySeconds);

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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
