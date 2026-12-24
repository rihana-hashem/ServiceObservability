using global::Hangfire.Client;
using global::Hangfire.Common;
using global::Hangfire.Server;

namespace ServiceObservability.Hangfire;

/// <summary>
/// Carries the enqueuing operation's correlation ID into Hangfire jobs.
/// </summary>
/// <remarks>
/// <para>
/// When a job is created, the current correlation ID is stored as a job
/// parameter. Each execution attempt, including retries, runs inside a
/// <see cref="CorrelationIdScope"/> for that ID, so the job's log events, its
/// outbound <c>HttpClient</c> calls and any jobs it enqueues all carry it.
/// Jobs created with no correlation ID available get a fresh ID per execution.
/// </para>
/// <para>
/// Resolve the filter from DI (<c>sp.GetRequiredService&lt;CorrelationIdJobFilter&gt;()</c>)
/// so it can read the current HTTP request's ID when jobs are enqueued.
/// </para>
/// </remarks>
public class CorrelationIdJobFilter : JobFilterAttribute, IClientFilter, IServerFilter
{
    private const string ScopeItemKey = "CorrelationIdScope";
    private readonly ICorrelationIdAccessor? _accessor;

    /// <summary>
    /// Creates a filter without an accessor. It restores stored IDs and
    /// captures IDs from an active <see cref="CorrelationIdScope"/> (for
    /// example a job enqueued from another job), but not from HTTP requests.
    /// </summary>
    public CorrelationIdJobFilter() { }

    /// <summary>Creates a filter that captures the current correlation ID when jobs are enqueued.</summary>
    /// <param name="accessor">Accessor for the current correlation ID.</param>
    public CorrelationIdJobFilter(ICorrelationIdAccessor accessor)
    {
        _accessor = accessor;
    }

    /// <inheritdoc />
    public void OnCreating(CreatingContext filterContext)
    {
        ArgumentNullException.ThrowIfNull(filterContext);
        var correlationId = _accessor?.Current ?? CorrelationIdScope.Current;
        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            filterContext.SetJobParameter(LogPropertyNames.CorrelationId, correlationId);
        }
    }

    /// <inheritdoc />
    public void OnCreated(CreatedContext filterContext) { }

    /// <inheritdoc />
    public void OnPerforming(PerformingContext filterContext)
    {
        ArgumentNullException.ThrowIfNull(filterContext);
        var correlationId = filterContext.GetJobParameter<string>(LogPropertyNames.CorrelationId);
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        filterContext.Items[ScopeItemKey] = CorrelationIdScope.Begin(correlationId);
    }

    /// <inheritdoc />
    public void OnPerformed(PerformedContext filterContext)
    {
        ArgumentNullException.ThrowIfNull(filterContext);
        if (filterContext.Items.Remove(ScopeItemKey, out var value) && value is IDisposable scope)
        {
            scope.Dispose();
        }
    }
}
