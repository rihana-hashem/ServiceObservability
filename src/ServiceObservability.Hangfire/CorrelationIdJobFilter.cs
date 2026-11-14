using global::Hangfire.Common;
using global::Hangfire.Server;
using Serilog.Context;

namespace ServiceObservability.Hangfire;

/// <summary>
/// Hangfire <see cref="IServerFilter"/> that issues a fresh correlation ID for
/// each job execution and pushes it into the Serilog <c>LogContext</c> for the
/// duration of the job. Jobs are isolated from each other and from inbound
/// HTTP requests — there is no client-side propagation in v1.0.
/// </summary>
public class CorrelationIdJobFilter : JobFilterAttribute, IServerFilter
{
    private const string ScopeItemKey = "SerilogCorrelationScope";

    /// <inheritdoc />
    public void OnPerforming(PerformingContext filterContext)
    {
        ArgumentNullException.ThrowIfNull(filterContext);
        var correlationId = Guid.NewGuid().ToString("N");
        var scope = LogContext.PushProperty(LogPropertyNames.CorrelationId, correlationId);
        filterContext.Items[ScopeItemKey] = scope;
    }

    /// <inheritdoc />
    public void OnPerformed(PerformedContext filterContext)
    {
        ArgumentNullException.ThrowIfNull(filterContext);
        if (filterContext.Items.TryGetValue(ScopeItemKey, out var value)
            && value is IDisposable scope)
        {
            scope.Dispose();
        }
    }
}
