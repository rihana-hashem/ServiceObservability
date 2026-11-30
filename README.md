# ServiceObservability

A reusable observability layer for .NET services. It consolidates
correlation-ID propagation, opinionated Serilog defaults, Hangfire job
correlation, and outbound `HttpClient` propagation into four packages, so
every service logs the same way.

## Packages

| Package | Purpose |
| --- | --- |
| `ServiceObservability` | Core: correlation ID middleware, `IExceptionHandler`, sensitive-data attributes, log property name constants, DI entry point. |
| `ServiceObservability.Serilog` | Host integration with default enrichers, sensitive-data redaction, and bundled sinks (Console, Elasticsearch, Sentry). |
| `ServiceObservability.Hangfire` | Server job filter that scopes a fresh correlation ID into the logs of every job execution. |
| `ServiceObservability.HttpClient` | `DelegatingHandler` that copies the current correlation ID onto outbound requests. |

All packages target .NET 10 (`net10.0`). The `.Serilog`, `.Hangfire` and
`.HttpClient` packages depend on the core package, which NuGet restores
automatically.

## Installation

The packages are published to the GitHub Packages NuGet feed of
`rihana-hashem`.

1. Create a GitHub personal access token (classic) with the `read:packages`
   scope.
2. Add the feed once per machine (or per CI agent):

   ```powershell
   dotnet nuget add source "https://nuget.pkg.github.com/rihana-hashem/index.json" `
     --name github-serviceobservability `
     --username <your-github-username> `
     --password <your-token> `
     --store-password-in-clear-text
   ```

   Alternatively, commit a `nuget.config` that lists the feed and supply the
   credentials through an environment variable or your CI secret store —
   never commit the token itself.

3. Reference the packages you need:

   ```powershell
   dotnet add package ServiceObservability
   dotnet add package ServiceObservability.Serilog
   dotnet add package ServiceObservability.Hangfire
   dotnet add package ServiceObservability.HttpClient
   ```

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

The middleware honours an inbound `X-Correlation-ID`, generates one when it is
missing or longer than `MaxLength`, stores it on
`HttpContext.Items["CorrelationId"]`, echoes it on the response, and pushes it
into the Serilog `LogContext` for the duration of the request.

`UseServiceObservability` registers the correlation middleware *outside*
`UseExceptionHandler`, so unhandled-exception logs carry the `CorrelationId`
too. Call it as early in the pipeline as possible.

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

Default enrichers: `FromLogContext`, `MachineName`, `ThreadId`,
`ApplicationName`, and `Environment`.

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
`LogContext` for the lifetime of the job. The ID is generated independently of
the request that enqueued the job, and each retry attempt gets a new one.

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
`UseServiceObservabilitySerilog`. No wiring is required — the destructuring
policy and the free-text scrubber are applied automatically and read from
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

The attributes are defined in the core package and interpreted by the Serilog
integration, so application DTOs never reference the redaction engine.

> **Limits.** Property-name masking applies only to destructured objects
> (`{@object}`); a scalar argument such as `{Password}` is checked only by the
> free-text patterns. Free-text scrubbing rewrites string *property* values; it
> does not rewrite literal text baked into a message template, nor the rendered
> body of a logged `Exception`. Pass sensitive values as structured properties
> and keep them out of exception messages. To turn redaction off, set
> `opts.Redaction.Enabled = false` (or just `ScrubFreeText = false`).

## Exception handling

`ObservabilityExceptionHandler` logs the exception with a generated `ErrorId`
and returns RFC 7807 `ProblemDetails` carrying `ErrorId` and `CorrelationId`
extensions. Full exception detail is included in the response body only in
Development; set `opts.IncludeExceptionDetailsInResponse = true` to opt in
elsewhere (don't, in environments touching real data). Set
`opts.RegisterExceptionHandler = false` to use your own handler.

## Sample

See [`samples/SampleApi`](./samples/SampleApi) for a minimal ASP.NET Core 10
app that wires Serilog, Hangfire, and outbound HttpClient propagation together
end-to-end. The sample uses project references so it always builds against the
current source.

## Local development

Install the .NET 10 SDK, which includes the required ASP.NET Core runtime.

```powershell
dotnet build ServiceObservability.slnx
dotnet test ServiceObservability.slnx
dotnet run --project samples/SampleApi/SampleApi.csproj
```

## Versioning and releases

The packages follow [Semantic Versioning](https://semver.org/) and are always
released together with the same version number. The version lives in
`Directory.Build.props`; changes are recorded in [`CHANGELOG.md`](./CHANGELOG.md).
Pushing a tag `vX.Y.Z` that matches that version builds, tests, packs, and
publishes the packages from the tagged commit.
