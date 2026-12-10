using SharpFlare.Bindings;

namespace SharpFlare;

/// <summary>
/// Base class for Cloudflare Durable Objects written in C# with SharpFlare, corresponding to the
/// Cloudflare <c>DurableObject</c> base class.
/// </summary>
/// <remarks>
/// Decorate your subclass with <see cref="DurableObjectAttribute"/> and override the optional
/// event handler methods (<see cref="FetchAsync"/>, <see cref="AlarmAsync"/>,
/// <see cref="WebSocketMessageAsync"/>, <see cref="WebSocketCloseAsync"/>, and
/// <see cref="WebSocketErrorAsync"/>) that your Durable Object requires.
/// </remarks>
public abstract class DurableObjectBase : IDisposable
{
    private CfDurableObjectState? _state;
    private CfEnv? _env;
    private bool _disposed;

    /// <summary>
    /// Gets the Durable Object's <c>DurableObjectState</c> (<c>this.ctx</c>), providing access to its
    /// unique identity, transactional key-value/SQLite storage, alarms, and Hibernatable WebSockets.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if accessed before <see cref="Initialize"/> has been called.</exception>
    protected CfDurableObjectState State => _state ?? throw new InvalidOperationException("DurableObject has not been initialized.");

    /// <summary>
    /// Gets the Worker's environment bindings (<c>this.env</c>) available to this Durable Object instance.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if accessed before <see cref="Initialize"/> has been called.</exception>
    protected CfEnv Env => _env ?? throw new InvalidOperationException("DurableObject has not been initialized.");

    /// <summary>
    /// Initializes this Durable Object instance with its host <paramref name="state"/> and environment
    /// <paramref name="env"/> bindings.
    /// </summary>
    /// <param name="state">The <see cref="CfDurableObjectState"/> (<c>ctx</c>) for this Durable Object instance.</param>
    /// <param name="env">The <see cref="CfEnv"/> bindings object for the Worker.</param>
    /// <remarks>
    /// Called automatically by SharpFlare's generated host glue when the Workers runtime constructs the Durable Object.
    /// </remarks>
    public void Initialize(CfDurableObjectState state, CfEnv env)
    {
        _state = state;
        _env = env;
    }

    /// <summary>
    /// Handles an incoming HTTP request sent to this Durable Object instance via a stub
    /// (<c>fetch(request)</c>).
    /// </summary>
    /// <param name="request">The incoming HTTP <see cref="CfRequest"/>.</param>
    /// <returns>
    /// A task producing the HTTP <see cref="CfResponse"/> returned to the calling Worker.
    /// By default, returns a <c>404 Not Found</c> response.
    /// </returns>
    public virtual Task<CfResponse> FetchAsync(CfRequest request)
        => Task.FromResult(CfResponse.NotFound("No Durable Object fetch handler implemented."));

    /// <summary>
    /// Called by the Workers runtime when a scheduled Durable Object alarm time is reached (<c>alarm()</c>).
    /// </summary>
    /// <returns>A task that completes when alarm processing finishes.</returns>
    /// <remarks>
    /// Durable Object alarms provide guaranteed at-least-once execution. If <see cref="AlarmAsync"/> fails
    /// with an uncaught exception, Cloudflare automatically retries it using exponential backoff starting at
    /// 2-second delays for up to six retries.
    /// </remarks>
    public virtual Task AlarmAsync()
        => Task.CompletedTask;

    /// <summary>
    /// Called by the Workers runtime when a Hibernatable WebSocket accepted via
    /// <see cref="CfDurableObjectState.AcceptWebSocket"/> receives a text or binary message
    /// (<c>webSocketMessage(ws, message)</c>).
    /// </summary>
    /// <param name="webSocket">The <see cref="CfWebSocket"/> that received the message.</param>
    /// <param name="text">The message text if a text frame was received; otherwise, <see langword="null"/>.</param>
    /// <param name="bytes">The binary message payload if a binary frame was received; otherwise, <see langword="null"/>.</param>
    /// <returns>A task that completes when message handling finishes.</returns>
    /// <remarks>
    /// This handler is not invoked for WebSocket control frames; Cloudflare responds to incoming protocol
    /// ping frames automatically without interrupting hibernation.
    /// </remarks>
    public virtual Task WebSocketMessageAsync(CfWebSocket webSocket, string? text, byte[]? bytes)
        => Task.CompletedTask;

    /// <summary>
    /// Called by the Workers runtime when a Hibernatable WebSocket connection is closed
    /// (<c>webSocketClose(ws, code, reason, wasClean)</c>).
    /// </summary>
    /// <param name="webSocket">The <see cref="CfWebSocket"/> that was closed.</param>
    /// <param name="code">The WebSocket close status code sent by the peer (for example, <c>1000</c> for normal closure or <c>1001</c> for going away).</param>
    /// <param name="reason">A human-readable string explaining why the connection was closed (may be empty).</param>
    /// <param name="wasClean"><see langword="true"/> if the connection closed cleanly with a proper closing handshake; otherwise, <see langword="false"/>.</param>
    /// <returns>A task that completes when close handling finishes.</returns>
    /// <remarks>
    /// When a Hibernatable WebSocket receives a Close frame from the peer, call <see cref="CfWebSocket.Close"/>
    /// (unless the outgoing side was already closed) to complete the closing handshake and avoid <c>1006</c>
    /// abnormal closure errors on clients when running without automatic close replies.
    /// </remarks>
    public virtual Task WebSocketCloseAsync(CfWebSocket webSocket, int code, string reason, bool wasClean)
        => Task.CompletedTask;

    /// <summary>
    /// Called by the Workers runtime when a non-disconnection error occurs on a Hibernatable WebSocket
    /// connection (<c>webSocketError(ws, error)</c>).
    /// </summary>
    /// <param name="webSocket">The <see cref="CfWebSocket"/> that encountered the error.</param>
    /// <param name="error">A string describing the error that occurred.</param>
    /// <returns>A task that completes when error handling finishes.</returns>
    public virtual Task WebSocketErrorAsync(CfWebSocket webSocket, string error)
        => Task.CompletedTask;

    /// <summary>
    /// Releases managed resources owned by this Durable Object instance, including <see cref="State"/> and <see cref="Env"/>.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>; <see langword="false"/> from a finalizer.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _state?.Dispose();
            _state = null;
            _env?.Dispose();
            _env = null;
        }
    }

    /// <summary>
    /// Releases all resources used by this <see cref="DurableObjectBase"/> instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
