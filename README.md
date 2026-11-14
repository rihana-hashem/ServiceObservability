# ServiceObservability

A reusable observability layer for .NET services. Consolidates
correlation-ID propagation, opinionated Serilog defaults, Hangfire job
correlation, and outbound `HttpClient` propagation into four libraries for consistent logging across services.

## Libraries

| Library | Purpose |
| --- | --- |
| `ServiceObservability` | Core: correlation ID middleware, `IExceptionHandler`, log property name constants, DI entry point. |
| `ServiceObservability.Serilog` | Host integration with default enrichers and bundled sinks (Console, Elasticsearch, Sentry). |
| `ServiceObservability.Hangfire` | `IServerFilter` that scopes a fresh correlation ID into every job execution. |
| `ServiceObservability.HttpClient` | `DelegatingHandler` that copies the current correlation ID onto outbound requests. |

All four libraries target .NET 10 (net10.0). Reference the projects directly to use them in your application. See the sample project for project references and configuration.

## Minimal usage

### Core (correlation ID + global exception handling)

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddServiceObservability(opts =>
{
    opts.Correlation.HeaderName = "X-Correlation-ID";
});

var app = builder.Build();

app.UseServiceObservability();   // adds CorrelationIdMiddleware + UseExceptionHandler
app.MapGet("/ping", () => "pong");
app.Run();
```

The middleware honours an inbound `X-Correlation-ID`, generates one when
missing, stashes it on `HttpContext.Items["CorrelationId"]`, echoes it on
the response, and pushes it into the Serilog `LogContext` for the duration
of the request.

### Serilog

```csharp
builder.Host.UseServiceObservabilitySerilog();
```

Apps still own their `appsettings.json` Serilog section — the library reads
from configuration first and applies defaults afterwards. Explicit
configuration wins over the defaults.

```jsonc
{
  "Serilog": {
    "MinimumLevel": { "Default": "Information" },
    "WriteTo": [ { "Name": "Console" } ]
  }
}
```

### Hangfire

```csharp
builder.Services
    .AddServiceObservability()
    .AddHangfireCorrelation();

builder.Services.AddHangfire((sp, cfg) => cfg
    .UseSqlServerStorage(connectionString)
    .UseFilter(sp.GetRequiredService<CorrelationIdJobFilter>()));
builder.Services.AddHangfireServer();
```

Each job execution gets a fresh correlation ID, scoped into the Serilog
`LogContext` for the lifetime of the job. The job correlation ID is generated independently of the enqueuing request.

### HttpClient

```csharp
builder.Services
    .AddHttpClient("downstream")
    .AddCorrelationPropagation();
```

The handler copies the current correlation ID from `ICorrelationIdAccessor`
onto every outbound request. If the caller set the header explicitly, the
handler leaves it alone.

## Sensitive-data redaction

Keeping PII and secrets out of logs is **on by default** when you use
`UseServiceObservabilitySerilog`. No wiring is required — the destructuring policy and the
free-text scrubber are applied automatically and read from
`ObservabilityOptions.Redaction`.

Two layers work together:

**1. Attribute / property-name masking** (when an object is destructured with
`{@object}`):

```csharp
public class PaymentRequest
{
    public string PassengerName { get; set; }   // logged as-is

    [SensitiveData(ShowLast = 4)]               // -> "***1111"
    public string CardNumber { get; set; }

    [NotLogged]                                 // dropped entirely
    public string Cvv { get; set; }
}

logger.LogInformation("Processing {@Payment}", payment);
```

Properties whose name matches the seeded `MaskedPropertyNames` set (`password`,
`authorization`, `token`, `secret`, `apikey`, `cookie`, `ssn`, `cardnumber`,
`cvv`, `pan`, `iban`, …) are masked even without an attribute. Add your domain
names:

```csharp
builder.Services.AddServiceObservability(opts =>
{
    opts.Redaction.MaskedPropertyNames.Add("pnr");
    opts.Redaction.MaskedPropertyNames.Add("passport");
});
```

**2. Free-text scrubbing** (the safety net) catches values that reached a
message template as a plain argument rather than through an annotated object —
emails, **Luhn-validated** card numbers, and IBANs out of the box:

```csharp
logger.LogInformation("login for {User}", "sample@example.com");
// -> login for "***REDACTED***"
```

Add domain patterns via `opts.Redaction.AdditionalScrubPatterns`.

The attributes are defined in the core library and interpreted by the Serilog integration.

> **Limits.** Free-text scrubbing rewrites string *property* values. It does
> not rewrite literal text baked into a message template, nor the rendered body
> of a logged `Exception`. Pass sensitive values as structured properties and
> keep them out of exception messages. To turn the layer off, set
> `opts.Redaction.Enabled = false` (or just `ScrubFreeText = false`).

`ObservabilityExceptionHandler` only returns full exception detail in the response body
in Development; set `opts.IncludeExceptionDetailsInResponse = true` to opt in
elsewhere (don't, in environments touching real data).

## Sample

See [`samples/SampleApi`](./samples/SampleApi) for a minimal ASP.NET Core 10
app that wires Serilog, Hangfire, and outbound HttpClient propagation
together end-to-end.

## Local development

Install the .NET 10 SDK, which includes the required ASP.NET Core runtime.

```powershell
dotnet build ServiceObservability.slnx
dotnet test ServiceObservability.slnx
dotnet run --project samples/SampleApi/SampleApi.csproj
```
