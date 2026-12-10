using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents a Cloudflare Workers <c>WebSocketPair</c> containing a linked client and server
/// <see cref="CfWebSocket"/> pair (keys <c>0</c> and <c>1</c> in JavaScript).
/// </summary>
/// <remarks>
/// To accept an incoming WebSocket upgrade request, call <see cref="Create"/>, accept <see cref="Server"/>
/// via <see cref="CfWebSocket.Accept"/> (or <see cref="Bindings.CfDurableObjectState.AcceptWebSocket"/>
/// for Hibernatable WebSockets in a Durable Object), and return <see cref="Client"/> in a
/// <c>101 Switching Protocols</c> response.
/// </remarks>
public sealed class CfWebSocketPair
{
    /// <summary>
    /// Gets the client-side <see cref="CfWebSocket"/> (index <c>0</c>) to return to the caller in a
    /// <c>101 Switching Protocols</c> WebSocket upgrade response.
    /// </summary>
    public CfWebSocket Client { get; }

    /// <summary>
    /// Gets the server-side <see cref="CfWebSocket"/> (index <c>1</c>) handled by the Worker or Durable Object.
    /// </summary>
    public CfWebSocket Server { get; }

    private CfWebSocketPair(CfWebSocket client, CfWebSocket server)
    {
        Client = client;
        Server = server;
    }

    /// <summary>
    /// Allocates a new connected <see cref="CfWebSocketPair"/> (<c>new WebSocketPair()</c>) in the Workers runtime.
    /// </summary>
    /// <returns>A new <see cref="CfWebSocketPair"/> with linked <see cref="Client"/> and <see cref="Server"/> sockets.</returns>
    public static CfWebSocketPair Create()
    {
        var pair = CfInterop.WsCreatePair();
        return new CfWebSocketPair(new CfWebSocket(pair[0]), new CfWebSocket(pair[1]));
    }
}

/// <summary>
/// Wraps a Cloudflare Workers <c>WebSocket</c> connection for bidirectional, real-time messaging.
/// </summary>
/// <remarks>
/// WebSocket messages received by a Worker have a size limit of 32 MiB (33,554,432 bytes); larger messages
/// cause the connection to close automatically with status code <c>1009</c>. For coordinating across multiple
/// WebSocket connections or enabling WebSocket Hibernation, use a <see cref="DurableObjectBase"/> with
/// <see cref="Bindings.CfDurableObjectState.AcceptWebSocket"/>.
/// </remarks>
public sealed class CfWebSocket : IDisposable
{
    private bool _disposed;

#if NETWASM
    /// <summary>
    /// Gets the underlying JavaScript <c>WebSocket</c> object handle.
    /// </summary>
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    /// <summary>
    /// Initializes a new instance of the <see cref="CfWebSocket"/> class wrapping the specified
    /// JavaScript <c>WebSocket</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the <c>WebSocket</c>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    public CfWebSocket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    /// <summary>
    /// Gets the underlying JavaScript <c>WebSocket</c> object handle.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    /// <summary>
    /// Initializes a new instance of the <see cref="CfWebSocket"/> class wrapping the specified
    /// JavaScript <c>WebSocket</c> handle.
    /// </summary>
    /// <param name="handle">The JavaScript <see cref="JSObject"/> representing the <c>WebSocket</c>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
    public CfWebSocket(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfWebSocket(HostHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    /// <summary>
    /// Accepts the WebSocket connection (<c>webSocket.accept()</c>) and begins terminating WebSocket
    /// traffic on Cloudflare's global network.
    /// </summary>
    /// <remarks>
    /// Must be called on the server side of a <see cref="CfWebSocketPair"/> before calling
    /// <see cref="Send(string)"/>, <see cref="Send(byte[])"/>, or <see cref="Close"/>. When using
    /// Durable Objects WebSocket Hibernation, call <see cref="Bindings.CfDurableObjectState.AcceptWebSocket"/>
    /// instead of this method.
    /// </remarks>
    public void Accept() => CfInterop.WsAccept(NativeHandle);

    /// <summary>
    /// Enqueues a UTF-8 text message to be sent over the WebSocket connection (<c>webSocket.send(string)</c>).
    /// </summary>
    /// <param name="message">The text payload to transmit to the peer.</param>
    /// <remarks>
    /// Calling <see cref="Send(string)"/> before accepting the socket or after sending a Close frame throws a runtime error.
    /// </remarks>
    public void Send(string message) => CfInterop.WsSendText(NativeHandle, message);

    /// <summary>
    /// Enqueues a binary message to be sent over the WebSocket connection (<c>webSocket.send(ArrayBuffer)</c>).
    /// </summary>
    /// <param name="message">The binary byte payload to transmit to the peer.</param>
    /// <remarks>
    /// Calling <see cref="Send(byte[])"/> before accepting the socket or after sending a Close frame throws a runtime error.
    /// </remarks>
    public void Send(byte[] message) => CfInterop.WsSendBytes(NativeHandle, message);

    /// <summary>
    /// Closes the WebSocket connection (<c>webSocket.close(code?, reason?)</c>) by initiating or completing
    /// the WebSocket closing handshake.
    /// </summary>
    /// <param name="code">
    /// Optional integer WebSocket close status code. Valid values are <c>1000</c> through <c>4999</c>,
    /// excluding the reserved codes <c>1004</c>, <c>1005</c>, <c>1006</c>, and <c>1015</c> which cannot be sent
    /// in a Close frame. Must be specified whenever <paramref name="reason"/> is provided.
    /// </param>
    /// <param name="reason">
    /// Optional human-readable close reason string (at most 123 UTF-8 bytes per the WebSocket specification).
    /// </param>
    public void Close(int? code = null, string? reason = null) => CfInterop.WsClose(NativeHandle, code, reason);

    /// <summary>
    /// Registers an event listener for incoming <c>message</c> events on this WebSocket.
    /// </summary>
    /// <param name="handler">
    /// Callback invoked with <c>(text, bytes)</c> when a message arrives: text frames populate the first
    /// argument and leave the second <see langword="null"/>; binary frames populate the second argument
    /// and leave the first <see langword="null"/>.
    /// </param>
    public void OnMessage(Action<string?, byte[]?> handler) => CfInterop.WsOnMessage(NativeHandle, handler);

    /// <summary>
    /// Registers an event listener for the <c>close</c> event when this WebSocket connection closes.
    /// </summary>
    /// <param name="handler">
    /// Callback invoked with <c>(code, reason, wasClean)</c> corresponding to the <c>CloseEvent</c> properties.
    /// </param>
    public void OnClose(Action<int, string, bool> handler) => CfInterop.WsOnClose(NativeHandle, handler);

    /// <summary>
    /// Registers an event listener for the <c>error</c> event when an error occurs on this WebSocket connection.
    /// </summary>
    /// <param name="handler">Callback invoked with a description of the WebSocket error.</param>
    public void OnError(Action<string> handler) => CfInterop.WsOnError(NativeHandle, handler);

    /// <summary>
    /// Releases the underlying host handle associated with this <see cref="CfWebSocket"/> instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
