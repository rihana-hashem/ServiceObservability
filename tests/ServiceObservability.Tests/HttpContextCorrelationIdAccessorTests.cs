using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceObservability.Tests;

public class HttpContextCorrelationIdAccessorTests
{
    [Fact]
    public void Returns_value_from_HttpContext_Items()
    {
        var services = new ServiceCollection();
        services.AddServiceObservability();
        var sp = services.BuildServiceProvider();

        var httpAccessor = sp.GetRequiredService<IHttpContextAccessor>();
        var cidAccessor = sp.GetRequiredService<ICorrelationIdAccessor>();

        var ctx = new DefaultHttpContext();
        ctx.Items[CorrelationIdMiddleware.HttpContextItemKey] = "abc";
        httpAccessor.HttpContext = ctx;

        cidAccessor.Current.Should().Be("abc");
    }

    [Fact]
    public void Returns_null_when_no_HttpContext()
    {
        var services = new ServiceCollection();
        services.AddServiceObservability();
        var sp = services.BuildServiceProvider();

        var cidAccessor = sp.GetRequiredService<ICorrelationIdAccessor>();
        cidAccessor.Current.Should().BeNull();
    }

    [Fact]
    public void Returns_null_when_HttpContext_has_no_correlation()
    {
        var services = new ServiceCollection();
        services.AddServiceObservability();
        var sp = services.BuildServiceProvider();

        var httpAccessor = sp.GetRequiredService<IHttpContextAccessor>();
        httpAccessor.HttpContext = new DefaultHttpContext();

        sp.GetRequiredService<ICorrelationIdAccessor>().Current.Should().BeNull();
    }
}
