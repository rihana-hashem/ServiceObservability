using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Serilog.Context;

namespace ServiceObservability;

/// <summary>
/// Resolves a correlation ID for each inbound request — accepting a valid
/// header value when present, otherwise generating one — stores it on
/// <c>HttpContext.Items</c>, optionally echoes it back on the response, and
/// pushes it into the Serilog <see cref="LogContext"/> for the lifetime of
/// the request.
/// </summary>
public class CorrelationIdMiddleware
{
    /// <summary>Key used to stash the correlation ID on <c>HttpContext.Items</c>.</summary>
    public const string HttpContextItemKey = "CorrelationId";

    private readonly RequestDelegate _next;
    private readonly CorrelationIdOptions _options;

    /// <summary>Creates the middleware.</summary>
    public CorrelationIdMiddleware(RequestDelegate next, IOptions<CorrelationIdOptions> options)
    {
        _next = next;
        _options = options.Value;
    }

    /// <summary>Runs the middleware for a single request.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(context);
        context.Items[HttpContextItemKey] = correlationId;

        if (_options.EchoOnResponse)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[_options.HeaderName] = correlationId;
                return Task.CompletedTask;
            });
        }

        using (LogContext.PushProperty(LogPropertyNames.CorrelationId, correlationId))
        {
            await _next(context);
        }
    }

    private string ResolveCorrelationId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(_options.HeaderName, out var values))
        {
            var candidate = values.ToString().Trim();
            if (!string.IsNullOrEmpty(candidate) && candidate.Length <= _options.MaxLength)
                return candidate;
        }
        return _options.Generator();
    }
}
