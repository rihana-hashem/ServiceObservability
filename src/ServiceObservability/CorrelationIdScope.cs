using Serilog.Context;

namespace ServiceObservability;

/// <summary>
/// Runs a block of code under a correlation ID outside an HTTP request — for
/// example a background job or a message consumer.
/// </summary>
/// <remarks>
/// <para>
/// While a scope is active, <see cref="ICorrelationIdAccessor.Current"/>
/// returns its ID (so outbound <c>HttpClient</c> calls and newly enqueued jobs
/// carry it), and the ID is pushed into the Serilog <c>LogContext</c> as
/// <see cref="LogPropertyNames.CorrelationId"/> (so log events carry it).
/// Disposing the scope restores whatever was active before, which makes scopes
/// safe to nest.
/// </para>
/// <para>
/// The value flows with the current async execution context, like
/// <see cref="AsyncLocal{T}"/>: it is visible to code awaited or started from
/// inside the scope, and never to unrelated concurrent work. Dispose the scope
/// in the same execution context that began it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using (CorrelationIdScope.Begin(message.CorrelationId))
/// {
///     await handler.HandleAsync(message);
/// }
/// </code>
/// </example>
public static class CorrelationIdScope
{
    private static readonly AsyncLocal<string?> Ambient = new();

    /// <summary>
    /// The correlation ID of the innermost active scope in the current
    /// execution context, or <c>null</c> when no scope is active.
    /// </summary>
    public static string? Current => Ambient.Value;

    /// <summary>
    /// Makes <paramref name="correlationId"/> the current correlation ID until
    /// the returned handle is disposed.
    /// </summary>
    /// <param name="correlationId">The correlation ID to apply. Must not be empty.</param>
    /// <returns>A handle that restores the previous correlation ID when disposed.</returns>
    /// <exception cref="ArgumentException"><paramref name="correlationId"/> is null, empty, or whitespace.</exception>
    public static IDisposable Begin(string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);

        var previous = Ambient.Value;
        Ambient.Value = correlationId;
        var logScope = LogContext.PushProperty(LogPropertyNames.CorrelationId, correlationId);
        return new Scope(previous, logScope);
    }

    private sealed class Scope(string? previous, IDisposable logScope) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            logScope.Dispose();
            Ambient.Value = previous;
        }
    }
}
