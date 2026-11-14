using ServiceObservability;
using ServiceObservability.Hangfire;
using ServiceObservability.HttpClient;
using ServiceObservability.Serilog;
using Hangfire;
using Hangfire.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseServiceObservabilitySerilog();

builder.Services
    .AddServiceObservability()
    .AddHangfireCorrelation();

builder.Services.AddHangfire((sp, cfg) => cfg
    .UseInMemoryStorage()
    .UseFilter(sp.GetRequiredService<CorrelationIdJobFilter>()));
builder.Services.AddHangfireServer();

builder.Services
    .AddHttpClient("downstream", c => c.BaseAddress = new Uri("https://example.org/"))
    .AddCorrelationPropagation();

var app = builder.Build();

app.UseServiceObservability();

app.MapGet("/ping", async (
    IHttpClientFactory httpFactory,
    IBackgroundJobClient jobs,
    ILogger<Program> logger,
    ICorrelationIdAccessor cid) =>
{
    logger.LogInformation("Ping received with correlation {CorrelationId}", cid.Current);

    var client = httpFactory.CreateClient("downstream");
    using var resp = await client.GetAsync("/", HttpCompletionOption.ResponseHeadersRead);

    var jobId = jobs.Enqueue<SampleJob>(j => j.Run());

    return Results.Ok(new
    {
        correlationId = cid.Current,
        downstreamStatus = (int)resp.StatusCode,
        enqueuedJobId = jobId
    });
});

app.Run();

public class SampleJob
{
    private readonly ILogger<SampleJob> _logger;
    public SampleJob(ILogger<SampleJob> logger) => _logger = logger;

    public Task Run()
    {
        _logger.LogInformation("SampleJob executing");
        return Task.CompletedTask;
    }
}
