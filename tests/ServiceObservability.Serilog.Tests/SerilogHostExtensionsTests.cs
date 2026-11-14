using System.Collections.Generic;
using ServiceObservability;
using ServiceObservability.Serilog;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ServiceObservability.Serilog.Tests;

public class SerilogHostExtensionsTests
{
    private static (IHost host, CapturingSink sink) BuildHost(Dictionary<string, string?>? appsettings = null)
    {
        var sink = new CapturingSink();

        var host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration(c => c.AddInMemoryCollection(appsettings ?? new()))
            .UseServiceObservabilitySerilog((ctx, cfg) => cfg.WriteTo.Sink(sink))
            .Build();

        return (host, sink);
    }

    [Fact]
    public void Applies_default_enrichers()
    {
        var (host, sink) = BuildHost();
        try
        {
            var logger = host.Services.GetRequiredService<ILogger<SerilogHostExtensionsTests>>();
            logger.LogInformation("hello");

            var entry = sink.Events.Should().ContainSingle().Subject;
            entry.Properties.Should().ContainKey("MachineName");
            entry.Properties.Should().ContainKey("ThreadId");
            entry.Properties.Should().ContainKey(LogPropertyNames.ApplicationName);
            entry.Properties.Should().ContainKey(LogPropertyNames.Environment);
        }
        finally
        {
            host.Dispose();
            Log.CloseAndFlush();
        }
    }

    [Fact]
    public void Reads_minimum_level_from_configuration()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Serilog:MinimumLevel:Default"] = "Warning"
        };
        var (host, sink) = BuildHost(settings);
        try
        {
            var logger = host.Services.GetRequiredService<ILogger<SerilogHostExtensionsTests>>();
            logger.LogInformation("info-should-be-filtered");
            logger.LogWarning("warning-should-pass");

            sink.Events.Should().ContainSingle()
                .Which.MessageTemplate.Text.Should().Be("warning-should-pass");
        }
        finally
        {
            host.Dispose();
            Log.CloseAndFlush();
        }
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
