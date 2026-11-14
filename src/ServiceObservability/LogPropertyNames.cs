namespace ServiceObservability;

/// <summary>
/// Canonical names for structured-log properties used across services.
/// Always reference these constants instead of typing the strings directly so
/// dashboards and search queries remain stable.
/// </summary>
public static class LogPropertyNames
{
    /// <summary>The correlation ID that ties a single logical request together.</summary>
    public const string CorrelationId = "CorrelationId";

    /// <summary>The authenticated user's stable identifier.</summary>
    public const string UserId = "UserId";

    /// <summary>The authenticated user's email address.</summary>
    public const string UserEmail = "UserEmail";

    /// <summary>The logical name of the request being processed (e.g. MediatR request type).</summary>
    public const string RequestName = "RequestName";

    /// <summary>The application that emitted the log entry.</summary>
    public const string ApplicationName = "ApplicationName";

    /// <summary>The hosting environment name (Development, Staging, Production, ...).</summary>
    public const string Environment = "Environment";
}
