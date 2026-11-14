using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ServiceObservability;

/// <summary>
/// Pipeline-side extensions for wiring observability middleware.
/// </summary>
public static class ObservabilityApplicationBuilderExtensions
{
    /// <summary>
    /// Inserts <see cref="CorrelationIdMiddleware"/> and — when the exception
    /// handler is registered — calls <c>UseExceptionHandler</c>. Should be
    /// added very early in the pipeline so all subsequent middleware and
    /// handlers see the correlation ID.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ordering matters: <see cref="CorrelationIdMiddleware"/> is registered
    /// <i>before</i> <c>UseExceptionHandler()</c> so that it becomes the outer
    /// middleware in the request pipeline. That way the Serilog
    /// <c>LogContext</c> scope pushed by the CID middleware is still alive
    /// when <c>ExceptionHandlerMiddleware</c> (and our
    /// <see cref="ObservabilityExceptionHandler"/>) log the failure — unhandled
    /// exceptions get the <c>CorrelationId</c> property just like successful
    /// requests do.
    /// </para>
    /// </remarks>
    public static IApplicationBuilder UseServiceObservability(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = app.ApplicationServices.GetRequiredService<IOptions<ObservabilityOptions>>().Value;

        // Correlation ID must be OUTER so its LogContext scope is still active
        // when the exception handler (and framework logger) emit error logs.
        app.UseMiddleware<CorrelationIdMiddleware>();

        if (options.RegisterExceptionHandler)
        {
            app.UseExceptionHandler();
        }

        return app;
    }
}
