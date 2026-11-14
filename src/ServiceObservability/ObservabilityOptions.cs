namespace ServiceObservability;

/// <summary>
/// Top-level configuration for ServiceObservability features.
/// </summary>
public class ObservabilityOptions
{
    /// <summary>Correlation ID configuration.</summary>
    public CorrelationIdOptions Correlation { get; } = new();

    /// <summary>Sensitive-data redaction configuration.</summary>
    public RedactionOptions Redaction { get; } = new();

    /// <summary>If <c>true</c>, registers <see cref="ObservabilityExceptionHandler"/> and wires <c>UseExceptionHandler</c> on the pipeline.</summary>
    public bool RegisterExceptionHandler { get; set; } = true;

    /// <summary>
    /// If <c>true</c>, <see cref="ObservabilityExceptionHandler"/> includes the full
    /// exception detail in the RFC 7807 response body even outside the
    /// Development environment. Defaults to <c>false</c> — detail is otherwise
    /// only emitted when <c>IHostEnvironment.IsDevelopment()</c> is true.
    /// Enabling this in an environment that touches real data leaks exception
    /// text (which may contain PII) to callers; leave it off in production.
    /// </summary>
    public bool IncludeExceptionDetailsInResponse { get; set; }
}
