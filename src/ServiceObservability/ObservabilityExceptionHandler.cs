using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ServiceObservability;

/// <summary>
/// Default <see cref="IExceptionHandler"/> that logs the exception with a
/// generated <c>ErrorId</c>, attaches the current <c>CorrelationId</c>, and
/// returns RFC 7807 <see cref="ProblemDetails"/> to the caller.
/// </summary>
public class ObservabilityExceptionHandler : IExceptionHandler
{
    private readonly ILogger<ObservabilityExceptionHandler> _logger;
    private readonly IHostEnvironment _env;
    private readonly ObservabilityOptions _options;

    /// <summary>Creates the handler.</summary>
    public ObservabilityExceptionHandler(
        ILogger<ObservabilityExceptionHandler> logger, IHostEnvironment env, ObservabilityOptions options)
    {
        _logger = logger;
        _env = env;
        _options = options;
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var errorId = Guid.NewGuid().ToString();
        var correlationId = httpContext.Items[CorrelationIdMiddleware.HttpContextItemKey] as string;

        // The exception argument already carries the message, stack trace, and
        // inner exceptions to the sink — do NOT also interpolate
        // exception.Message into the template, which would log it twice and
        // widen the surface for leaking sensitive text.
        _logger.LogError(exception, "An unhandled exception has occurred: {ErrorId}", errorId);

        var problemDetails = new ProblemDetails
        {
            Title = "Server error occurred while processing your request.",
            Status = StatusCodes.Status500InternalServerError,
            Extensions = new Dictionary<string, object?>
            {
                ["ErrorId"] = errorId,
                ["CorrelationId"] = correlationId ?? string.Empty
            }
        };
        if (_env.IsDevelopment() || _options.IncludeExceptionDetailsInResponse)
        {
            problemDetails.Detail = exception.ToString();
        }

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken: cancellationToken);
        return true;
    }
}
