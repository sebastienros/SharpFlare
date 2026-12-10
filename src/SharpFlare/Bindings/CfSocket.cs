using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Specifies whether and how TLS is used when creating an outbound TCP socket via
/// Cloudflare Workers <c>cloudflare:sockets</c> (<c>SocketOptions.secureTransport</c>).
/// </summary>
public enum CfSocketSecureTransport
{
    /// <summary>
    /// Do not use TLS (<c>"off"</c>). This is the default transport mode.
    /// </summary>
    Off = 0,

    /// <summary>
    /// Use TLS immediately when establishing the TCP socket connection (<c>"on"</c>).
    /// </summary>
    On = 1,

    /// <summary>
    /// Do not use TLS initially, but allow the socket to be upgraded opportunistically to TLS
    /// by calling <see cref="CfSocket.StartTls(string)"/> (<c>"starttls"</c>).
    /// </summary>
    StartTls = 2,
}

/// <summary>
/// Configuration options (<c>SocketOptions</c>) passed to <see cref="CfSocket.ConnectAsync"/>
/// when opening an outbound TCP socket via <c>cloudflare:sockets</c>.
/// </summary>
public sealed class CfSocketOptions
{
    /// <summary>
    /// Gets or sets whether TLS is enabled for the TCP socket (<c>secureTransport</c>).
    /// Defaults to <see cref="CfSocketSecureTransport.Off"/>.
    /// </summary>
    public CfSocketSecureTransport SecureTransport { get; set; } = CfSocketSecureTransport.Off;

    /// <summary>
    /// Gets or sets a value indicating whether the writable side of the TCP socket remains open
    /// when end-of-file (EOF) is received on the readable side (<c>allowHalfOpen</c>).
    /// </summary>
    /// <remarks>
    /// Defaults to <see langword="false"/>, in which case the writable side closes automatically on EOF.
    /// When <see langword="true"/>, the writable side stays open on EOF, matching the Node.js <c>net</c>
    /// module behavior.
    /// </remarks>
    public bool AllowHalfOpen { get; set; }
}

/// <summary>
/// Connection diagnostics (<c>SocketInfo</c> and socket transport state) returned by
/// <see cref="CfSocket.GetInfoAsync"/>.
/// </summary>
public sealed class CfSocketInfo
{
    /// <summary>
    /// Gets the address of the remote peer the socket is connected to (<c>SocketInfo.remoteAddress</c>),
    /// or <see langword="null"/> if unavailable.
    /// </summary>
    public string? RemoteAddress { get; init; }

    /// <summary>
    /// Gets the address of the local network endpoint for this socket (<c>SocketInfo.localAddress</c>),
    /// or <see langword="null"/> if unavailable.
    /// </summary>
    public string? LocalAddress { get; init; }

    /// <summary>
    /// Gets a value indicating whether this socket was upgraded to TLS via
    /// <see cref="CfSocket.StartTls(string)"/> (<c>socket.upgraded</c>).
    /// </summary>
    public bool Upgraded { get; init; }

    /// <summary>
    /// Gets the active secure transport mode reported by the runtime (<c>socket.secureTransport</c>),
    /// such as <c>"off"</c>, <c>"on"</c>, or <c>"starttls"</c>, or <see langword="null"/> if unavailable.
    /// </summary>
    public string? SecureTransport { get; init; }
}

