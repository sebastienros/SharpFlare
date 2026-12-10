#if !NETWASM
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;
using SharpFlare.Bindings;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Testing;

internal sealed class DesktopHeadersState
{
    private readonly List<KeyValuePair<string, string>> _entries = [];

    public string? Get(string name)
    {
        if (string.Equals(name, "set-cookie", StringComparison.OrdinalIgnoreCase))
        {
            var cookies = GetSetCookie();
            return cookies.Count > 0 ? string.Join(", ", cookies) : null;
        }

        List<string>? values = null;
        foreach (var kv in _entries)
        {
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                values ??= [];
                values.Add(kv.Value);
            }
        }
        return values is null ? null : string.Join(", ", values);
    }

    public void Set(string name, string value)
    {
        Delete(name);
        _entries.Add(new KeyValuePair<string, string>(name.ToLowerInvariant(), value));
    }

    public void Append(string name, string value)
        => _entries.Add(new KeyValuePair<string, string>(name.ToLowerInvariant(), value));

    public void Delete(string name)
    {
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_entries[i].Key, name, StringComparison.OrdinalIgnoreCase))
            {
                _entries.RemoveAt(i);
            }
        }
    }

    public bool Has(string name)
    {
        foreach (var kv in _entries)
        {
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public IReadOnlyList<string> GetSetCookie()
    {
        var list = new List<string>();
        foreach (var kv in _entries)
        {
            if (string.Equals(kv.Key, "set-cookie", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(kv.Value);
            }
        }
        return list;
    }

    public IReadOnlyList<KeyValuePair<string, string>> GetAll() => _entries;

    public DesktopHeadersState Clone()
    {
        var copy = new DesktopHeadersState();
        foreach (var kv in _entries)
        {
            copy._entries.Add(kv);
        }
        return copy;
    }
}

internal sealed class DesktopBodyStreamState
{
    private readonly Channel<byte[]>? _channel;
    private readonly ChannelReader<byte[]>? _channelReader;
    private readonly byte[]? _buffer;
    private readonly Stream? _stream;
    private bool _eof;

    public DesktopBodyStreamState(byte[] buffer)
    {
        _buffer = buffer;
    }

    public DesktopBodyStreamState(Stream stream)
    {
        _stream = stream;
    }

    public DesktopBodyStreamState(Channel<byte[]> channel)
    {
        _channel = channel;
        _channelReader = channel.Reader;
    }

    public ChannelWriter<byte[]>? Writer => _channel?.Writer;

    public async Task<byte[]?> ReadChunkAsync()
    {
        if (_channelReader is not null)
        {
            while (await _channelReader.WaitToReadAsync().ConfigureAwait(false))
            {
                if (_channelReader.TryRead(out var chunk))
                {
                    return chunk;
                }
            }
            return null;
        }

        if (_stream is not null)
        {
            var buf = new byte[16 * 1024];
            var read = await _stream.ReadAsync(buf).ConfigureAwait(false);
            if (read <= 0) return null;
            return read == buf.Length ? buf : buf.AsSpan(0, read).ToArray();
        }

        if (_buffer is not null)
        {
            if (_eof || _buffer.Length == 0) return null;
            _eof = true;
            return _buffer;
        }

        return null;
    }

    public async Task<byte[]> ReadAllBytesAsync()
    {
        if (_buffer is not null && !_eof)
        {
            _eof = true;
            return _buffer;
        }

        using var ms = new MemoryStream();
        while (true)
        {
            var chunk = await ReadChunkAsync().ConfigureAwait(false);
            if (chunk is null) break;
            ms.Write(chunk, 0, chunk.Length);
        }
        return ms.ToArray();
    }

    public Task CancelAsync()
    {
        _channel?.Writer.TryComplete();
        _stream?.Dispose();
        _eof = true;
        return Task.CompletedTask;
    }
}

internal sealed class DesktopRequestState
{
    public string Method { get; }
    public string Url { get; }
    public DesktopHeadersState Headers { get; }
    public byte[]? BodyBytes { get; private set; }
    public DesktopBodyStreamState? BodyStream { get; }
    public CfRequestProperties? Cf { get; }
    public DesktopFormDataReadResult? PrebuiltFormData { get; }

    public DesktopRequestState(
        string method,
        string url,
        DesktopHeadersState headers,
        byte[]? bodyBytes = null,
        DesktopBodyStreamState? bodyStream = null,
        CfRequestProperties? cf = null,
        DesktopFormDataReadResult? prebuiltFormData = null)
    {
        Method = method;
        Url = url;
        Headers = headers;
        BodyBytes = bodyBytes;
        BodyStream = bodyStream ?? (bodyBytes is { Length: > 0 } ? new DesktopBodyStreamState(bodyBytes) : null);
        Cf = cf;
        PrebuiltFormData = prebuiltFormData;
    }

    public async Task<byte[]> ReadAllBytesAsync()
    {
        if (BodyBytes is not null) return BodyBytes;
        if (BodyStream is not null)
        {
            BodyBytes = await BodyStream.ReadAllBytesAsync().ConfigureAwait(false);
            return BodyBytes;
        }
        return Array.Empty<byte>();
    }

    public DesktopRequestState Clone()
        => new(Method, Url, Headers.Clone(), BodyBytes, null, Cf, PrebuiltFormData);
}

internal sealed class DesktopResponseState
{
    public int Status { get; }
    public string StatusText { get; }
    public DesktopHeadersState Headers { get; }
    public byte[]? BodyBytes { get; private set; }
    public DesktopBodyStreamState? BodyStream { get; }
    public DesktopWebSocketState? WebSocket { get; }

    public DesktopResponseState(
        int status,
        string? statusText,
        DesktopHeadersState headers,
        byte[]? bodyBytes = null,
        DesktopBodyStreamState? bodyStream = null,
        DesktopWebSocketState? webSocket = null)
    {
        Status = status;
        StatusText = statusText ?? DefaultReasonPhrase(status);
        Headers = headers;
        BodyBytes = bodyBytes;
        BodyStream = bodyStream ?? (bodyBytes is not null ? new DesktopBodyStreamState(bodyBytes) : null);
        WebSocket = webSocket;
    }

    public async Task<byte[]> ReadAllBytesAsync()
    {
        if (BodyBytes is not null) return BodyBytes;
        if (BodyStream is not null)
        {
            BodyBytes = await BodyStream.ReadAllBytesAsync().ConfigureAwait(false);
            return BodyBytes;
        }
        return Array.Empty<byte>();
    }

    public DesktopResponseState Clone()
        => new(Status, StatusText, Headers.Clone(), BodyBytes, null, WebSocket);

    private static string DefaultReasonPhrase(int status) => status switch
    {
        101 => "Switching Protocols",
        200 => "OK",
        201 => "Created",
        202 => "Accepted",
        204 => "No Content",
        301 => "Moved Permanently",
        302 => "Found",
        304 => "Not Modified",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        426 => "Upgrade Required",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        _ => string.Empty,
    };
}

internal sealed class DesktopFormDataReadResult
{
    public string MetaJson { get; }
    public DesktopJsHandle[] Files { get; }

    public DesktopFormDataReadResult(string metaJson, DesktopJsHandle[] files)
    {
        MetaJson = metaJson;
        Files = files;
    }
}

internal sealed class DesktopFormBlobState
{
    public byte[] Bytes { get; }

    public DesktopFormBlobState(byte[] bytes)
    {
        Bytes = bytes;
    }
}

internal sealed class DesktopDeferredState
{
    private readonly TaskCompletionSource _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Task => _tcs.Task;
    public void Resolve() => _tcs.TrySetResult();
    public void Reject(string message) => _tcs.TrySetException(new SharpFlareException(message));
}

internal sealed class DesktopServiceBinding
{
    public Func<CfRequest, Task<CfResponse>> Handler { get; }
    public DesktopServiceBinding(Func<CfRequest, Task<CfResponse>> handler) => Handler = handler;
}

internal sealed class DesktopAiBinding
{
    public Func<string, string, Task<object>> Handler { get; }
    public DesktopAiBinding(Func<string, string, Task<object>> handler) => Handler = handler;
}

internal sealed class DesktopHyperdriveBinding
{
    public string ConnectionString { get; init; } = string.Empty;
    public string Host { get; init; } = string.Empty;
    public int Port { get; init; }
    public string User { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string Database { get; init; } = string.Empty;
}

internal sealed class DesktopWebSocketState
{
    public bool Accepted { get; private set; }
    public bool Closed { get; private set; }
    public int? CloseCode { get; private set; }
    public string? CloseReason { get; private set; }
    public List<string> SentTexts { get; } = [];
    public List<byte[]> SentBytes { get; } = [];

    private Action<string?, byte[]?>? _onMessage;
    private Action<int, string, bool>? _onClose;
    private Action<string>? _onError;

    public DesktopWebSocketState? Peer { get; internal set; }

    public void Accept() => Accepted = true;
    public void OnMessage(Action<string?, byte[]?> handler) => _onMessage = handler;
    public void OnClose(Action<int, string, bool> handler) => _onClose = handler;
    public void OnError(Action<string> handler) => _onError = handler;

    public void SendText(string text)
    {
        SentTexts.Add(text);
        Peer?.DeliverMessage(text, null);
    }

    public void SendBytes(byte[] bytes)
    {
        SentBytes.Add(bytes);
        Peer?.DeliverMessage(null, bytes);
    }

    public void Close(int? code, string? reason)
    {
        Closed = true;
        CloseCode = code;
        CloseReason = reason;
        Peer?.DeliverClose(code ?? 1000, reason ?? string.Empty, true);
    }

    internal void DeliverMessage(string? text, byte[]? bytes) => _onMessage?.Invoke(text, bytes);
    internal void DeliverClose(int code, string reason, bool wasClean) => _onClose?.Invoke(code, reason, wasClean);
    internal void DeliverError(string error) => _onError?.Invoke(error);
}
#endif
