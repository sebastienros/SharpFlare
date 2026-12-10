using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents a Cloudflare Workers <c>WebSocketPair</c> (client + server sockets).
/// </summary>
public sealed class CfWebSocketPair
{
    public CfWebSocket Client { get; }
    public CfWebSocket Server { get; }

    private CfWebSocketPair(CfWebSocket client, CfWebSocket server)
    {
        Client = client;
        Server = server;
    }

    public static CfWebSocketPair Create()
    {
        var pair = CfInterop.WsCreatePair();
        return new CfWebSocketPair(new CfWebSocket(pair[0]), new CfWebSocket(pair[1]));
    }
}

/// <summary>
/// Wraps a Cloudflare Workers <c>WebSocket</c>.
/// </summary>
public sealed class CfWebSocket : IDisposable
{
    private bool _disposed;

#if NETWASM
    public JSObject Handle { get; }
    internal HostHandle NativeHandle => Handle;

    public CfWebSocket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }
#else
    internal HostHandle NativeHandle { get; }

    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");

    public CfWebSocket(JSObject handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
    }

    internal CfWebSocket(DesktopJsHandle nativeHandle)
    {
        NativeHandle = nativeHandle ?? throw new ArgumentNullException(nameof(nativeHandle));
    }
#endif

    public void Accept() => CfInterop.WsAccept(NativeHandle);

    public void Send(string message) => CfInterop.WsSendText(NativeHandle, message);

    public void Send(byte[] message) => CfInterop.WsSendBytes(NativeHandle, message);

    public void Close(int? code = null, string? reason = null) => CfInterop.WsClose(NativeHandle, code, reason);

    public void OnMessage(Action<string?, byte[]?> handler) => CfInterop.WsOnMessage(NativeHandle, handler);

    public void OnClose(Action<int, string, bool> handler) => CfInterop.WsOnClose(NativeHandle, handler);

    public void OnError(Action<string> handler) => CfInterop.WsOnError(NativeHandle, handler);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
