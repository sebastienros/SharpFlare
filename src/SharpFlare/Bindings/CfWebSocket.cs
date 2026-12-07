using System.Runtime.InteropServices.JavaScript;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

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
public sealed class CfWebSocket
{
    public JSObject Handle { get; }

    public CfWebSocket(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public void Accept() => CfInterop.WsAccept(Handle);

    public void Send(string message) => CfInterop.WsSendText(Handle, message);

    public void Send(byte[] message) => CfInterop.WsSendBytes(Handle, message);

    public void Close(int? code = null, string? reason = null) => CfInterop.WsClose(Handle, code, reason);

    public void OnMessage(Action<string?, byte[]?> handler) => CfInterop.WsOnMessage(Handle, handler);

    public void OnClose(Action<int, string, bool> handler) => CfInterop.WsOnClose(Handle, handler);

    public void OnError(Action<string> handler) => CfInterop.WsOnError(Handle, handler);
}
