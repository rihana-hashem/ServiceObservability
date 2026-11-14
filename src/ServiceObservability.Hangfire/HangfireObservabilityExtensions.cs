using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ServiceObservability.Hangfire;

/// <summary>
/// Fluent registration helpers for the Hangfire observability integration.
/// </summary>
public static class HangfireObservabilityExtensions
{
    /// <summary>
    /// Registers <see cref="CorrelationIdJobFilter"/> in DI as a singleton.
    /// Consumers must still apply the filter to their Hangfire configuration,
    /// e.g. <c>cfg.UseFilter(sp.GetRequiredService&lt;CorrelationIdJobFilter&gt;())</c>.
    /// </summary>
    public static IObservabilityBuilder AddHangfireCorrelation(this IObservabilityBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddSingleton<CorrelationIdJobFilter>();
        return builder;
    }
}
