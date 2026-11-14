using System.Collections.Concurrent;
using ServiceObservability;
using ServiceObservability.Hangfire;
using global::Hangfire;
using global::Hangfire.InMemory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace ServiceObservability.Hangfire.Tests;

/// <summary>
/// End-to-end Hangfire test using a real <c>BackgroundJobServer</c> and
/// <c>InMemoryStorage</c>. Validates that the correlation ID set in
/// <see cref="CorrelationIdJobFilter.OnPerforming"/> actually reaches the
/// job's logger output — i.e. the AsyncLocal flow from filter to job
/// execution is intact.
///
/// Filed against the report:
///   "Hangfire IServerFilter pushes CorrelationId via LogContext but
///    AsyncLocal does not flow into the job invocation"
/// </summary>
[Collection(SerilogStaticCollection.Name)]
public class HangfireIntegrationTests : IAsyncLifetime
{
    private static readonly CapturingSink Sink = new();
    private IHost? _host;

    public async Task InitializeAsync()
    {
        Log.Logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .MinimumLevel.Debug()
            .WriteTo.Sink(Sink)
            .CreateLogger();

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(lb =>
            {
                lb.ClearProviders();
                lb.AddProvider(new SerilogLoggerProvider(Log.Logger, dispose: false));
            })
            .ConfigureServices(services =>
            {
                services.AddServiceObservability().AddHangfireCorrelation();

                services.AddHangfire((sp, cfg) => cfg
                    .UseInMemoryStorage()
                    .UseFilter(sp.GetRequiredService<CorrelationIdJobFilter>()));

                services.AddHangfireServer(opts => opts.WorkerCount = 1);
            })
            .Build();

        await _host.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_host is not null) await _host.StopAsync();
        _host?.Dispose();
        Log.CloseAndFlush();
    }

    [Fact]
    public async Task Job_log_lines_carry_a_correlation_id()
    {
        Sink.Clear();
        ProbeJob.Reset();

        var jobs = _host!.Services.GetRequiredService<IBackgroundJobClient>();
        jobs.Enqueue<ProbeJob>(j => j.Run());

        var executed = await ProbeJob.Completed.Task.WaitAsync(TimeSpan.FromSeconds(15));
        executed.Should().BeTrue("the job should run within the timeout");

        // Diagnostic: dump everything we captured.
        var allMessages = Sink.Events.Select(e => e.MessageTemplate.Text).ToList();
        var diagnosticDump = string.Join("\n  - ", allMessages.Prepend("Captured messages:"));

        // Find the log line emitted from inside the job body.
        var jobLogs = Sink.Events
            .Where(e => e.MessageTemplate.Text == ProbeJob.LogMessage)
            .ToList();

        jobLogs.Should().NotBeEmpty("the job logged at least once.\n" + diagnosticDump);

        foreach (var ev in jobLogs)
        {
            ev.Properties.Should().ContainKey(LogPropertyNames.CorrelationId,
                because: "the IServerFilter pushed a CID into LogContext that should flow to the job's async execution");
            var cid = ev.Properties[LogPropertyNames.CorrelationId].ToString().Trim('"');
            cid.Should().NotBeNullOrEmpty();
            cid.Length.Should().Be(32, because: "Guid('N') format");
        }
    }

    [Fact]
    public async Task Two_sequential_jobs_get_different_correlation_ids()
    {
        Sink.Clear();
        ProbeJob.Reset();

        var jobs = _host!.Services.GetRequiredService<IBackgroundJobClient>();
        jobs.Enqueue<ProbeJob>(j => j.Run());
        await ProbeJob.Completed.Task.WaitAsync(TimeSpan.FromSeconds(15));

        ProbeJob.Reset();
        jobs.Enqueue<ProbeJob>(j => j.Run());
        await ProbeJob.Completed.Task.WaitAsync(TimeSpan.FromSeconds(15));

        var jobLogs = Sink.Events
            .Where(e => e.MessageTemplate.Text == ProbeJob.LogMessage
                     && e.Properties.ContainsKey(LogPropertyNames.CorrelationId))
            .Select(e => e.Properties[LogPropertyNames.CorrelationId].ToString().Trim('"'))
            .Distinct()
            .ToList();

        jobLogs.Should().HaveCountGreaterThanOrEqualTo(2,
            because: "each job execution should emit at least one log line with its own CID");
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> EventQueue { get; } = new();
        public IEnumerable<LogEvent> Events => EventQueue;
        public void Emit(LogEvent logEvent) => EventQueue.Enqueue(logEvent);
        public void Clear() => EventQueue.Clear();
    }

    public class ProbeJob
    {
        public const string LogMessage = "ProbeJob ran";
        public static TaskCompletionSource<bool> Completed { get; private set; } = new();

        public static void Reset() => Completed = new TaskCompletionSource<bool>();

        private readonly ILogger<ProbeJob> _logger;
        public ProbeJob(ILogger<ProbeJob> logger) => _logger = logger;

        public async Task Run()
        {
            // Crosses an async boundary BEFORE logging, then again after,
            // matching the user's "ExecuteAsync" repro where the very first
            // log line allegedly lacked CorrelationId.
            await Task.Yield();
            _logger.LogInformation(LogMessage);
            await Task.Delay(5);
            _logger.LogInformation(LogMessage + " (post-await)");
            Completed.TrySetResult(true);
        }
    }
}
