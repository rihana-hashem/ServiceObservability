namespace ServiceObservability;

/// <summary>
/// Provides read-only access to the correlation ID associated with the current
/// request, from any layer of the application (including code that has no
/// direct reference to <c>HttpContext</c>).
/// </summary>
public interface ICorrelationIdAccessor
{
    /// <summary>The correlation ID for the current request, or <c>null</c> if no request is in flight.</summary>
    string? Current { get; }
}
