using Microsoft.AspNetCore.Http;

namespace ServiceObservability;

/// <summary>
/// Default <see cref="ICorrelationIdAccessor"/>: an active
/// <see cref="CorrelationIdScope"/> wins, because it is the more specific
/// context; otherwise the ID stored on the current request by
/// <see cref="CorrelationIdMiddleware"/> is used.
/// </summary>
internal sealed class HttpContextCorrelationIdAccessor(IHttpContextAccessor httpContextAccessor)
    : ICorrelationIdAccessor
{
    public string? Current
    {
        get
        {
            var scoped = CorrelationIdScope.Current;
            if (scoped is not null) return scoped;

            var ctx = httpContextAccessor.HttpContext;
            if (ctx is null) return null;
            return ctx.Items.TryGetValue(CorrelationIdMiddleware.HttpContextItemKey, out var v)
                ? v as string
                : null;
        }
    }
}
