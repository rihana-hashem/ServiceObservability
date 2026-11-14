using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ServiceObservability.HttpClient;

/// <summary>
/// <see cref="IHttpClientBuilder"/> extensions that attach the correlation
/// propagation handler to a typed/named HttpClient.
/// </summary>
public static class HttpClientObservabilityExtensions
{
    /// <summary>
    /// Registers <see cref="CorrelationIdDelegatingHandler"/> as a transient
    /// service (if not already) and wires it into the message pipeline of
    /// the targeted HttpClient.
    /// </summary>
    public static IHttpClientBuilder AddCorrelationPropagation(this IHttpClientBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddTransient<CorrelationIdDelegatingHandler>();
        return builder.AddHttpMessageHandler<CorrelationIdDelegatingHandler>();
    }
}
