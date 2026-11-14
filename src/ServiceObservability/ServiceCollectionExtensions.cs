using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ServiceObservability;

/// <summary>
/// Entry point for registering observability services on an <see cref="IServiceCollection"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers core observability services: <see cref="ObservabilityOptions"/>,
    /// <see cref="ICorrelationIdAccessor"/>, <see cref="IHttpContextAccessor"/>,
    /// and (when enabled) <see cref="ObservabilityExceptionHandler"/>.
    /// </summary>
    /// <param name="services">The service collection to register against.</param>
    /// <param name="configure">Optional callback to mutate the resolved <see cref="ObservabilityOptions"/>.</param>
    /// <returns>An <see cref="IObservabilityBuilder"/> for chaining feature packages.</returns>
    public static IObservabilityBuilder AddServiceObservability(
        this IServiceCollection services,
        Action<ObservabilityOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new ObservabilityOptions();
        configure?.Invoke(options);

        services.TryAddSingleton(options);
        services.AddSingleton<Microsoft.Extensions.Options.IOptions<CorrelationIdOptions>>(
            new Microsoft.Extensions.Options.OptionsWrapper<CorrelationIdOptions>(options.Correlation));
        services.AddSingleton<Microsoft.Extensions.Options.IOptions<ObservabilityOptions>>(
            new Microsoft.Extensions.Options.OptionsWrapper<ObservabilityOptions>(options));

        services.TryAddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.TryAddSingleton<ICorrelationIdAccessor, HttpContextCorrelationIdAccessor>();

        if (options.RegisterExceptionHandler)
        {
            services.AddExceptionHandler<ObservabilityExceptionHandler>();
            services.AddProblemDetails();
        }

        return new ObservabilityBuilder(services);
    }

    private sealed class ObservabilityBuilder : IObservabilityBuilder
    {
        public ObservabilityBuilder(IServiceCollection services) => Services = services;
        public IServiceCollection Services { get; }
    }
}
