using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace ServiceObservability.Tests;

/// <summary>
/// Regression tests for the middleware-ordering fix in 1.0.1.
///
/// Prior to 1.0.1, <c>UseServiceObservability</c> registered
/// <c>UseExceptionHandler()</c> OUTSIDE <c>CorrelationIdMiddleware</c>, so the
/// CID's <c>LogContext</c> scope disposed before the exception handler logged
/// the failure. Unhandled-exception log entries lost the <c>CorrelationId</c>
/// property — defeating the whole point of the library.
///
/// These tests lock the ordering contract: any error log emitted while
/// handling an unhandled exception MUST be enriched with the CID.
/// </summary>
public class UnhandledExceptionCorrelationTests
{
    private static IHost BuildHost(CapturingSink sink)
    {
        var serilog = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .MinimumLevel.Debug()
            .WriteTo.Sink(sink)
            .CreateLogger();

        return new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer()
                   .ConfigureServices(services =>
                   {
                       services.AddServiceObservability();
                       services.AddSingleton<ILoggerFactory>(_ => new SerilogLoggerFactory(serilog, dispose: true));
                   })
                   .Configure(app =>
                   {
                       app.UseServiceObservability();
                       app.Run(_ => throw new InvalidOperationException("boom"));
                   });
            })
            .Start();
    }

    [Fact]
    public async Task Exception_handler_error_log_includes_correlation_id()
    {
        var sink = new CapturingSink();
        using var host = BuildHost(sink);

        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.Add("X-Correlation-ID", "trace-exc-001");

        var resp = await host.GetTestClient().SendAsync(req);

        resp.StatusCode.Should().Be(System.Net.HttpStatusCode.InternalServerError);

        // Every error-level entry emitted while handling the exception must
        // carry the CorrelationId. Prior to 1.0.1 this was missing because
        // the CID scope had already disposed.
        var errorEvents = sink.Events.Where(e => e.Level >= LogEventLevel.Error).ToList();
        errorEvents.Should().NotBeEmpty("at least the ObservabilityExceptionHandler entry is expected");

        foreach (var ev in errorEvents)
        {
            ev.Properties.Should().ContainKey(LogPropertyNames.CorrelationId,
                because: "CID must stay in LogContext scope for the lifetime of exception handling");
            ev.Properties[LogPropertyNames.CorrelationId].ToString().Trim('"')
                .Should().Be("trace-exc-001");
        }
    }

    [Fact]
    public async Task Problem_details_response_still_carries_correlation_id()
    {
        var sink = new CapturingSink();
        using var host = BuildHost(sink);

        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.Add("X-Correlation-ID", "trace-exc-002");

        var resp = await host.GetTestClient().SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();

        body.Should().Contain("\"CorrelationId\":\"trace-exc-002\"");
        resp.Headers.GetValues("X-Correlation-ID").Should().ContainSingle().Which.Should().Be("trace-exc-002");
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