/// <summary>
/// Wraps a Cloudflare Workers outbound TCP/TLS socket (<c>Socket</c>) opened via
/// <c>cloudflare:sockets</c> (<c>connect()</c>).
/// </summary>
/// <remarks>
/// <para>
/// Enables implementing application-layer and wire-level protocols (such as PostgreSQL, MySQL,
/// MongoDB, Redis, MQTT, SSH, or SMTP) directly over Cloudflare edge sockets or
/// <see cref="CfHyperdrive"/> tunnels.
/// </para>
/// <para>
/// TCP sockets cannot be created in global scope and shared across requests; always create them
/// within a request or event handler. Outbound connections to Cloudflare IP ranges, private IPs,
/// loopback addresses, and port <c>25</c> are prohibited, and each open socket counts toward the
/// maximum number of simultaneous open connections.
/// </para>
/// </remarks>
public sealed class CfSocket : IDisposable
{
    private CfBodyStream? _readable;
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>Socket</c> handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    internal CfSocket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>Socket</c> handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers WebAssembly (<c>NETWASM</c>) runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    internal CfSocket(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Opens an outbound TCP (or TLS) connection to the specified host and port using
    /// <c>connect({ hostname, port }, options)</c> from <c>cloudflare:sockets</c> and waits until
    /// <c>socket.opened</c> resolves.
    /// </summary>
    /// <param name="hostname">The remote hostname to connect to (for example, <c>"example-db.com"</c>).</param>
    /// <param name="port">The remote TCP port number to connect to (for example, <c>5432</c>).</param>
    /// <param name="options">
    /// Optional <see cref="CfSocketOptions"/> configuring TLS transport (<c>secureTransport</c>) and
    /// half-open EOF handling (<c>allowHalfOpen</c>).
    /// </param>
    /// <returns>A task that resolves to an opened <see cref="CfSocket"/> instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="hostname"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="hostname"/> is empty.</exception>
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

    /// <summary>
    /// Gets the readable side of the TCP socket (<c>socket.readable</c>) as a <see cref="CfBodyStream"/>.
    /// </summary>
    public CfBodyStream Readable => _readable ??= new CfBodyStream(CfInterop.SocketGetReadable(NativeHandle));

    /// <summary>
    /// Writes binary data to the writable side of the TCP socket (<c>socket.writable</c>).
    /// </summary>
    /// <param name="bytes">The byte array to write to the socket.</param>
    /// <returns>A task that completes when the chunk has been written to the socket's <c>WritableStream</c>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="bytes"/> is <see langword="null"/>.</exception>
    public Task WriteAsync(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return CfInterop.SocketWriteAsync(NativeHandle, bytes);
    }

    /// <summary>
    /// Writes a read-only byte buffer to the writable side of the TCP socket (<c>socket.writable</c>).
    /// </summary>
    /// <param name="bytes">The byte memory region to write to the socket.</param>
    /// <returns>A task that completes when the chunk has been written to the socket's <c>WritableStream</c>.</returns>
    public Task WriteAsync(ReadOnlyMemory<byte> bytes)
        => WriteAsync(bytes.ToArray());

    /// <summary>
    /// Upgrades an insecure socket opened with <see cref="CfSocketSecureTransport.StartTls"/> to TLS
    /// (<c>socket.startTls()</c>) and returns the newly created secure <see cref="CfSocket"/>.
    /// </summary>
    /// <param name="expectedServerHostname">
    /// Optional server hostname expected during the TLS handshake (SNI and certificate verification).
    /// When <see langword="null"/>, the runtime uses the original connection hostname.
    /// </param>
    /// <returns>A new <see cref="CfSocket"/> instance communicating over TLS.</returns>
    /// <remarks>
    /// <para>
    /// <see cref="StartTls"/> can only be called once, and only on sockets originally opened with
    /// <see cref="CfSocketOptions.SecureTransport"/> set to <see cref="CfSocketSecureTransport.StartTls"/>.
    /// </para>
    /// <para>
    /// Once <see cref="StartTls"/> is called, the original socket is closed and can no longer be read
    /// from or written to. Existing readers, writers, or streams created from the original socket stop
    /// working; perform all subsequent I/O on the returned <see cref="CfSocket"/>.
    /// </para>
    /// </remarks>
    public CfSocket StartTls(string? expectedServerHostname = null)
        => new(CfInterop.SocketStartTls(NativeHandle, expectedServerHostname));

    /// <summary>
    /// Awaits <c>socket.opened</c> and returns connection diagnostics (<see cref="CfSocketInfo"/>),
    /// including remote and local peer addresses and TLS upgrade state.
    /// </summary>
    /// <returns>A task that resolves to a <see cref="CfSocketInfo"/> describing the open connection.</returns>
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
    /// <returns>
    /// A non-seekable <see cref="Stream"/> supporting asynchronous reads and writes over this socket.
    /// </returns>
    /// <remarks>
    /// Synchronous <see cref="Stream.Write(byte[], int, int)"/> is not supported on Cloudflare Workers
    /// sockets and throws <see cref="NotSupportedException"/>; use asynchronous write methods instead.
    /// </remarks>
    public Stream AsStream() => new CfSocketStream(this);

    /// <summary>
    /// Closes the TCP socket (<c>socket.close()</c>), forcibly closing both its readable and writable streams.
    /// </summary>
    /// <returns>A task that completes when the socket has closed.</returns>
    public Task CloseAsync() => CfInterop.SocketCloseAsync(NativeHandle);

    /// <summary>
    /// Releases the cached readable stream wrapper (if created) and the underlying JavaScript
    /// <c>Socket</c> handle.
    /// </summary>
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
