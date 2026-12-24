namespace ServiceObservability;

/// <summary>
/// Provides read-only access to the correlation ID of the current operation,
/// from any layer of the application (including code that has no direct
/// reference to <c>HttpContext</c>).
/// </summary>
/// <remarks>
/// The default implementation returns the ID of the active
/// <see cref="CorrelationIdScope"/> if there is one (for example inside a
/// Hangfire job), and otherwise the ID of the current HTTP request.
/// </remarks>
public interface ICorrelationIdAccessor
{
    /// <summary>
    /// The correlation ID of the current operation, or <c>null</c> when there
    /// is neither an active <see cref="CorrelationIdScope"/> nor an HTTP
    /// request in flight.
    /// </summary>
    string? Current { get; }
}
