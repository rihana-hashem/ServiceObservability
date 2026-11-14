using ServiceObservability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Context;
using Serilog.Core;
using Serilog.Events;

namespace ServiceObservability.Tests;

public class CorrelationIdMiddlewareTests
{
    private static IHost BuildHost(
        Action<HttpContext> endpoint,
        Action<CorrelationIdOptions>? configure = null)
    {
        return new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer()
                   .ConfigureServices(services =>
                   {
                       var options = new CorrelationIdOptions();
                       configure?.Invoke(options);
                       services.AddSingleton<IOptions<CorrelationIdOptions>>(
                           new OptionsWrapper<CorrelationIdOptions>(options));
                   })
                   .Configure(app =>
                   {
                       app.UseMiddleware<CorrelationIdMiddleware>();
                       app.Run(ctx =>
                       {
                           endpoint(ctx);
                           return Task.CompletedTask;
                       });
                   });
            })
            .Start();
    }

    [Fact]
    public async Task Honors_existing_correlation_header()
    {
        string? observed = null;
        using var host = BuildHost(ctx => observed = ctx.Items[CorrelationIdMiddleware.HttpContextItemKey] as string);

        var client = host.GetTestClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.Add("X-Correlation-ID", "abc-123");

        var resp = await client.SendAsync(req);

        observed.Should().Be("abc-123");
        resp.Headers.GetValues("X-Correlation-ID").Should().ContainSingle().Which.Should().Be("abc-123");
    }

    [Fact]
    public async Task Generates_when_header_missing()
    {
        string? observed = null;
        using var host = BuildHost(ctx => observed = ctx.Items[CorrelationIdMiddleware.HttpContextItemKey] as string);

        var resp = await host.GetTestClient().GetAsync("/");

        observed.Should().NotBeNullOrEmpty();
        resp.Headers.GetValues("X-Correlation-ID").Should().ContainSingle().Which.Should().Be(observed);
    }

    [Fact]
    public async Task Rejects_too_long_header_and_falls_back_to_generator()
    {
        string? observed = null;
        using var host = BuildHost(
            ctx => observed = ctx.Items[CorrelationIdMiddleware.HttpContextItemKey] as string,
            o =>
            {
                o.MaxLength = 8;
                o.Generator = () => "GEN-FALLBACK";
            });

        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.Add("X-Correlation-ID", "way-too-long-value");
        await host.GetTestClient().SendAsync(req);

        observed.Should().Be("GEN-FALLBACK");
    }

    [Fact]
    public async Task Does_not_echo_when_disabled()
    {
        using var host = BuildHost(_ => { }, o => o.EchoOnResponse = false);

        var resp = await host.GetTestClient().GetAsync("/");

        resp.Headers.Contains("X-Correlation-ID").Should().BeFalse();
    }

    [Fact]
    public async Task Pushes_correlation_into_LogContext()
    {
        var sink = new CapturingSink();
        Log.Logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(sink)
            .CreateLogger();

        try
        {
            using var host = BuildHost(_ => Log.Information("hello"));
            var req = new HttpRequestMessage(HttpMethod.Get, "/");
            req.Headers.Add("X-Correlation-ID", "trace-xyz");
            await host.GetTestClient().SendAsync(req);

            var entry = sink.Events.Should().ContainSingle().Subject;
            entry.Properties.Should().ContainKey(LogPropertyNames.CorrelationId);
            entry.Properties[LogPropertyNames.CorrelationId].ToString().Trim('"').Should().Be("trace-xyz");
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    [Fact]
    public async Task Honors_custom_header_name()
    {
        string? observed = null;
        using var host = BuildHost(
            ctx => observed = ctx.Items[CorrelationIdMiddleware.HttpContextItemKey] as string,
            o => o.HeaderName = "X-My-Trace");

        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.Add("X-My-Trace", "custom-id");
        var resp = await host.GetTestClient().SendAsync(req);

        observed.Should().Be("custom-id");
        resp.Headers.GetValues("X-My-Trace").Should().ContainSingle().Which.Should().Be("custom-id");
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
