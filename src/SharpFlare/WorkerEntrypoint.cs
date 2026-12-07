namespace SharpFlare;

/// <summary>
/// Base class for Cloudflare Workers written in C# with SharpFlare.
/// Decorate your subclass with <see cref="WorkerAttribute"/> and override the handlers you need.
/// </summary>
public abstract class WorkerEntrypoint
{
    /// <summary>
    /// Handles incoming HTTP requests (Cloudflare <c>fetch</c> handler).
    /// </summary>
    public virtual Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Task.FromResult(CfResponse.NotFound("No fetch handler implemented."));

    /// <summary>
    /// Handles Cloudflare Cron Trigger invocations (Cloudflare <c>scheduled</c> handler).
    /// </summary>
    public virtual Task ScheduledAsync(CfScheduledEvent scheduledEvent, CfEnv env, CfExecutionContext ctx)
        => Task.CompletedTask;

    /// <summary>
    /// Handles Cloudflare Queues consumer batches (Cloudflare <c>queue</c> handler).
    /// </summary>
    public virtual Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx)
        => Task.CompletedTask;

    /// <summary>
    /// Handles Cloudflare Tail Worker event batches (Cloudflare <c>tail</c> handler).
    /// </summary>
    public virtual Task TailAsync(IReadOnlyList<CfTailItem> events, CfEnv env, CfExecutionContext ctx)
        => Task.CompletedTask;
}
