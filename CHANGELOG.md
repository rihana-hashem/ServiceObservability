# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The project is now licensed under the MIT License (`LICENSE` in the
  repository root), and every package declares it in its metadata
  (`PackageLicenseExpression`). Packages 1.0.0 and 1.1.0 were published
  without a license.

## 1.1.0 - 2026-12-23

### Added

- `CorrelationIdScope` (core) — `CorrelationIdScope.Begin(id)` runs a block of
  code under a correlation ID outside an HTTP request, such as a message
  consumer. Inside the scope, log events carry the ID and
  `ICorrelationIdAccessor.Current` returns it. Scopes nest and flow with
  `async`/`await`.

### Changed

- **Hangfire jobs now inherit the request's correlation ID.**
  `CorrelationIdJobFilter` is now also an `IClientFilter`: when a job is
  created, it stores the current correlation ID as a job parameter, and every
  execution attempt, including retries, runs inside a `CorrelationIdScope` for
  that ID. The job's log events, its outbound `HttpClient` calls and the jobs
  it enqueues all carry the ID. Jobs created with no correlation ID available
  get a fresh ID per execution, as before.
  - **Upgrade note:** in 1.0.0 every job execution had its own correlation ID.
    Log searches or dashboards that relied on job IDs being unique per
    execution should now group by job ID instead.
  - The filter must be resolved from DI (`sp.GetRequiredService<CorrelationIdJobFilter>()`)
    to capture the ID of an HTTP request; a filter created with
    `new CorrelationIdJobFilter()` can't.
- `ICorrelationIdAccessor.Current` now returns the ID of the active
  `CorrelationIdScope` when there is one (for example inside a Hangfire job),
  and otherwise the HTTP request's ID. It previously returned `null` outside
  HTTP requests.

## 1.0.0 - 2026-11-30

First public release. All packages target `net10.0`; `Nullable` and
`ImplicitUsings` are enabled, warnings are treated as errors, and every public
type carries XML documentation.

### Added

- `ServiceObservability` (core)
  - `CorrelationIdMiddleware` — accepts an inbound `X-Correlation-ID`
    (configurable header name, max length, generator, and response echo) or
    generates one, stores it on `HttpContext.Items["CorrelationId"]`, and pushes
    it into the Serilog `LogContext` for the request.
  - `ObservabilityExceptionHandler` — `IExceptionHandler` that logs with a
    generated `ErrorId` and returns RFC 7807 `ProblemDetails` with `ErrorId`
    and `CorrelationId` extensions. Exception detail appears in the response
    body only in Development, or when
    `ObservabilityOptions.IncludeExceptionDetailsInResponse` is set.
  - `AddServiceObservability(...)` / `UseServiceObservability()` entry points.
    The correlation middleware is registered outside `UseExceptionHandler()`
    so unhandled-exception logs carry the `CorrelationId`.
  - `ICorrelationIdAccessor` — DI-friendly access to the current correlation ID.
  - `LogScopeExtensions.BeginScope((string, object?)[])` — log scope helper
    that filters out null and empty values.
  - `LogPropertyNames` — canonical names for `CorrelationId`, `UserId`,
    `UserEmail`, `RequestName`, `ApplicationName`, and `Environment`.
  - Sensitive-data attributes: `[SensitiveData]` (mask, optionally keeping
    `ShowFirst`/`ShowLast` characters) and `[NotLogged]` (drop the property).
  - `RedactionOptions` — `Enabled` master switch, `Mask` token, a
    case-insensitive `MaskedPropertyNames` set pre-seeded with universally
    sensitive names, `MaskByPropertyName`, `ScrubFreeText`, and
    `AdditionalScrubPatterns`.
- `ServiceObservability.Serilog`
  - `UseServiceObservabilitySerilog(IHostBuilder, ...)` — wires Serilog with
    `ReadFrom.Configuration` and `ReadFrom.Services`, plus default enrichers
    `FromLogContext`, `WithMachineName`, `WithThreadId`, `ApplicationName`,
    and `Environment`. Bundles the Console, Elasticsearch, and Sentry sinks.
  - `SensitiveDataDestructuringPolicy` — masks or drops members according to
    the attributes and `MaskedPropertyNames`; per-type reflection is cached.
  - `SensitiveTextMaskingEnricher` — scrubs emails, Luhn-validated card
    numbers, IBANs, and `AdditionalScrubPatterns` from string property values.
  - Redaction is applied automatically, with secure defaults even when the
    core services are not registered.
- `ServiceObservability.Hangfire`
  - `CorrelationIdJobFilter` (`IServerFilter`) — issues a fresh correlation
    ID for each job execution and scopes it into the Serilog `LogContext` for
    the duration of the job.
  - `AddHangfireCorrelation()` extension on `IObservabilityBuilder`.
- `ServiceObservability.HttpClient`
  - `CorrelationIdDelegatingHandler` — propagates the current correlation ID
    on outbound requests and never overwrites a header the caller set.
  - `AddCorrelationPropagation()` extension on `IHttpClientBuilder`.

### Known limitations

- Free-text scrubbing does not rewrite literal message-template text or the
  rendered body of a logged `Exception`.
- Property-name masking applies only to destructured objects (`{@object}`).
- Hangfire jobs do not inherit the correlation ID of the request that enqueued
  them; each execution, including retries, gets its own ID.

[Unreleased]: https://github.com/rihana-hashem/ServiceObservability/compare/v1.1.0...HEAD
[1.1.0]: https://github.com/rihana-hashem/ServiceObservability/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/rihana-hashem/ServiceObservability/releases/tag/v1.0.0
