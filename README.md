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
| `ServiceObservability.Hangfire` | Job filter that carries the enqueuing request's correlation ID into the job — its logs, outbound calls and child jobs — including retries. |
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

When a job is created, the filter stores the current correlation ID as a job
parameter. Every execution attempt, including automatic retries, runs under
that ID, so the job carries the correlation ID of the request that enqueued it:

- its log events have the `CorrelationId` property;
- `ICorrelationIdAccessor.Current` returns it, so outbound `HttpClient` calls
  made with `AddCorrelationPropagation()` send the header;
- jobs it enqueues inherit the same ID.

Jobs running at the same time keep their own IDs.

A job created with no correlation ID available, such as a recurring job or
one enqueued outside an HTTP request, gets a fresh ID for each execution.

> Register the filter from DI as shown above. A filter created with
> `new CorrelationIdJobFilter()` has no `ICorrelationIdAccessor`, so it cannot
> capture the ID of an HTTP request when a job is enqueued.

### Other background work

For work that runs outside both an HTTP request and Hangfire — a message
consumer, a hosted service loop — run it inside a `CorrelationIdScope`:

```csharp
using (CorrelationIdScope.Begin(message.CorrelationId))
{
    await handler.HandleAsync(message);
}
```

Inside the scope, log events carry the ID and `ICorrelationIdAccessor.Current`
returns it, so outbound calls and enqueued jobs propagate it too. An active
scope takes precedence over the HTTP request's ID. Scopes can be nested;
disposing one restores the previous ID.

### HttpClient

```csharp
builder.Services
    .AddHttpClient("downstream")
    .AddCorrelationPropagation();
```

The handler copies the current correlation ID from `ICorrelationIdAccessor`
onto every outbound request — inside an HTTP request, a Hangfire job, or a
`CorrelationIdScope`. If the caller set the header explicitly, the handler
leaves it alone.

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

## License

Licensed under the [MIT License](./LICENSE). You may use, modify and
distribute the code, including commercially, as long as the copyright notice
and license text are kept with it.
