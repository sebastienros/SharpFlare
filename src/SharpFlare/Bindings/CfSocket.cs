using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// TLS transport modes supported by Cloudflare Workers <c>cloudflare:sockets</c>.
/// </summary>
public enum CfSocketSecureTransport
{
    Off = 0,
    On = 1,
    StartTls = 2,
}

/// <summary>
/// Connection options for <see cref="CfSocket.ConnectAsync"/>.
/// </summary>
public sealed class CfSocketOptions
{
    public CfSocketSecureTransport SecureTransport { get; set; } = CfSocketSecureTransport.Off;
    public bool AllowHalfOpen { get; set; }
}

/// <summary>
/// Connection diagnostics returned by <see cref="CfSocket.GetInfoAsync"/>.
/// </summary>
public sealed class CfSocketInfo
{
    public string? RemoteAddress { get; init; }
    public string? LocalAddress { get; init; }
    public bool Upgraded { get; init; }
    public string? SecureTransport { get; init; }
}

/// <summary>
/// Wraps a Cloudflare Workers TCP/TLS socket opened via <c>cloudflare:sockets</c> (<c>connect()</c>).
/// Useful for implementing wire-level protocols (such as PostgreSQL, MySQL, Redis, or SMTP)
/// directly over Cloudflare edge sockets or <see cref="CfHyperdrive"/> tunnels.
/// </summary>
public sealed class CfSocket : IDisposable
{
    private CfBodyStream? _readable;
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfSocket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfSocket(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public static async Task<CfSocket> ConnectAsync(string hostname, int port, CfSocketOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(hostname);
        string? optionsJson = null;
        if (options is not null)
        {
            optionsJson = SharpFlareJson.WriteObject(w =>
            {
                w.WriteString("secureTransport"u8, options.SecureTransport switch
                {
                    CfSocketSecureTransport.On => "on",
                    CfSocketSecureTransport.StartTls => "starttls",
                    _ => "off",
                });
                w.WriteBoolean("allowHalfOpen"u8, options.AllowHalfOpen);
            });
        }
        var handle = await CfInterop.SocketConnectAsync(hostname, port, optionsJson).ConfigureAwait(false);
        return new CfSocket(handle);
    }

    public CfBodyStream Readable => _readable ??= new CfBodyStream(CfInterop.SocketGetReadable(NativeHandle));

    public Task WriteAsync(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return CfInterop.SocketWriteAsync(NativeHandle, bytes);
    }

    public Task WriteAsync(ReadOnlyMemory<byte> bytes)
        => WriteAsync(bytes.ToArray());

    /// <summary>
    /// Upgrades a socket opened with <see cref="CfSocketSecureTransport.StartTls"/> to TLS
    /// and returns the upgraded <see cref="CfSocket"/>.
    /// </summary>
    public CfSocket StartTls(string? expectedServerHostname = null)
        => new(CfInterop.SocketStartTls(NativeHandle, expectedServerHostname));

    public async Task<CfSocketInfo> GetInfoAsync()
    {
        var json = await CfInterop.SocketGetInfoJson(NativeHandle).ConfigureAwait(false);
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        string? remote = null, local = null, transport = null;
        bool upgraded = false;
        if (reader.Read() && reader.TokenType == JsonTokenType.StartObject)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.ValueTextEquals("remoteAddress"u8)) { reader.Read(); remote = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("localAddress"u8)) { reader.Read(); local = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("upgraded"u8)) { reader.Read(); upgraded = SharpFlareJson.GetBoolOrDefault(ref reader); }
                else if (reader.ValueTextEquals("secureTransport"u8)) { reader.Read(); transport = SharpFlareJson.GetNullableString(ref reader); }
                else { reader.Read(); reader.Skip(); }
            }
        }
        return new CfSocketInfo
        {
            RemoteAddress = remote,
            LocalAddress = local,
            Upgraded = upgraded,
            SecureTransport = transport,
        };
    }

    /// <summary>
    /// Exposes a bidirectional async <see cref="Stream"/> over this socket.
    /// </summary>
    public Stream AsStream() => new CfSocketStream(this);

    public Task CloseAsync() => CfInterop.SocketCloseAsync(NativeHandle);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _readable?.Dispose();
        NativeHandle.Dispose();
    }

    private sealed class CfSocketStream : Stream
    {
        private readonly CfSocket _socket;
        private readonly Stream _readStream;

        public CfSocketStream(CfSocket socket)
        {
            _socket = socket;
            _readStream = socket.Readable.AsStream();
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() { }
        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public override int Read(byte[] buffer, int offset, int count) => _readStream.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => _readStream.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _readStream.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException("Synchronous writes are not supported on Cloudflare Workers sockets; use WriteAsync.");
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var slice = offset == 0 && count == buffer.Length ? buffer : buffer.AsSpan(offset, count).ToArray();
            return _socket.WriteAsync(slice);
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ValueTask(_socket.WriteAsync(buffer.ToArray()));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _readStream.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
