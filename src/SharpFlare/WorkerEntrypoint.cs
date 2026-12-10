namespace SharpFlare;

/// <summary>
/// Base class for Cloudflare Workers written in C# with SharpFlare, modeling Cloudflare Workers'
/// <c>WorkerEntrypoint</c> and ES module event handlers.
/// </summary>
/// <remarks>
/// Decorate your subclass with <see cref="WorkerAttribute"/> and override the event handlers
/// (<see cref="FetchAsync"/>, <see cref="ScheduledAsync"/>, <see cref="QueueAsync"/>, and/or
/// <see cref="TailAsync"/>) corresponding to the triggers configured for your Worker.
/// </remarks>
public abstract class WorkerEntrypoint
{
    /// <summary>
    /// Handles an incoming HTTP request (Cloudflare Workers <c>fetch(request, env, ctx)</c> handler).
    /// </summary>
    /// <param name="request">The incoming HTTP <see cref="CfRequest"/>.</param>
    /// <param name="env">The <see cref="CfEnv"/> bindings, variables, and secrets available to the Worker.</param>
    /// <param name="ctx">The <see cref="CfExecutionContext"/> providing <see cref="CfExecutionContext.WaitUntil"/> and <see cref="CfExecutionContext.PassThroughOnException"/>.</param>
    /// <returns>
    /// A task producing the HTTP <see cref="CfResponse"/> to return to the client.
    /// By default, returns a <c>404 Not Found</c> response.
    /// </returns>
    public virtual Task<CfResponse> FetchAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
        => Task.FromResult(CfResponse.NotFound("No fetch handler implemented."));

    /// <summary>
    /// Handles a Cloudflare Cron Trigger invocation (Cloudflare Workers <c>scheduled(controller, env, ctx)</c> handler).
    /// </summary>
    /// <param name="scheduledEvent">The <see cref="CfScheduledEvent"/> (<c>ScheduledController</c>) containing the triggering cron expression and scheduled UTC time.</param>
    /// <param name="env">The <see cref="CfEnv"/> bindings, variables, and secrets available to the Worker.</param>
    /// <param name="ctx">The <see cref="CfExecutionContext"/> used to register additional concurrent background work via <see cref="CfExecutionContext.WaitUntil"/>.</param>
    /// <returns>A task that completes when the scheduled job finishes.</returns>
    /// <remarks>
    /// The Workers runtime awaits the returned task (up to the scheduled handler duration limit). When multiple
    /// Cron Triggers target the same Worker, inspect <see cref="CfScheduledEvent.Cron"/> to determine which
    /// schedule fired.
    /// </remarks>
    public virtual Task ScheduledAsync(CfScheduledEvent scheduledEvent, CfEnv env, CfExecutionContext ctx)
        => Task.CompletedTask;

    /// <summary>
    /// Handles a batch of messages delivered to a Cloudflare Queues consumer Worker
    /// (Cloudflare Workers <c>queue(batch, env, ctx)</c> handler).
    /// </summary>
    /// <param name="batch">The <see cref="CfMessageBatch"/> containing the queue name, messages, and batch acknowledgment/retry methods.</param>
    /// <param name="env">The <see cref="CfEnv"/> bindings, variables, and secrets available to the Worker.</param>
    /// <param name="ctx">The <see cref="CfExecutionContext"/> used to register background tasks via <see cref="CfExecutionContext.WaitUntil"/>.</param>
    /// <returns>A task that completes when batch processing finishes.</returns>
    /// <remarks>
    /// By default, all messages in <paramref name="batch"/> are acknowledged once this task and any tasks
    /// passed to <see cref="CfExecutionContext.WaitUntil"/> succeed. If this handler throws or a
    /// <see cref="CfExecutionContext.WaitUntil"/> task faults, unacknowledged messages are retried according
    /// to the queue consumer's retry settings. Use <see cref="CfQueueMessage.Ack"/>, <see cref="CfQueueMessage.Retry"/>,
    /// <see cref="CfMessageBatch.AckAll"/>, or <see cref="CfMessageBatch.RetryAll"/> for explicit control.
    /// </remarks>
    public virtual Task QueueAsync(CfMessageBatch batch, CfEnv env, CfExecutionContext ctx)
        => Task.CompletedTask;

    /// <summary>
    /// Handles a batch of trace items delivered to a Cloudflare Tail Worker
    /// (Cloudflare Workers <c>tail(events, env, ctx)</c> handler).
    /// </summary>
    /// <param name="events">
    /// One or more <see cref="CfTailItem"/> traces collected for each triggering producer Worker invocation
    /// (containing outcomes, console logs, unhandled exceptions, and optional fetch request metadata).
    /// </param>
    /// <param name="env">The <see cref="CfEnv"/> bindings, variables, and secrets available to the Tail Worker.</param>
    /// <param name="ctx">The <see cref="CfExecutionContext"/> used to schedule asynchronous export work via <see cref="CfExecutionContext.WaitUntil"/>.</param>
    /// <returns>A task that completes when trace processing finishes.</returns>
    public virtual Task TailAsync(IReadOnlyList<CfTailItem> events, CfEnv env, CfExecutionContext ctx)
        => Task.CompletedTask;
}
