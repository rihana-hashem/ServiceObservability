using Microsoft.AspNetCore.Http;

namespace ServiceObservability;

internal sealed class HttpContextCorrelationIdAccessor(IHttpContextAccessor httpContextAccessor)
    : ICorrelationIdAccessor
{
    public string? Current
    {
        get
        {
            var ctx = httpContextAccessor.HttpContext;
            if (ctx is null) return null;
            return ctx.Items.TryGetValue(CorrelationIdMiddleware.HttpContextItemKey, out var v)
                ? v as string
                : null;
        }
    }
}
