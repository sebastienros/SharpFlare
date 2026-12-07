using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare
{
    /// <summary>
    /// Represents an individual message inside a Cloudflare Queues consumer batch.
    /// </summary>
    public sealed class CfQueueMessage
    {
        public JSObject Handle { get; }
        public string Id { get; }
        public DateTimeOffset Timestamp { get; }
        public int Attempts { get; }

        internal CfQueueMessage(JSObject handle)
        {
            Handle = handle ?? throw new ArgumentNullException(nameof(handle));
            var metaJson = CfInterop.QueueMessageGetMetaJson(handle);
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
            Id = id;
            Timestamp = DateTimeOffset.FromUnixTimeMilliseconds((long)tsMs);
            Attempts = attempts;
        }

        public string BodyText => CfInterop.QueueMessageGetBodyText(Handle);

        public byte[]? BodyBytes => CfInterop.QueueMessageGetBodyBytes(Handle);

        public T? DeserializeBody<T>(JsonTypeInfo<T> jsonTypeInfo)
            => JsonSerializer.Deserialize(BodyText, jsonTypeInfo);

        public void Ack() => CfInterop.QueueMessageAck(Handle);

        public void Retry(int? delaySeconds = null) => CfInterop.QueueMessageRetry(Handle, delaySeconds);
    }

    /// <summary>
    /// Wraps a Cloudflare Queues consumer <c>MessageBatch</c> delivered to <see cref="WorkerEntrypoint.QueueAsync"/>.
    /// </summary>
    public sealed class CfMessageBatch
    {
        private IReadOnlyList<CfQueueMessage>? _messages;

        public JSObject Handle { get; }

        public CfMessageBatch(JSObject handle)
        {
            Handle = handle ?? throw new ArgumentNullException(nameof(handle));
        }

        public string Queue => CfInterop.QueueBatchGetQueueName(Handle);

        public IReadOnlyList<CfQueueMessage> Messages
        {
            get
            {
                if (_messages is null)
                {
                    var raw = CfInterop.QueueBatchGetMessages(Handle);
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

        public void AckAll() => CfInterop.QueueBatchAckAll(Handle);

        public void RetryAll(int? delaySeconds = null) => CfInterop.QueueBatchRetryAll(Handle, delaySeconds);
    }
}

namespace SharpFlare.Bindings
{
    public sealed class CfQueueSendRequest
    {
        public required string RawJsonBody { get; init; }
        public string ContentType { get; init; } = "json";
        public int? DelaySeconds { get; init; }
    }

    /// <summary>
    /// Wraps a Cloudflare Queues producer binding (<c>Queue</c>).
    /// </summary>
    public sealed class CfQueue
    {
        public JSObject Handle { get; }

        internal CfQueue(JSObject handle)
        {
            Handle = handle ?? throw new ArgumentNullException(nameof(handle));
        }

        public Task SendTextAsync(string body, int? delaySeconds = null)
            => CfInterop.QueueSendTextAsync(Handle, body, "text", delaySeconds);

        public Task SendJsonAsync(string rawJson, int? delaySeconds = null)
            => CfInterop.QueueSendJsonAsync(Handle, rawJson, delaySeconds);

        public Task SendJsonAsync<T>(T value, JsonTypeInfo<T> jsonTypeInfo, int? delaySeconds = null)
        {
            var rawJson = JsonSerializer.Serialize(value, jsonTypeInfo);
            return SendJsonAsync(rawJson, delaySeconds);
        }

        public Task SendBytesAsync(byte[] body, int? delaySeconds = null)
            => CfInterop.QueueSendBytesAsync(Handle, body, delaySeconds);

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
            return CfInterop.QueueSendBatchJsonAsync(Handle, batchJson, delaySeconds);
        }
    }
}
