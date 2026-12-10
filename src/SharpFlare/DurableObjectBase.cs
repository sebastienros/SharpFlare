using SharpFlare.Bindings;

namespace SharpFlare;

/// <summary>
/// Base class for Cloudflare Durable Objects written in C# with SharpFlare.
/// Decorate your subclass with <see cref="DurableObjectAttribute"/>.
/// </summary>
public abstract class DurableObjectBase : IDisposable
{
    private CfDurableObjectState? _state;
    private CfEnv? _env;
    private bool _disposed;

    /// <summary>
    /// The Durable Object's persistent state and transactional storage.
    /// </summary>
    protected CfDurableObjectState State => _state ?? throw new InvalidOperationException("DurableObject has not been initialized.");

    /// <summary>
    /// The Worker's environment bindings.
    /// </summary>
    protected CfEnv Env => _env ?? throw new InvalidOperationException("DurableObject has not been initialized.");

    /// <summary>
    /// Internal initializer called by SharpFlare generated glue.
    /// </summary>
    public void Initialize(CfDurableObjectState state, CfEnv env)
    {
        _state = state;
        _env = env;
    }

    /// <summary>
    /// Handles HTTP requests sent to this Durable Object instance via a stub.
    /// </summary>
    public virtual Task<CfResponse> FetchAsync(CfRequest request)
        => Task.FromResult(CfResponse.NotFound("No Durable Object fetch handler implemented."));

    /// <summary>
    /// Handles scheduled Durable Object alarms.
    /// </summary>
    public virtual Task AlarmAsync()
        => Task.CompletedTask;

    /// <summary>
    /// Handles Hibernatable WebSocket messages accepted via <see cref="CfDurableObjectState.AcceptWebSocket"/>.
    /// </summary>
    public virtual Task WebSocketMessageAsync(CfWebSocket webSocket, string? text, byte[]? bytes)
        => Task.CompletedTask;

    /// <summary>
    /// Handles Hibernatable WebSocket close events.
    /// </summary>
    public virtual Task WebSocketCloseAsync(CfWebSocket webSocket, int code, string reason, bool wasClean)
        => Task.CompletedTask;

    /// <summary>
    /// Handles Hibernatable WebSocket error events.
    /// </summary>
    public virtual Task WebSocketErrorAsync(CfWebSocket webSocket, string error)
        => Task.CompletedTask;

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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
