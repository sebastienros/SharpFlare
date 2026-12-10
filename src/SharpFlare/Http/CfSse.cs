using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents a single Server-Sent Event (SSE) frame formatted according to the WHATWG Server-Sent Events specification.
/// </summary>
/// <param name="Data">The event payload text; multi-line strings are automatically split across consecutive <c>data:</c> lines.</param>
/// <param name="Event">Optional event type name emitted as the <c>event:</c> field (newline characters are stripped).</param>
/// <param name="Id">Optional event identifier emitted as the <c>id:</c> field for client reconnection via <c>Last-Event-ID</c>.</param>
/// <param name="RetryMs">Optional reconnection delay in milliseconds emitted as the <c>retry:</c> field.</param>
public readonly record struct CfSseEvent(string Data, string? Event = null, string? Id = null, int? RetryMs = null);

/// <summary>
/// Writes Server-Sent Events (SSE) frames into a streaming <see cref="CfResponse"/> created via
/// <see cref="CfResponse.ServerSentEvents(Func{CfSseWriter, Task}, CfExecutionContext, CfHeaders)"/>.
/// </summary>
public sealed class CfSseWriter : IAsyncDisposable
{
    private readonly HostHandle _writerHandle;
    private bool _completed;

    internal CfSseWriter(HostHandle writerHandle)
    {
        _writerHandle = writerHandle;
    }

    /// <summary>
    /// Formats and writes a <see cref="CfSseEvent"/> frame to the underlying SSE response stream.
    /// </summary>
    /// <param name="sseEvent">The SSE event frame to write.</param>
    /// <returns>A task that completes when the encoded frame has been written (or immediately if the stream is already completed).</returns>
    public Task SendAsync(CfSseEvent sseEvent)
    {
        if (_completed) return Task.CompletedTask;
        var bytes = FormatFrame(sseEvent);
        return CfInterop.SseWriteChunkAsync(_writerHandle, bytes);
    }

    /// <summary>
    /// Formats and writes an SSE event with the specified data payload and optional event name and ID.
    /// </summary>
    /// <param name="data">The event payload text.</param>
    /// <param name="eventName">Optional event type name emitted as the <c>event:</c> field.</param>
    /// <param name="id">Optional event identifier emitted as the <c>id:</c> field.</param>
    /// <returns>A task that completes when the encoded frame has been written.</returns>
    public Task SendAsync(string data, string? eventName = null, string? id = null)
        => SendAsync(new CfSseEvent(data, eventName, id));

    /// <summary>
    /// Serializes <paramref name="value"/> to JSON using an AOT-safe <see cref="JsonTypeInfo{T}"/> and writes it as an SSE event.
    /// </summary>
    /// <typeparam name="T">The CLR type of <paramref name="value"/>.</typeparam>
    /// <param name="value">The value to serialize as the event's <c>data:</c> payload.</param>
    /// <param name="jsonTypeInfo">The source-generated <see cref="JsonTypeInfo{T}"/> metadata for <typeparamref name="T"/>.</param>
    /// <param name="eventName">Optional event type name emitted as the <c>event:</c> field.</param>
    /// <param name="id">Optional event identifier emitted as the <c>id:</c> field.</param>
    /// <returns>A task that completes when the encoded frame has been written.</returns>
    public Task SendJsonAsync<T>(T value, JsonTypeInfo<T> jsonTypeInfo, string? eventName = null, string? id = null)
    {
        var json = JsonSerializer.Serialize(value, jsonTypeInfo);
        return SendAsync(new CfSseEvent(json, eventName, id));
    }

    /// <summary>
    /// Serializes <paramref name="value"/> to JSON using the <see cref="JsonTypeInfo{T}"/> registered with <see cref="CfJson"/>
    /// and writes it as an SSE event.
    /// </summary>
    /// <typeparam name="T">The CLR type of <paramref name="value"/>.</typeparam>
    /// <param name="value">The value to serialize as the event's <c>data:</c> payload.</param>
    /// <param name="eventName">Optional event type name emitted as the <c>event:</c> field.</param>
    /// <param name="id">Optional event identifier emitted as the <c>id:</c> field.</param>
    /// <returns>A task that completes when the encoded frame has been written.</returns>
    /// <remarks>
    /// Requires <typeparamref name="T"/> to be registered via <see cref="CfJson.Configure"/>, <see cref="CfJson.AddResolver"/>,
    /// or <see cref="WorkerAttribute.JsonContext"/>.
    /// </remarks>
    public Task SendJsonAsync<T>(T value, string? eventName = null, string? id = null)
        => SendJsonAsync(value, CfJson.GetRequiredTypeInfo<T>(), eventName, id);

    /// <summary>
    /// Writes an SSE comment block (lines prefixed with <c>:</c>), commonly used as a keep-alive heartbeat.
    /// </summary>
    /// <param name="comment">The comment text to emit.</param>
    /// <returns>A task that completes when the comment has been written (or immediately if the stream is already completed).</returns>
    public Task WriteCommentAsync(string comment)
    {
        if (_completed) return Task.CompletedTask;
        var text = $": {comment.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "\n: ", StringComparison.Ordinal)}\n\n";
        return CfInterop.SseWriteChunkAsync(_writerHandle, Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// Gracefully closes the underlying SSE response stream and releases the JavaScript writer handle.
    /// </summary>
    /// <returns>A task that completes when the stream has been closed.</returns>
    public async Task CompleteAsync()
    {
        if (_completed) return;
        _completed = true;
        try
        {
            await CfInterop.SseCloseAsync(_writerHandle).ConfigureAwait(false);
        }
        finally
        {
            _writerHandle.Dispose();
        }
    }

    internal async Task AbortAsync(string reason)
    {
        if (_completed) return;
        _completed = true;
        try
        {
            await CfInterop.SseAbortAsync(_writerHandle, reason).ConfigureAwait(false);
        }
        finally
        {
            _writerHandle.Dispose();
        }
    }

    /// <summary>
    /// Asynchronously completes and closes the SSE writer by delegating to <see cref="CompleteAsync"/>.
    /// </summary>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous dispose operation.</returns>
    public ValueTask DisposeAsync() => new(CompleteAsync());

    internal static byte[] FormatFrame(CfSseEvent sseEvent)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(sseEvent.Event))
        {
            sb.Append("event: ").Append(StripNewlines(sseEvent.Event)).Append('\n');
        }
        if (!string.IsNullOrEmpty(sseEvent.Id))
        {
            sb.Append("id: ").Append(StripNewlines(sseEvent.Id)).Append('\n');
        }
        if (sseEvent.RetryMs.HasValue)
        {
            sb.Append("retry: ").Append(sseEvent.RetryMs.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        var normalized = sseEvent.Data.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var start = 0;
        while (start <= normalized.Length)
        {
            var nl = normalized.IndexOf('\n', start);
            if (nl < 0)
            {
                sb.Append("data: ").Append(normalized, start, normalized.Length - start).Append('\n');
                break;
            }
            sb.Append("data: ").Append(normalized, start, nl - start).Append('\n');
            start = nl + 1;
        }
        sb.Append('\n');
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string StripNewlines(string value)
        => value.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
}
