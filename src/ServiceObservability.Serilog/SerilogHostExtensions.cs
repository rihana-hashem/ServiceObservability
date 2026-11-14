using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace ServiceObservability.Serilog;

/// <summary>
/// <see cref="IHostBuilder"/> extensions that wire Serilog with library defaults.
/// </summary>
public static class SerilogHostExtensions
{
    /// <summary>
    /// Configures Serilog as the host's logger using the two-stage init path
    /// (<see cref="SerilogHostBuilderExtensions.UseSerilog(IHostBuilder, Action{HostBuilderContext, IServiceProvider, LoggerConfiguration}, bool, bool)"/>),
    /// reading from <c>appsettings.json</c> and applying library defaults: log
    /// context, machine name, thread ID, and the application/environment
    /// properties. Apps remain in control of sinks via <c>appsettings.json</c>;
    /// this method only adds defaults — explicit configuration always wins.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="extraConfig">Optional callback to layer additional Serilog configuration.</param>
    /// <remarks>
    /// When <see cref="RedactionOptions.Enabled"/> is set (the default), the
    /// sensitive-data destructuring policy and — if
    /// <see cref="RedactionOptions.ScrubFreeText"/> is on — the free-text
    /// scrubbing enricher are applied automatically, reading their configuration
    /// from <see cref="ObservabilityOptions"/> in DI. If the core observability
    /// services were not registered, secure defaults are used.
    /// </remarks>
    public static IHostBuilder UseServiceObservabilitySerilog(
        this IHostBuilder builder,
        Action<HostBuilderContext, LoggerConfiguration>? extraConfig = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.UseSerilog((context, services, loggerConfig) =>
        {
            loggerConfig
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithMachineName()
                .Enrich.WithThreadId()
                .Enrich.WithProperty(
                    LogPropertyNames.ApplicationName,
                    context.HostingEnvironment.ApplicationName)
                .Enrich.WithProperty(
                    LogPropertyNames.Environment,
                    context.HostingEnvironment.EnvironmentName);

            ApplyRedaction(loggerConfig, services);

            extraConfig?.Invoke(context, loggerConfig);
        });
    }

    private static void ApplyRedaction(LoggerConfiguration loggerConfig, IServiceProvider services)
    {
        // Resolve from DI when core observability is registered; otherwise fall
        // back to secure defaults so redaction is on even for Serilog-only apps.
        var redaction = services.GetService<IOptions<ObservabilityOptions>>()?.Value.Redaction
            ?? new RedactionOptions();

        if (!redaction.Enabled)
        {
            return;
        }

        loggerConfig.Destructure.With(new SensitiveDataDestructuringPolicy(redaction));

        if (redaction.ScrubFreeText)
        {
            loggerConfig.Enrich.With(new SensitiveTextMaskingEnricher(redaction));
        }
    }
}
