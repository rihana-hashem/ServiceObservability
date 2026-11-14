namespace ServiceObservability;

/// <summary>
/// Configuration for the correlation ID middleware and propagation handlers.
/// </summary>
public class CorrelationIdOptions
{
    /// <summary>The HTTP header used to carry the correlation ID. Defaults to <c>X-Correlation-ID</c>.</summary>
    public string HeaderName { get; set; } = "X-Correlation-ID";

    /// <summary>Maximum accepted length for an inbound correlation ID. Longer values are discarded and replaced.</summary>
    public int MaxLength { get; set; } = 64;

    /// <summary>Factory that produces a new correlation ID when none is supplied or the supplied value is invalid.</summary>
    public Func<string> Generator { get; set; } = () => Guid.NewGuid().ToString("N");

    /// <summary>If <c>true</c>, the correlation ID is echoed back on the HTTP response.</summary>
    public bool EchoOnResponse { get; set; } = true;
}
