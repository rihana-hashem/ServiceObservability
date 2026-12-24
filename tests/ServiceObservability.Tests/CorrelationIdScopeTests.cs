using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ServiceObservability.Tests;

public class CorrelationIdScopeTests
{
    [Fact]
    public void Begin_sets_Current_and_Dispose_clears_it()
    {
        CorrelationIdScope.Current.Should().BeNull();

        using (CorrelationIdScope.Begin("job-1"))
        {
            CorrelationIdScope.Current.Should().Be("job-1");
        }

        CorrelationIdScope.Current.Should().BeNull();
    }

    [Fact]
    public void Nested_scopes_restore_the_outer_id()
    {
        using (CorrelationIdScope.Begin("outer"))
        {
            using (CorrelationIdScope.Begin("inner"))
            {
                CorrelationIdScope.Current.Should().Be("inner");
            }

            CorrelationIdScope.Current.Should().Be("outer");
        }
    }

    [Fact]
    public void Disposing_twice_does_not_disturb_the_outer_scope()
    {
        using var outer = CorrelationIdScope.Begin("outer");
        var inner = CorrelationIdScope.Begin("inner");

        inner.Dispose();
        inner.Dispose();

        CorrelationIdScope.Current.Should().Be("outer");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Begin_rejects_empty_ids(string? correlationId)
    {
        var act = () => CorrelationIdScope.Begin(correlationId!);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Current_flows_into_awaited_code()
    {
        using (CorrelationIdScope.Begin("flowing"))
        {
            await Task.Yield();
            var seen = await Task.Run(() => CorrelationIdScope.Current);
            seen.Should().Be("flowing");
        }
    }

    [Fact]
    public async Task Concurrent_flows_keep_their_own_ids()
    {
        async Task<string?> RunUnder(string id)
        {
            using (CorrelationIdScope.Begin(id))
            {
                await Task.Delay(20);
                return CorrelationIdScope.Current;
            }
        }

        var results = await Task.WhenAll(RunUnder("a"), RunUnder("b"));

        results.Should().Equal("a", "b");
        CorrelationIdScope.Current.Should().BeNull();
    }

    [Fact]
    public void Accessor_returns_the_scope_id_when_there_is_no_request()
    {
        var accessor = NewAccessor(out _);

        using (CorrelationIdScope.Begin("from-scope"))
        {
            accessor.Current.Should().Be("from-scope");
        }

        accessor.Current.Should().BeNull();
    }

    [Fact]
    public void Accessor_prefers_an_active_scope_over_the_request()
    {
        var accessor = NewAccessor(out var httpAccessor);
        var ctx = new DefaultHttpContext();
        ctx.Items[CorrelationIdMiddleware.HttpContextItemKey] = "from-request";
        httpAccessor.HttpContext = ctx;

        using (CorrelationIdScope.Begin("from-scope"))
        {
            accessor.Current.Should().Be("from-scope");
        }

        accessor.Current.Should().Be("from-request");
        httpAccessor.HttpContext = null;
    }

    [Fact]
    public void Begin_pushes_the_id_into_the_log_context()
    {
        var sink = new CapturingSink();
        using var logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(sink)
            .CreateLogger();

        using (CorrelationIdScope.Begin("logged"))
        {
            logger.Information("inside");
        }

        logger.Information("outside");

        sink.Events[0].Properties[LogPropertyNames.CorrelationId]
            .Should().Be(new ScalarValue("logged"));
        sink.Events[1].Properties.Should().NotContainKey(LogPropertyNames.CorrelationId);
    }

    private static ICorrelationIdAccessor NewAccessor(out IHttpContextAccessor httpAccessor)
    {
        var services = new ServiceCollection();
        services.AddServiceObservability();
        var sp = services.BuildServiceProvider();
        httpAccessor = sp.GetRequiredService<IHttpContextAccessor>();
        return sp.GetRequiredService<ICorrelationIdAccessor>();
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
