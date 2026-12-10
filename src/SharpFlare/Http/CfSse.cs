using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents a single Server-Sent Event (SSE) frame.
/// </summary>
public readonly record struct CfSseEvent(string Data, string? Event = null, string? Id = null, int? RetryMs = null);

/// <summary>
/// Writes Server-Sent Events (SSE) frames into a streaming <see cref="CfResponse"/>.
/// </summary>
public sealed class CfSseWriter : IAsyncDisposable
{
    private readonly HostHandle _writerHandle;
    private bool _completed;

    internal CfSseWriter(HostHandle writerHandle)
    {
        _writerHandle = writerHandle;
    }

    public Task SendAsync(CfSseEvent sseEvent)
    {
        if (_completed) return Task.CompletedTask;
        var bytes = FormatFrame(sseEvent);
        return CfInterop.SseWriteChunkAsync(_writerHandle, bytes);
    }

    public Task SendAsync(string data, string? eventName = null, string? id = null)
        => SendAsync(new CfSseEvent(data, eventName, id));

    public Task SendJsonAsync<T>(T value, JsonTypeInfo<T> jsonTypeInfo, string? eventName = null, string? id = null)
    {
        var json = JsonSerializer.Serialize(value, jsonTypeInfo);
        return SendAsync(new CfSseEvent(json, eventName, id));
    }

    public Task SendJsonAsync<T>(T value, string? eventName = null, string? id = null)
        => SendJsonAsync(value, CfJson.GetRequiredTypeInfo<T>(), eventName, id);

    public Task WriteCommentAsync(string comment)
    {
        if (_completed) return Task.CompletedTask;
        var text = $": {comment.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "\n: ", StringComparison.Ordinal)}\n\n";
        return CfInterop.SseWriteChunkAsync(_writerHandle, Encoding.UTF8.GetBytes(text));
    }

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
