using Microsoft.Extensions.Options;

namespace ServiceObservability.HttpClient;

/// <summary>
/// <see cref="DelegatingHandler"/> that stamps the current correlation ID onto
/// every outbound request via the configured header. Skips writing if the
/// accessor has no value, or if the request already carries the header
/// (so explicit caller intent always wins).
/// </summary>
public class CorrelationIdDelegatingHandler : DelegatingHandler
{
    private readonly ICorrelationIdAccessor _accessor;
    private readonly CorrelationIdOptions _options;

    /// <summary>Creates the handler.</summary>
    public CorrelationIdDelegatingHandler(
        ICorrelationIdAccessor accessor,
        IOptions<CorrelationIdOptions> options)
    {
        _accessor = accessor;
        _options = options.Value;
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!request.Headers.Contains(_options.HeaderName))
        {
            var current = _accessor.Current;
            if (!string.IsNullOrEmpty(current))
            {
                request.Headers.TryAddWithoutValidation(_options.HeaderName, current);
            }
        }

        return base.SendAsync(request, cancellationToken);
    }
}
