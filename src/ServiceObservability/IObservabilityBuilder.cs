using Microsoft.Extensions.DependencyInjection;

namespace ServiceObservability;

/// <summary>
/// Fluent surface returned by <see cref="ServiceCollectionExtensions.AddServiceObservability"/>
/// so feature packages (Hangfire, HttpClient, ...) can hang extension methods off a single chain.
/// </summary>
public interface IObservabilityBuilder
{
    /// <summary>The underlying service collection.</summary>
    IServiceCollection Services { get; }
}
