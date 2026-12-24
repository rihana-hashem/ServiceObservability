using global::Hangfire;
using global::Hangfire.Server;
using global::Hangfire.Storage;
using NSubstitute;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ServiceObservability.Hangfire.Tests;

[Collection(SerilogStaticCollection.Name)]
public class CorrelationIdJobFilterTests
{
    private static PerformingContext NewPerformingContext()
    {
        var storage = Substitute.For<JobStorage>();
        var connection = Substitute.For<IStorageConnection>();
        var token = Substitute.For<IJobCancellationToken>();
        var method = typeof(JobMethods).GetMethod(nameof(JobMethods.Noop))!;
        var job = new global::Hangfire.Common.Job(method);
        var bj = new global::Hangfire.BackgroundJob("test-id", job, DateTime.UtcNow);
        return new PerformingContext(new PerformContext(storage, connection, bj, token));
    }

    private static PerformedContext NewPerformedContext(PerformingContext from)
    {
        var performed = new PerformedContext(new PerformContextStub(from), result: null, canceled: false, exception: null);
        foreach (var kvp in from.Items) performed.Items[kvp.Key] = kvp.Value;
        return performed;
    }

    [Fact]
    public void OnPerforming_pushes_correlation_into_LogContext_then_OnPerformed_pops_it()
    {
        var sink = new CapturingSink();
        Log.Logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(sink)
            .CreateLogger();

        try
        {
            var filter = new CorrelationIdJobFilter();
            var ctx = NewPerformingContext();

            filter.OnPerforming(ctx);
            Log.Information("inside-job");

            sink.Events.Should().ContainSingle().Which.Properties.Should().ContainKey(LogPropertyNames.CorrelationId);

            filter.OnPerformed(NewPerformedContext(ctx));

            sink.Events.Clear();
            Log.Information("after-job");
            sink.Events.Should().ContainSingle().Which.Properties.Should().NotContainKey(LogPropertyNames.CorrelationId);
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    [Fact]
    public void Two_sequential_jobs_get_different_correlation_ids()
    {
        var sink = new CapturingSink();
        Log.Logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(sink)
            .CreateLogger();

        try
        {
            var filter = new CorrelationIdJobFilter();

            var ctx1 = NewPerformingContext();
            filter.OnPerforming(ctx1);
            Log.Information("job-1");
            filter.OnPerformed(NewPerformedContext(ctx1));

            var ctx2 = NewPerformingContext();
            filter.OnPerforming(ctx2);
            Log.Information("job-2");
            filter.OnPerformed(NewPerformedContext(ctx2));

            sink.Events.Should().HaveCount(2);
            var cid1 = sink.Events[0].Properties[LogPropertyNames.CorrelationId].ToString();
            var cid2 = sink.Events[1].Properties[LogPropertyNames.CorrelationId].ToString();
            cid1.Should().NotBe(cid2);
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    [Fact]
    public void OnPerforming_exposes_the_id_to_the_accessor_and_OnPerformed_clears_it()
    {
        var filter = new CorrelationIdJobFilter();
        var ctx = NewPerformingContext();

        filter.OnPerforming(ctx);
        var during = CorrelationIdScope.Current;
        filter.OnPerformed(NewPerformedContext(ctx));

        during.Should().NotBeNullOrEmpty().And.HaveLength(32, because: "a job without a stored ID gets a Guid('N')");
        CorrelationIdScope.Current.Should().BeNull(because: "the ID must not leak into the next job on the same worker thread");
    }

    private sealed class PerformContextStub : PerformContext
    {
        public PerformContextStub(PerformContext source) : base(source) { }
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}

internal static class JobMethods
{
    public static void Noop() { }
}
