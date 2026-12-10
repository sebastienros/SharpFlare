using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Wraps a Cloudflare Workers <c>ReadableStream</c> for zero-copy streaming pass-through
/// or chunked async reading without buffering large payloads upfront in WebAssembly memory.
/// </summary>
/// <remarks>
/// Reading from the stream via <see cref="ReadChunksAsync"/>, <see cref="ReadAllBytesAsync"/>, or <see cref="AsStream"/>
/// acquires a <c>ReadableStreamDefaultReader</c> lock on the underlying <c>ReadableStream</c> and releases the lock
/// once reading completes or the stream adapter is disposed.
/// </remarks>
public sealed class CfBodyStream : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>ReadableStream</c> handle in the Cloudflare Workers WebAssembly runtime.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new <see cref="CfBodyStream"/> wrapping an existing JavaScript <c>ReadableStream</c> handle.
    /// </summary>
    /// <param name="handle">The underlying JavaScript <c>ReadableStream</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfBodyStream(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>ReadableStream</c> handle.
    /// </summary>
    /// <remarks>
    /// Only available when running inside the Cloudflare Workers WebAssembly runtime.
    /// </remarks>
    /// <exception cref="PlatformNotSupportedException">Always thrown outside the Cloudflare Workers WebAssembly runtime.</exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new <see cref="CfBodyStream"/> wrapping an existing JavaScript <c>ReadableStream</c> handle.
    /// </summary>
    /// <param name="handle">The underlying JavaScript <c>ReadableStream</c> object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">Always thrown outside the Cloudflare Workers WebAssembly runtime.</exception>
    public CfBodyStream(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfBodyStream(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Reads non-empty byte chunks sequentially from the underlying <c>ReadableStream</c> without buffering the full body.
    /// </summary>
    /// <param name="cancellationToken">A token to observe for cancellation between chunk reads.</param>
    /// <returns>An asynchronous sequence of byte chunks yielded by the stream.</returns>
    public async IAsyncEnumerable<byte[]> ReadChunksAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var reader = CfInterop.StreamGetReader(NativeHandle);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var chunk = await CfInterop.StreamReadChunkAsync(reader).ConfigureAwait(false);
                if (chunk is null)
                {
                    break;
                }
                if (chunk.Length > 0)
                {
                    yield return chunk;
                }
            }
        }
        finally
        {
            CfInterop.StreamReleaseReader(reader);
            reader.Dispose();
        }
    }

    /// <summary>
    /// Reads the entire stream to completion into a single byte array.
    /// </summary>
    /// <param name="cancellationToken">A token to observe for cancellation while reading.</param>
    /// <returns>A task that resolves with all bytes read from the stream.</returns>
    public async Task<byte[]> ReadAllBytesAsync(CancellationToken cancellationToken = default)
    {
        var buffer = new ArrayBufferWriter<byte>();
        await foreach (var chunk in ReadChunksAsync(cancellationToken).ConfigureAwait(false))
        {
            buffer.Write(chunk);
        }
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Exposes this <see cref="CfBodyStream"/> as a read-only asynchronous <see cref="System.IO.Stream"/>.
    /// </summary>
    /// <returns>A read-only <see cref="System.IO.Stream"/> adapter supporting asynchronous reads.</returns>
    /// <remarks>
    /// Synchronous reads (<see cref="System.IO.Stream.Read(byte[], int, int)"/>), seeking, and writing are not supported
    /// on Cloudflare Workers streams; use <see cref="System.IO.Stream.ReadAsync(Memory{byte}, CancellationToken)"/> instead.
    /// </remarks>
    public System.IO.Stream AsStream() => new CfReadableStreamAdapter(this);

    /// <summary>
    /// Cancels the underlying <c>ReadableStream</c>, equivalent to <c>readableStream.cancel()</c>.
    /// </summary>
    /// <returns>A task that completes when the stream cancellation has been signaled.</returns>
    /// <remarks>
    /// Signals the underlying source's cancel algorithm and discards any data not yet read.
    /// </remarks>
    public Task CancelAsync() => CfInterop.StreamCancelAsync(NativeHandle);

    /// <summary>
    /// Releases the underlying JavaScript <c>ReadableStream</c> handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }

    private sealed class CfReadableStreamAdapter : System.IO.Stream
    {
        private readonly CfBodyStream _owner;
        private HostHandle? _reader;
        private byte[]? _currentChunk;
        private int _chunkOffset;
        private bool _eof;

        public CfReadableStreamAdapter(CfBodyStream owner)
        {
            _owner = owner;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
            => throw new NotSupportedException("Synchronous reads are not supported on Cloudflare Workers streams; use ReadAsync.");

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.Length == 0 || _eof) return 0;

            while (_currentChunk is null || _chunkOffset >= _currentChunk.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _reader ??= CfInterop.StreamGetReader(_owner.NativeHandle);
                var next = await CfInterop.StreamReadChunkAsync(_reader).ConfigureAwait(false);
                if (next is null)
                {
                    _eof = true;
                    return 0;
                }
                if (next.Length > 0)
                {
                    _currentChunk = next;
                    _chunkOffset = 0;
                }
            }

            var available = _currentChunk.Length - _chunkOffset;
            var toCopy = Math.Min(available, buffer.Length);
            _currentChunk.AsSpan(_chunkOffset, toCopy).CopyTo(buffer.Span);
            _chunkOffset += toCopy;
            return toCopy;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        protected override void Dispose(bool disposing)
        {
            if (disposing && _reader is not null)
            {
                CfInterop.StreamReleaseReader(_reader);
                _reader.Dispose();
                _reader = null;
            }
            base.Dispose(disposing);
        }
    }
}
