using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Net;
using global::Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using ServiceObservability.HttpClient;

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

                services.AddHttpClient(AccessorProbe.DownstreamClient)
                    .AddCorrelationPropagation()
                    .ConfigurePrimaryHttpMessageHandler(() => new RecordingHandler());

                services.AddHangfireServer(opts =>
                {
                    opts.WorkerCount = 2;
                    opts.SchedulePollingInterval = TimeSpan.FromSeconds(1);
                });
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

    [Fact]
    public async Task Overlapping_jobs_keep_their_request_id_and_retries_restore_it()
    {
        var services = _host!.Services;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var jobs = services.GetRequiredService<IBackgroundJobClient>();
        RetryProbe.Reset();

        string Enqueue(string correlationId, bool retry)
        {
            var context = new DefaultHttpContext();
            context.Items[CorrelationIdMiddleware.HttpContextItemKey] = correlationId;
            accessor.HttpContext = context;
            try
            {
                return jobs.Enqueue<RetryProbe>(job => job.Run(correlationId, retry));
            }
            finally
            {
                accessor.HttpContext = null;
            }
        }

        Enqueue("request-one", true);
        Enqueue("request-two", false);

        await RetryProbe.Completed.Task.WaitAsync(TimeSpan.FromSeconds(30));

        foreach (var entry in RetryProbe.Observed)
        {
            entry.Actual.Should().Be(entry.Expected);
        }

        RetryProbe.Observed.Count(entry => entry.Expected == "request-one").Should().Be(2);
        RetryProbe.Observed.Count(entry => entry.Expected == "request-two").Should().Be(1);
    }

    [Fact]
    public async Task Accessor_returns_the_jobs_correlation_id_during_execution()
    {
        AccessorProbe.Reset();

        EnqueueFromRequest<AccessorProbe>("accessor-request", probe => probe.ReadAccessor("accessor"));
        await AccessorProbe.WaitFor("accessor");

        AccessorProbe.Seen["accessor"].Should().Be("accessor-request");
    }

    [Fact]
    public async Task Outbound_requests_made_by_a_job_carry_the_correlation_header()
    {
        AccessorProbe.Reset();

        EnqueueFromRequest<AccessorProbe>("outbound-request", probe => probe.CallDownstream("outbound"));
        await AccessorProbe.WaitFor("outbound");

        AccessorProbe.Seen["outbound"].Should().Be("outbound-request",
            because: "the HttpClient handler reads the job's ID through ICorrelationIdAccessor");
    }

    [Fact]
    public async Task A_job_enqueued_by_a_job_inherits_its_parents_correlation_id()
    {
        AccessorProbe.Reset();

        EnqueueFromRequest<AccessorProbe>("parent-request", probe => probe.EnqueueChild("child"));
        await AccessorProbe.WaitFor("child");

        AccessorProbe.Seen["child"].Should().Be("parent-request");
    }

    /// <summary>Enqueues a job as if from inside an HTTP request carrying <paramref name="correlationId"/>.</summary>
    private string EnqueueFromRequest<T>(string correlationId, Expression<Func<T, Task>> job)
    {
        var services = _host!.Services;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var jobs = services.GetRequiredService<IBackgroundJobClient>();

        var context = new DefaultHttpContext();
        context.Items[CorrelationIdMiddleware.HttpContextItemKey] = correlationId;
        accessor.HttpContext = context;
        try
        {
            return jobs.Enqueue(job);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    /// <summary>
    /// Job that records what it sees, keyed by a label, so tests can assert on
    /// values observed inside the job.
    /// </summary>
    public class AccessorProbe
    {
        public const string DownstreamClient = "downstream-probe";

        private static readonly ConcurrentDictionary<string, TaskCompletionSource> Signals = new();
        public static ConcurrentDictionary<string, string?> Seen { get; } = new();

        private readonly ICorrelationIdAccessor _accessor;
        private readonly IHttpClientFactory _httpClients;
        private readonly IBackgroundJobClient _jobs;

        public AccessorProbe(ICorrelationIdAccessor accessor, IHttpClientFactory httpClients, IBackgroundJobClient jobs)
        {
            _accessor = accessor;
            _httpClients = httpClients;
            _jobs = jobs;
        }

        public static void Reset()
        {
            Seen.Clear();
            Signals.Clear();
        }

        public static Task WaitFor(string label) =>
            Signal(label).Task.WaitAsync(TimeSpan.FromSeconds(15));

        internal static void Record(string label, string? value)
        {
            Seen[label] = value;
            Signal(label).TrySetResult();
        }

        private static TaskCompletionSource Signal(string label) =>
            Signals.GetOrAdd(label, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        public async Task ReadAccessor(string label)
        {
            await Task.Yield();
            Record(label, _accessor.Current);
        }

        public async Task CallDownstream(string label)
        {
            var client = _httpClients.CreateClient(DownstreamClient);
            using var response = await client.GetAsync($"http://downstream.test/{label}");
        }

        public Task EnqueueChild(string childLabel)
        {
            _jobs.Enqueue<AccessorProbe>(probe => probe.ReadAccessor(childLabel));
            return Task.CompletedTask;
        }
    }

    /// <summary>Stands in for a downstream service and records the correlation header it receives.</summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var label = request.RequestUri!.AbsolutePath.Trim('/');
            var header = request.Headers.TryGetValues(new CorrelationIdOptions().HeaderName, out var values)
                ? values.SingleOrDefault()
                : null;
            AccessorProbe.Record(label, header);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    public class RetryProbe
    {
        private static TaskCompletionSource _bothStarted = NewSignal();
        private static int _started;
        private static int _attempts;
        public static TaskCompletionSource Completed { get; private set; } = NewSignal();
        public static ConcurrentQueue<(string Expected, string? Actual)> Observed { get; } = new();

        public static void Reset()
        {
            _bothStarted = NewSignal();
            Completed = NewSignal();
            _started = 0;
            _attempts = 0;
            Observed.Clear();
            Sink.Clear();
        }

        [AutomaticRetry(Attempts = 1, DelaysInSeconds = new[] { 0 })]
        public async Task Run(string expected, bool retry)
        {
            if (Interlocked.Increment(ref _started) >= 2)
            {
                _bothStarted.TrySetResult();
            }

            await _bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Log.Information("Retry probe for {ExpectedId}", expected);
            var log = Sink.Events.Last(e =>
                e.MessageTemplate.Text == "Retry probe for {ExpectedId}"
                && Equals(e.Properties["ExpectedId"], new ScalarValue(expected)));
            log.Properties.TryGetValue(LogPropertyNames.CorrelationId, out var actual);
            Observed.Enqueue((expected, (actual as ScalarValue)?.Value as string));

            if (retry && Interlocked.Increment(ref _attempts) == 1)
            {
                throw new InvalidOperationException("Retry probe");
            }

            if (Observed.Count == 3)
            {
                Completed.TrySetResult();
            }
        }

        private static TaskCompletionSource NewSignal() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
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
